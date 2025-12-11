using System.Threading.Channels;
using HaulCue.Core;
using HaulCue.Telemetry;
using HaulCue.Telemetry.Protocol;

namespace HaulCue.App.Tests;

public sealed class ConnectionPipelineTests
{
    [Fact]
    public async Task Real_controller_stale_transition_starts_five_seconds_of_connection_debounce()
    {
        var clock = new ManualTimeProvider();
        using var feed = new ProtocolTelemetryFeed(new FixedFrameSource());
        var controller = new TelemetryConnectionController(feed, new RunningGame(), clock);
        var output = new RecordingOutput();
        var app = new ApplicationLifecycle(feed, output, new(ConfiguredLanguage.English, UnitSystem.Metric),
            connectionAnnouncements: new(OutputLanguage.English, clock));
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        try
        {
            await output.Next("HaulCue started. Waiting for telemetry.");
            Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
            await output.Next("Telemetry connected.");
            clock.Advance(TimeSpan.FromSeconds(2));
            Assert.Equal(TelemetryStatus.Stale, controller.Tick().Status);
            await clock.TimerCreated.Task.WaitAsync(TimeSpan.FromSeconds(5));
            clock.Advance(TimeSpan.FromMilliseconds(4999));
            Assert.False(output.Messages.Reader.TryRead(out _));
            clock.Advance(TimeSpan.FromMilliseconds(1));
            await output.Next("Telemetry connection lost.");
            controller.Tick();
            Assert.False(output.Messages.Reader.TryRead(out _));
        }
        finally
        {
            commands.Writer.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    private sealed class RunningGame : IEts2ProcessDetector { public bool IsRunning => true; }
    private sealed class FixedFrameSource : IProtocolFrameSource
    {
        private readonly byte[] frame = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "protocol", "happy-path.bin"));
        public ProtocolFrameSourceResult TryCopyFrame(byte[] destination) { frame.CopyTo(destination, 0); return ProtocolFrameSourceResult.Success; }
        public void Dispose() { }
    }
    private sealed class RecordingOutput : IAnnouncementOutput
    {
        public Channel<string> Messages { get; } = Channel.CreateUnbounded<string>();
        public async Task Next(string expected) => Assert.Equal(expected, await Messages.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        public ValueTask AnnounceAsync(Announcement announcement, CancellationToken cancellationToken = default)
        { Messages.Writer.TryWrite(announcement.Text); return ValueTask.CompletedTask; }
        public ValueTask StopAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }
}
