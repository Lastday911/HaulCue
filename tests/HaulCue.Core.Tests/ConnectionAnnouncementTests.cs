namespace HaulCue.Core.Tests;

public sealed class ConnectionAnnouncementTests
{
    [Theory]
    [InlineData(OutputLanguage.German, "HaulCue gestartet. Warte auf Telemetrie.", "Telemetrie verbunden.", "Telemetrieverbindung verloren.", "Telemetrie wieder verbunden.")]
    [InlineData(OutputLanguage.English, "HaulCue started. Waiting for telemetry.", "Telemetry connected.", "Telemetry connection lost.", "Telemetry reconnected.")]
    public void Startup_connection_delayed_loss_and_reconnection_are_each_announced_once(
        OutputLanguage language, string start, string connected, string lost, string restored)
    {
        var clock = new Clock();
        var messages = new ConnectionAnnouncements(language, clock);
        Assert.Equal(new Announcement(MessagePriority.ConnectionOrJob, start), messages.Start());
        Assert.Null(messages.Start());
        Assert.Null(messages.Observe(TelemetryStatus.Disconnected));
        Assert.Equal(connected, messages.Observe(TelemetryStatus.Live)?.Text);
        Assert.Null(messages.Observe(TelemetryStatus.Live));
        Assert.Null(messages.Observe(TelemetryStatus.Stale));
        clock.Advance(TimeSpan.FromMilliseconds(4999));
        Assert.Null(messages.Poll());
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(lost, messages.Poll()?.Text);
        Assert.Null(messages.Poll());
        Assert.Equal(restored, messages.Observe(TelemetryStatus.Live)?.Text);
        Assert.Null(messages.Observe(TelemetryStatus.Live));
    }

    [Fact]
    public void Missing_game_does_not_generate_repeated_or_false_loss_messages()
    {
        var clock = new Clock();
        var messages = new ConnectionAnnouncements(OutputLanguage.English, clock);
        messages.Start();
        for (var i = 0; i < 20; i++)
        {
            clock.Advance(TimeSpan.FromHours(1));
            Assert.Null(messages.Observe(TelemetryStatus.Disconnected));
            Assert.Null(messages.Poll());
            Assert.Null(messages.WaitForDeadlineAsync(CancellationToken.None));
        }
    }

    [Fact]
    public void Pause_is_connected_and_a_short_gap_cancels_the_pending_loss()
    {
        var clock = new Clock();
        var messages = new ConnectionAnnouncements(OutputLanguage.English, clock);
        messages.Start();
        Assert.NotNull(messages.Observe(TelemetryStatus.Paused));
        clock.Advance(TimeSpan.FromHours(2));
        Assert.Null(messages.Poll());
        Assert.Null(messages.Observe(TelemetryStatus.Live));
        Assert.Null(messages.Observe(TelemetryStatus.Disconnected));
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Null(messages.Observe(TelemetryStatus.Paused));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Null(messages.Poll());
    }

    [Theory]
    [InlineData(TelemetryStatus.Stale)]
    [InlineData(TelemetryStatus.Disconnected)]
    [InlineData(TelemetryStatus.Failed)]
    [InlineData(TelemetryStatus.Incompatible)]
    public void Repeated_unavailable_states_do_not_restart_the_five_second_deadline(TelemetryStatus status)
    {
        var clock = new Clock();
        var messages = new ConnectionAnnouncements(OutputLanguage.English, clock);
        messages.Observe(TelemetryStatus.Live);
        messages.Observe(status);
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.Null(messages.Observe(TelemetryStatus.Disconnected));
        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal("Telemetry connection lost.", messages.Poll()?.Text);
        Assert.Null(messages.WaitForDeadlineAsync(CancellationToken.None));
    }

    private sealed class Clock : TimeProvider
    {
        private long now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => now;
        public void Advance(TimeSpan elapsed) => now += elapsed.Ticks;
    }
}
