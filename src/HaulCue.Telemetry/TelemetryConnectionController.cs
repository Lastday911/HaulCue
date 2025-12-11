using System.ComponentModel;
using System.Diagnostics;
using HaulCue.Core;

namespace HaulCue.Telemetry;

public interface IEts2ProcessDetector
{
    bool IsRunning { get; }
}

public sealed class Ets2ProcessDetector : IEts2ProcessDetector, IDisposable
{
    private const string ProcessName = "eurotrucks2";
    private Process? currentProcess;
    private bool disposed;

    public bool IsRunning
    {
        get
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (IsAlive(currentProcess))
            {
                return true;
            }

            currentProcess?.Dispose();
            currentProcess = null;

            var processes = Process.GetProcessesByName(ProcessName);
            try
            {
                currentProcess = processes.FirstOrDefault(IsAlive);
                return currentProcess is not null;
            }
            finally
            {
                foreach (var process in processes)
                {
                    if (!ReferenceEquals(process, currentProcess))
                    {
                        process.Dispose();
                    }
                }
            }
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        currentProcess?.Dispose();
        currentProcess = null;
        disposed = true;
    }

    private static bool IsAlive(Process? process)
    {
        if (process is null)
        {
            return false;
        }

        try
        {
            return !process.HasExited;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }
}

public readonly record struct ConnectionTickResult(
    TelemetryStatus Status,
    TimeSpan NextPollDelay,
    bool ShouldExit,
    TelemetryConnectionFailure? Failure = null);

public sealed class TelemetryConnectionController
{
    public static TimeSpan DisconnectedPollInterval { get; } = TimeSpan.FromSeconds(1);

    public static TimeSpan LivePollInterval { get; } = TimeSpan.FromMilliseconds(100);

    public static TimeSpan PluginStartupTimeout { get; } = TimeSpan.FromSeconds(10);

    public static TimeSpan FreshnessTimeout { get; } = TimeSpan.FromSeconds(2);

    private readonly ProtocolTelemetryFeed telemetry;
    private readonly IEts2ProcessDetector processDetector;
    private readonly TimeProvider timeProvider;
    private long? missingMappingSince;
    private long? lastFreshFrameAt;
    private ConnectionTickResult? terminalResult;

    public TelemetryConnectionController(
        ProtocolTelemetryFeed telemetry,
        IEts2ProcessDetector processDetector,
        TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        ArgumentNullException.ThrowIfNull(processDetector);
        ArgumentNullException.ThrowIfNull(timeProvider);
        this.telemetry = telemetry;
        this.processDetector = processDetector;
        this.timeProvider = timeProvider;
    }

    public ConnectionTickResult Tick()
    {
        if (terminalResult is ConnectionTickResult terminal)
        {
            return terminal;
        }

        bool isRunning;
        try
        {
            isRunning = processDetector.IsRunning;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return EnterTerminalState(TelemetryStatus.Failed,
                TelemetryConnectionFailure.Backend(TelemetryConnectionFailureKind.ProcessDetection, exception.HResult));
        }

        if (!isRunning)
        {
            missingMappingSince = null;
            lastFreshFrameAt = null;
            telemetry.TransitionTo(TelemetryStatus.Disconnected);
            return ContinueAfter(DisconnectedPollInterval);
        }

        TelemetryPollOutcome pollOutcome;
        try
        {
            pollOutcome = telemetry.Poll();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return EnterTerminalState(TelemetryStatus.Failed,
                TelemetryConnectionFailure.Backend(errorCode: exception.HResult));
        }
        return pollOutcome.Result switch
        {
            TelemetryPollResult.Published => AcceptFreshFrame(),
            TelemetryPollResult.NoChange => ObserveUnchangedFrame(),
            TelemetryPollResult.Updating when lastFreshFrameAt is not null =>
                WaitAfterSuccessfulConnection(LivePollInterval),
            TelemetryPollResult.Updating => WaitForPlugin(),
            TelemetryPollResult.Unavailable or TelemetryPollResult.InvalidFrame
                when lastFreshFrameAt is not null =>
                    WaitAfterSuccessfulConnection(DisconnectedPollInterval),
            TelemetryPollResult.Unavailable => WaitForInitialMapping(),
            TelemetryPollResult.InvalidFrame => WaitForPlugin(),
            TelemetryPollResult.Incompatible => EnterTerminalState(
                TelemetryStatus.Incompatible,
                pollOutcome.Failure),
            _ => EnterTerminalState(TelemetryStatus.Failed, pollOutcome.Failure),
        };
    }

