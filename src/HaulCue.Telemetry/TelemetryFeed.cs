using System.Threading.Channels;
using HaulCue.Core;

namespace HaulCue.Telemetry;

public enum TelemetryUpdateKind
{
    Baseline,
    Status,
    Continuous,
}

public enum TelemetryBaselineReason
{
    Startup,
    WriterChanged,
    ProfileChanged,
    DataGap,
}

public sealed record TelemetryUpdate(
    TelemetrySnapshot Snapshot,
    TelemetryUpdateKind Kind = TelemetryUpdateKind.Continuous,
    TelemetryBaselineReason? BaselineReason = null)
{
    public IReadOnlyList<GameplayTelemetryEvent> Events { get; init; } = [];
}

public interface ITelemetryFeed
{
    TelemetrySnapshot Current { get; }

    IAsyncEnumerable<TelemetryUpdate> Updates { get; }
}

public sealed class SyntheticTelemetryFeed : ITelemetryFeed
{
    private readonly Channel<TelemetryUpdate> _updates = Channel.CreateUnbounded<TelemetryUpdate>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false,
        });
    private readonly IAsyncEnumerable<TelemetryUpdate> _stream;
    private readonly object _publishLock = new();
    private TelemetrySnapshot _current;

    public SyntheticTelemetryFeed(TelemetrySnapshot initial)
    {
        ArgumentNullException.ThrowIfNull(initial);
        _current = initial;
        _stream = _updates.Reader.ReadAllAsync();
    }

    public TelemetrySnapshot Current => Volatile.Read(ref _current);

    public IAsyncEnumerable<TelemetryUpdate> Updates => _stream;

    public ValueTask PublishAsync(TelemetrySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        lock (_publishLock)
        {
            Interlocked.Exchange(ref _current, snapshot);
            if (!_updates.Writer.TryWrite(new TelemetryUpdate(snapshot)))
            {
                throw new InvalidOperationException("The telemetry update stream is closed.");
            }
        }

        return ValueTask.CompletedTask;
    }
}
