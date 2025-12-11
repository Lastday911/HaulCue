using System.Runtime.CompilerServices;
using System.Threading.Channels;
using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App.Tests;

public sealed class GameplayLifecycleTests
{
    [Theory]
    [InlineData(TelemetryStatus.Live)]
    [InlineData(TelemetryStatus.Paused)]
    public async Task Ordered_real_events_reach_output_even_in_delivery_pause(TelemetryStatus status)
    {
        var messages = await Run([Update(status, GameplayEventType.JobStarted), Update(status, GameplayEventType.JobDelivered)]);
        Assert.Equal(["Auftrag angenommen.", "Auftrag abgeliefert."], messages.Select(x => x.Text));
        Assert.All(messages, x => Assert.Equal(MessagePriority.ConnectionOrJob, x.Priority));
    }

    [Theory]
    [InlineData(TelemetryBaselineReason.Startup)]
    [InlineData(TelemetryBaselineReason.WriterChanged)]
    [InlineData(TelemetryBaselineReason.ProfileChanged)]
    [InlineData(TelemetryBaselineReason.DataGap)]
    public async Task Baselines_never_announce_old_events(TelemetryBaselineReason reason)
    {
        Assert.Empty(await Run([Update(TelemetryStatus.Live, GameplayEventType.JobDelivered) with
        { Kind = TelemetryUpdateKind.Baseline, BaselineReason = reason }]));
    }

    [Theory]
    [InlineData(TelemetryStatus.Stale)]
    [InlineData(TelemetryStatus.Disconnected)]
    [InlineData(TelemetryStatus.Failed)]
    [InlineData(TelemetryStatus.Incompatible)]
    public async Task Unavailable_or_secure_context_never_announces_events(TelemetryStatus status)
    {
        Assert.Empty(await Run([Update(status, GameplayEventType.JobDelivered)]));
        Assert.Empty(await Run([Update(TelemetryStatus.Live, GameplayEventType.JobDelivered)], false));
    }

    [Fact]
    public async Task Snapshot_without_events_does_not_invent_job_end()
    {
        Assert.Empty(await Run([new TelemetryUpdate(new TelemetrySnapshot(TelemetryStatus.Live, 1, 0,
                Job: new JobTelemetry(true, CargoName: new("Cargo")), Trailers: [new TrailerTelemetry(0, true)])),
            new TelemetryUpdate(new TelemetrySnapshot(TelemetryStatus.Live, 2, 0,
                Job: new JobTelemetry(false), Trailers: [new TrailerTelemetry(0, false)])),
            new TelemetryUpdate(new TelemetrySnapshot(TelemetryStatus.Live, 3, 0))]));
    }

    [Fact]
    public async Task A_mixed_burst_preserves_order_and_trailer_baselines_remain_silent()
    {
        var burst = new[] { GameplayEventType.TrailerConnected, GameplayEventType.JobStarted,
            GameplayEventType.TrailerDisconnected, GameplayEventType.TrailerConnected };
        var update = Update(TelemetryStatus.Live, GameplayEventType.JobStarted) with
        { Events = burst.Select((type, index) => new GameplayTelemetryEvent((ulong)index + 1, type, 100)).ToArray() };
        Assert.Equal(["Anhänger verbunden.", "Auftrag angenommen.", "Anhänger getrennt.", "Anhänger verbunden."],
            (await Run([update])).Select(x => x.Text));
        foreach (var reason in Enum.GetValues<TelemetryBaselineReason>())
            Assert.Empty(await Run([update with { Kind = TelemetryUpdateKind.Baseline, BaselineReason = reason }]));
    }

    private static TelemetryUpdate Update(TelemetryStatus status, GameplayEventType type) =>
        new(new TelemetrySnapshot(status, 1, 0)) { Events = [new GameplayTelemetryEvent(1, type, 100)] };

    private static async Task<IReadOnlyList<Announcement>> Run(TelemetryUpdate[] updates, bool allowed = true)
    {
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var feed = new Feed(updates, () => commands.Writer.TryComplete());
        var output = new Output();
        var app = new ApplicationLifecycle(feed, output, new(ConfiguredLanguage.German, UnitSystem.Metric), new Guard(allowed));
        await app.RunAsync(commands.Reader.ReadAllAsync()).AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        return output.Messages;
    }

    private sealed class Feed(TelemetryUpdate[] updates, Action completed) : ITelemetryFeed
    {
        public TelemetrySnapshot Current => updates[^1].Snapshot;
        public IAsyncEnumerable<TelemetryUpdate> Updates => Read();
        private async IAsyncEnumerable<TelemetryUpdate> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var update in updates) { cancellationToken.ThrowIfCancellationRequested(); yield return update; }
            completed();
            await Task.CompletedTask;
        }
    }

    private sealed class Guard(bool allowed) : IOutputGuard { public bool IsOutputAllowed => allowed; }
    private sealed class Output : IAnnouncementOutput
    {
        public List<Announcement> Messages { get; } = [];
        public ValueTask AnnounceAsync(Announcement announcement, CancellationToken cancellationToken = default)
        { cancellationToken.ThrowIfCancellationRequested(); Messages.Add(announcement); return ValueTask.CompletedTask; }
        public ValueTask StopAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }
}