    private ConnectionTickResult AcceptFreshFrame()
    {
        lastFreshFrameAt = timeProvider.GetTimestamp();
        missingMappingSince = null;
        return ContinueAfterSuccessfulPoll();
    }

    private ConnectionTickResult ObserveUnchangedFrame()
    {
        missingMappingSince = null;
        MarkStaleIfExpired(timeProvider.GetTimestamp());
        return ContinueAfterSuccessfulPoll();
    }

    private ConnectionTickResult ContinueAfterSuccessfulPoll()
    {
        return telemetry.Current.Status switch
        {
            TelemetryStatus.Incompatible => EnterTerminalState(TelemetryStatus.Incompatible),
            TelemetryStatus.Failed => EnterTerminalState(TelemetryStatus.Failed,
                TelemetryConnectionFailure.Backend(TelemetryConnectionFailureKind.WriterFailure)),
            _ => ContinueAfter(LivePollInterval),
        };
    }

    private ConnectionTickResult WaitAfterSuccessfulConnection(TimeSpan pollInterval)
    {
        var now = timeProvider.GetTimestamp();
        missingMappingSince ??= now;
        if (timeProvider.GetElapsedTime(missingMappingSince.Value, now) >= PluginStartupTimeout)
        {
            return EnterTerminalState(TelemetryStatus.Failed, MissingPluginFailure());
        }

        MarkStaleIfExpired(now, includePaused: true);
        return ContinueAfter(pollInterval);
    }

    private void MarkStaleIfExpired(long now, bool includePaused = false)
    {
        var status = telemetry.Current.Status;
        if (lastFreshFrameAt is long freshAt
            && (status == TelemetryStatus.Live
                || (includePaused && status == TelemetryStatus.Paused))
            && timeProvider.GetElapsedTime(freshAt, now) >= FreshnessTimeout)
        {
            telemetry.MarkStale();
        }
    }

    private ConnectionTickResult WaitForInitialMapping()
    {
        // A running ETS2 process does not imply that profile loading and plugin startup are complete.
        missingMappingSince = null;
        telemetry.TransitionTo(TelemetryStatus.Disconnected);
        return ContinueAfter(DisconnectedPollInterval);
    }

    private ConnectionTickResult WaitForPlugin()
    {
        var now = timeProvider.GetTimestamp();
        missingMappingSince ??= now;
        if (timeProvider.GetElapsedTime(missingMappingSince.Value, now) >= PluginStartupTimeout)
        {
            return EnterTerminalState(TelemetryStatus.Failed, MissingPluginFailure());
        }

        telemetry.TransitionTo(TelemetryStatus.Disconnected);
        return ContinueAfter(DisconnectedPollInterval);
    }

    private ConnectionTickResult EnterTerminalState(
        TelemetryStatus status,
        TelemetryConnectionFailure? failure = null)
    {
        telemetry.TransitionTo(status);
        failure ??= status == TelemetryStatus.Incompatible
            ? new(TelemetryConnectionFailureKind.IncompatibleProtocol, TelemetryProtocolVersion.Supported, null)
            : TelemetryConnectionFailure.Backend();
        var result = new ConnectionTickResult(status, DisconnectedPollInterval, true, failure);
        terminalResult = result;
        return result;
    }

    private static TelemetryConnectionFailure MissingPluginFailure()
    {
        return new TelemetryConnectionFailure(
            TelemetryConnectionFailureKind.MissingPlugin,
            TelemetryProtocolVersion.Supported,
            null);
    }

    private ConnectionTickResult ContinueAfter(TimeSpan delay)
    {
        return new ConnectionTickResult(telemetry.Current.Status, delay, false);
    }
}
