namespace HaulCue.Core;

public sealed class ConnectionAnnouncements
{
    public static TimeSpan LossDelay { get; } = TimeSpan.FromSeconds(5);
    private readonly OutputLanguage language;
    private readonly TimeProvider clock;
    private bool started;
    private bool available;
    private bool hasConnected;
    private bool lossReported;
    private long? unavailableSince;

    public ConnectionAnnouncements(OutputLanguage language, TimeProvider clock)
    {
        if (!Enum.IsDefined(language)) throw new ArgumentOutOfRangeException(nameof(language));
        ArgumentNullException.ThrowIfNull(clock);
        this.language = language;
        this.clock = clock;
    }

    // Changes invalidate queued connection texts, independently of driving-rule baselines.
    public long Revision { get; private set; }

    public Announcement? Start()
    {
        if (started) return null;
        started = true;
        return Message("HaulCue gestartet. Warte auf Telemetrie.", "HaulCue started. Waiting for telemetry.");
    }

    public Announcement? Observe(TelemetryStatus status)
    {
        var nextAvailable = status is TelemetryStatus.Live or TelemetryStatus.Paused;
        if (available != nextAvailable) Revision++;
        available = nextAvailable;
        if (available)
        {
            var message = !hasConnected ? Message("Telemetrie verbunden.", "Telemetry connected.")
                : lossReported ? Message("Telemetrie wieder verbunden.", "Telemetry reconnected.") : null;
            hasConnected = true;
            lossReported = false;
            unavailableSince = null;
            return message;
        }
        if (hasConnected) unavailableSince ??= clock.GetTimestamp();
        return Poll();
    }

    public Announcement? Poll()
    {
        if (Remaining is not { } remaining || remaining > TimeSpan.Zero) return null;
        lossReported = true;
        return Message("Telemetrieverbindung verloren.", "Telemetry connection lost.");
    }

    // No periodic polling task is needed while connected or waiting for the first game.
    public Task? WaitForDeadlineAsync(CancellationToken cancellationToken) => Remaining is { } remaining
        ? Task.Delay(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, clock, cancellationToken) : null;

    private TimeSpan? Remaining => !lossReported && unavailableSince is { } since
        ? LossDelay - clock.GetElapsedTime(since) : null;

    private Announcement Message(string german, string english) =>
        new(MessagePriority.ConnectionOrJob, language == OutputLanguage.English ? english : german);
}
