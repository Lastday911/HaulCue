using System.Threading.Channels;
using HaulCue.Core;
using HaulCue.Telemetry.Protocol;

namespace HaulCue.Telemetry;

public enum TelemetryPollResult
{
    Published,
    NoChange,
    Unavailable,
    Updating,
    Incompatible,
    InvalidFrame,
    Failed,
}

public readonly record struct TelemetryPollOutcome(
    TelemetryPollResult Result,
    TelemetryConnectionFailure? Failure = null);

public sealed class ProtocolTelemetryFeed : ITelemetryFeed, IDisposable
{
    private readonly IProtocolFrameSource source;
    private readonly byte[] frame = new byte[TelemetryProtocolV1.MaximumCompatibleFrameSize];
    private readonly Channel<TelemetryUpdate> updates = Channel.CreateUnbounded<TelemetryUpdate>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
            AllowSynchronousContinuations = false,
        });
    private readonly IAsyncEnumerable<TelemetryUpdate> stream;
    private readonly object pollLock = new();
    private readonly DrivingSessionReducer drivingSession = new();
    private TelemetrySnapshot current = new(TelemetryStatus.Disconnected, 0, null);
    private ulong? writerSessionId;
    private ulong? profileSessionId;
    private ulong protocolSequence;
    private ulong newestEventId;
    private ulong droppedCallbackCount;
    private long revision;
    private bool hasPublishedWriter;
    private bool disposed;

    public ProtocolTelemetryFeed(IProtocolFrameSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        this.source = source;
        stream = updates.Reader.ReadAllAsync();
    }

    public TelemetrySnapshot Current => Volatile.Read(ref current);

    public IAsyncEnumerable<TelemetryUpdate> Updates => stream;

    public TelemetryPollOutcome Poll()
    {
        lock (pollLock)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var sourceResult = source.TryCopyFrame(frame);
            if (sourceResult != ProtocolFrameSourceResult.Success)
            {
                return new TelemetryPollOutcome(sourceResult switch
                {
                    ProtocolFrameSourceResult.Unavailable => TelemetryPollResult.Unavailable,
                    ProtocolFrameSourceResult.Updating => TelemetryPollResult.Updating,
                    ProtocolFrameSourceResult.IncompatibleSize => TelemetryPollResult.Incompatible,
                    _ => TelemetryPollResult.Failed,
                }, sourceResult == ProtocolFrameSourceResult.IncompatibleSize
                    ? IncompatibleFailure(
                        (source as IProtocolFrameSourceDiagnostics)?.FoundVersion)
                    : sourceResult == ProtocolFrameSourceResult.Failed
                        ? TelemetryConnectionFailure.Backend(errorCode:
                            (source as IProtocolFrameSourceDiagnostics)?.ErrorCode)
                        : null);
            }

            var read = ProtocolFrameReader.Read(frame);
            if (read.Error is null && read.Failure is not null && read.Snapshot is null)
            {
                return new TelemetryPollOutcome(
                    TelemetryPollResult.Incompatible,
                    read.Failure);
            }

            if (read.Error is not null || read.Snapshot is null || read.Metadata is null)
            {
                var result = read.Error switch
                {
                    ProtocolReadError.Updating => TelemetryPollResult.Updating,
                    ProtocolReadError.UnsupportedMajor or ProtocolReadError.UnsafeLayout =>
                        TelemetryPollResult.Incompatible,
                    _ => TelemetryPollResult.InvalidFrame,
                };
                return new TelemetryPollOutcome(
                    result,
                    result == TelemetryPollResult.Incompatible
                        ? IncompatibleFailure(read.FoundVersion)
                        : null);
            }

            if (read.Snapshot.Status == TelemetryStatus.Incompatible)
            {
                return new TelemetryPollOutcome(
                    TelemetryPollResult.Incompatible,
                    read.Failure ?? IncompatibleFailure(read.FoundVersion));
            }

            var sameWriter = writerSessionId == read.Metadata.WriterSessionId;
            if (sameWriter && read.Metadata.Sequence <= protocolSequence)
            {
                return new TelemetryPollOutcome(TelemetryPollResult.NoChange);
            }

            var previous = Volatile.Read(ref current);
            var profileChanged = HasProfileChanged(read.Metadata, sameWriter);
            var continuesSession = sameWriter && !profileChanged;
            var next = PreservePausedValues(previous, read.Snapshot, continuesSession);
            next = drivingSession.Reduce(
                next,
                read.Metadata.MonotonicTimestampNanoseconds,
                continuesSession);
            var classification = ClassifyUpdate(
                previous,
                next,
                read.Metadata,
                sameWriter,
                profileChanged,
                read.EventGap);
            IReadOnlyList<GameplayTelemetryEvent> gameplayEvents = classification.Kind == TelemetryUpdateKind.Baseline
                ? []
                : read.Events.Where(gameplayEvent => gameplayEvent.Id > newestEventId).ToArray();
            if (revision == long.MaxValue)
            {
                return new TelemetryPollOutcome(TelemetryPollResult.Failed);
            }

            revision++;
            var published = next with { Revision = revision };
            writerSessionId = read.Metadata.WriterSessionId;
            profileSessionId = read.Metadata.ProfileSessionId
                ?? (sameWriter ? profileSessionId : null);
            protocolSequence = read.Metadata.Sequence;
            newestEventId = read.Metadata.NewestEventId;
            droppedCallbackCount = read.Metadata.DroppedCallbackCount;
            Interlocked.Exchange(ref current, published);
            if (!updates.Writer.TryWrite(new TelemetryUpdate(
                published,
                classification.Kind,
                classification.BaselineReason)
            {
                Events = gameplayEvents,
            }))
            {
                return new TelemetryPollOutcome(TelemetryPollResult.Failed);
            }

            hasPublishedWriter = true;
            return new TelemetryPollOutcome(TelemetryPollResult.Published);
        }
    }

    private static TelemetryConnectionFailure IncompatibleFailure(
        TelemetryProtocolVersion? foundVersion)
    {
        return new TelemetryConnectionFailure(
            TelemetryConnectionFailureKind.IncompatibleProtocol,
            TelemetryProtocolVersion.Supported,
            foundVersion);
    }

    internal void TransitionTo(TelemetryStatus status)
    {
        if (status is not TelemetryStatus.Disconnected
            and not TelemetryStatus.Incompatible
            and not TelemetryStatus.Failed)
        {
            throw new ArgumentOutOfRangeException(
                nameof(status),
                status,
                "Only connection-boundary states can be published explicitly.");
        }

        lock (pollLock)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var previous = Volatile.Read(ref current);
            var cleared = new TelemetrySnapshot(status, previous.Revision, null);
            // An incomplete first frame can leave a mapping open while Current is
            // already Disconnected. Release it even when no status event is needed.
            if (source is IResettableProtocolFrameSource resettableSource)
            {
                resettableSource.Reset();
            }
            if (previous == cleared)
            {
                return;
            }

            if (revision == long.MaxValue)
            {
                return;
            }

            writerSessionId = null;
            profileSessionId = null;
            protocolSequence = 0;
            newestEventId = 0;
            droppedCallbackCount = 0;
            revision++;
            var published = cleared with { Revision = revision };
            PublishStatusUpdate(published);
        }
    }

    internal void MarkStale()
    {
        lock (pollLock)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var previous = Volatile.Read(ref current);
            if (previous.Status is not TelemetryStatus.Live and not TelemetryStatus.Paused)
            {
                return;
            }

            if (revision == long.MaxValue)
            {
                return;
            }

            revision++;
            var published = previous with
            {
                Status = TelemetryStatus.Stale,
                Revision = revision,
            };
            PublishStatusUpdate(published);
        }
    }

    private void PublishStatusUpdate(TelemetrySnapshot published)
    {
        Interlocked.Exchange(ref current, published);
        if (!updates.Writer.TryWrite(new TelemetryUpdate(published, TelemetryUpdateKind.Status)))
        {
            throw new InvalidOperationException("The telemetry update stream is closed.");
        }
    }

    public void Dispose()
    {
        lock (pollLock)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            updates.Writer.TryComplete();
            source.Dispose();
        }
    }

    private (TelemetryUpdateKind Kind, TelemetryBaselineReason? BaselineReason) ClassifyUpdate(
        TelemetrySnapshot previous,
        TelemetrySnapshot next,
        ProtocolFrameMetadata metadata,
        bool sameWriter,
        bool profileChanged,
        bool frameEventGap)
    {
        var eventGap = sameWriter
            && (frameEventGap
                || metadata.DroppedCallbackCount > droppedCallbackCount
                || HasEventGap(metadata));
        var resumedAfterGap = previous.Status == TelemetryStatus.Stale;
        if (writerSessionId is null)
        {
            return (
                TelemetryUpdateKind.Baseline,
                hasPublishedWriter
                    ? TelemetryBaselineReason.WriterChanged
                    : TelemetryBaselineReason.Startup);
        }

        if (!sameWriter)
        {
            return (TelemetryUpdateKind.Baseline, TelemetryBaselineReason.WriterChanged);
        }

        if (profileChanged)
        {
            return (TelemetryUpdateKind.Baseline, TelemetryBaselineReason.ProfileChanged);
        }

        if (eventGap || resumedAfterGap)
        {
            return (TelemetryUpdateKind.Baseline, TelemetryBaselineReason.DataGap);
        }

        return previous.Status != next.Status
            ? (TelemetryUpdateKind.Status, null)
            : (TelemetryUpdateKind.Continuous, null);
    }

    private bool HasEventGap(ProtocolFrameMetadata metadata)
    {
        if (metadata.NewestEventId < newestEventId)
        {
            return true;
        }

        var nextExpectedEventId = newestEventId == ulong.MaxValue
            ? ulong.MaxValue
            : newestEventId + 1;
        return metadata.NewestEventId != 0
            && metadata.OldestEventId > nextExpectedEventId;
    }

    private bool HasProfileChanged(ProtocolFrameMetadata metadata, bool sameWriter)
    {
        return sameWriter
            && profileSessionId is ulong previousProfile
            && metadata.ProfileSessionId is ulong nextProfile
            && previousProfile != nextProfile;
    }

    private static TelemetrySnapshot PreservePausedValues(
        TelemetrySnapshot previous,
        TelemetrySnapshot next,
        bool continuesSession)
    {
        return next.Status == TelemetryStatus.Paused
            && continuesSession
            && previous.Status is TelemetryStatus.Live or TelemetryStatus.Stale or TelemetryStatus.Paused
                ? next with
                {
                    SpeedMetresPerSecond = previous.SpeedMetresPerSecond,
                    TruckOdometerMetres = previous.TruckOdometerMetres,
                    SessionDistanceMetres = previous.SessionDistanceMetres,
                    GameTimeMinutes = previous.GameTimeMinutes,
                    Driving = previous.Driving,
                    Fuel = previous.Fuel,
                    Navigation = previous.Navigation,
                    Job = previous.Job,
                    Wear = previous.Wear,
                    Vehicle = previous.Vehicle,
                    TruckIdentity = previous.TruckIdentity,
                    Trailers = previous.Trailers,
                    World = previous.World,
                    MinutesUntilRest = previous.MinutesUntilRest,
                }
                : next;
    }
}
