using System.Runtime.CompilerServices;
using System.Threading.Channels;
using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App.Tests;

public sealed class RuleLifecycleTests
{
    [Fact]
    public async Task Mid_drive_recording_preserves_first_real_event_and_preexisting_warning_hysteresis()
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-mid-replay-" + Guid.NewGuid());
        try
        {
            using var recorder = new DiagnosticRecorder(directory);
            var feed = new StreamFeed();
            var output = new ImmediateOutput();
            var commands = Channel.CreateUnbounded<HotkeyCommand>();
            var app = new ApplicationLifecycle(feed, output, Settings,
                ruleEngine: new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.English)]), observeDiagnostic: recorder.Observe);
            var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
            try
            {
                foreach (var fuel in new[] { 40d, 19d, 22d })
                {
                    feed.Send(new(TelemetryStatus.Live, 1, 10, Fuel: new(fuel, 100), TruckIdentity: new(Id: new("private truck"))));
                    await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                }
                output.Messages.Clear();
                recorder.Start();
                feed.SendUpdate(new(new(TelemetryStatus.Live, 2, 10, Fuel: new(9, 100), TruckIdentity: new(Id: new("private truck"))))
                { Events = [new(7, GameplayEventType.JobDelivered, 120)] });
                await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            }
            finally { commands.Writer.Complete(); await run.WaitAsync(TimeSpan.FromSeconds(5)); }
            await recorder.StopAsync();
            var entry = Assert.Single(DiagnosticReplay.Read(Assert.Single(Directory.GetFiles(directory))));
            var update = entry.Update!;
            Assert.Equal(TelemetryUpdateKind.Continuous, update.Kind);
            Assert.Single(update.Events);
            var replay = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.English)]);
            replay.RestoreReplayState(update.Snapshot, entry.RuleState!);
            var expected = update.Events.Select(e => GameplayAnnouncement.Format(e, OutputLanguage.English))
                .Concat(replay.Observe(update.Snapshot)).ToArray();
            Assert.Equal(2, expected.Length);
            Assert.Equal(output.Messages, expected);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Fact]
    public async Task Recording_uses_the_single_rule_reader_and_replays_the_same_warning_results_across_lock_and_pause()
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-replay-smoke-" + Guid.NewGuid());
        try
        {
            using var recorder = new DiagnosticRecorder(directory);
            recorder.Start();
            var feed = new StreamFeed();
            var guard = new Guard();
            var output = new ImmediateOutput();
            var commands = Channel.CreateUnbounded<HotkeyCommand>();
            var app = new ApplicationLifecycle(feed, output, Settings, guard,
                new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.English), new WearWarningRule(OutputLanguage.English)]),
                observeDiagnostic: recorder.Observe);
            using var lifetime = new CancellationTokenSource();
            var run = app.RunAsync(commands.Reader.ReadAllAsync(), lifetime.Token).AsTask();
            try
            {
                foreach (var (fuel, wear, allowed, status) in new[] {
                    (40d, .01, true, TelemetryStatus.Live), (19d, .06, true, TelemetryStatus.Live),
                    (9d, .26, false, TelemetryStatus.Live), (9d, .26, true, TelemetryStatus.Live),
                    (40d, .01, true, TelemetryStatus.Paused), (40d, .01, true, TelemetryStatus.Live),
                    (19d, .06, true, TelemetryStatus.Live) })
                {
                    guard.IsOutputAllowed = allowed;
                    feed.Send(new(status, 1, 10, Fuel: new(fuel, 100), Wear: new(EngineRatio: wear),
                        TruckIdentity: new(Id: new("synthetic-truck"))));
                    await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
                }
            }
            finally { commands.Writer.Complete(); await run.WaitAsync(TimeSpan.FromSeconds(5)); }
            await recorder.StopAsync();
            Assert.Equal(1, feed.Readers);
            Assert.Equal(0, feed.CurrentReads);
            var replay = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.English), new WearWarningRule(OutputLanguage.English)]);
            List<Announcement> messages = [];
            foreach (var entry in DiagnosticReplay.Read(Assert.Single(Directory.GetFiles(directory))))
            {
                if (!entry.OutputAllowed) replay.Reset();
                else messages.AddRange(replay.Observe(entry.Update!.Snapshot, entry.Update.Kind == TelemetryUpdateKind.Baseline));
            }
            Assert.NotEmpty(messages);
            Assert.Equal(output.Messages, messages);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Loss_deadline_does_not_replay_a_connection_event_after_observed_desktop_lock(bool unlockBeforeDeadline)
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var clock = new ManualTimeProvider();
        string? desktop = "Default";
        var guard = new WindowsInputDesktopGuard(() => desktop);
        var output = new ImmediateOutput();
        var connection = new ConnectionAnnouncements(OutputLanguage.English, clock);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, connectionAnnouncements: connection);
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        try
        {
            feed.Send(30);
            await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            feed.Send(30, status: TelemetryStatus.Disconnected);
            await clock.TimerCreated.Task.WaitAsync(TimeSpan.FromSeconds(5));
            desktop = "Winlogon";
            Assert.False(guard.IsOutputAllowed);
            if (unlockBeforeDeadline) desktop = "Default";
            clock.Advance(TimeSpan.FromSeconds(5));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            // Only let asynchronous continuations settle; the product clock is already
            // exactly at its controlled deadline, so this does not advance rule time.
            while (connection.WaitForDeadlineAsync(CancellationToken.None) is not null)
                await Task.Delay(1, timeout.Token);
        }
        finally
        {
            commands.Writer.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(5));
        }
        Assert.Equal(["HaulCue started. Waiting for telemetry.", "Telemetry connected."], output.Messages.Select(message => message.Text));
    }

    [Fact]
    public async Task Stop_during_connection_submission_retires_the_older_candidate()
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var output = new ImmediateOutput();
        var guard = new StopOnSecondCheckGuard();
        var app = new ApplicationLifecycle(feed, output, Settings, guard,
            connectionAnnouncements: new(OutputLanguage.English, TimeProvider.System));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        output.Messages.Clear();
        guard.Stop = () => app.ExecuteAsync(HotkeyCommand.StopSpeech).GetAwaiter().GetResult();
        guard.RemainingChecks = 2;
        feed.Send(30);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(output.Messages);
    }

    [Theory]
    [InlineData(TelemetryStatus.Stale)]
    [InlineData(TelemetryStatus.Disconnected)]
    public async Task Connection_loss_discards_manual_driving_answers_waiting_behind_critical_speech(TelemetryStatus status)
    {
        var feed = new StreamFeed { AllowCurrentReads = true };
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var speech = new TestSpeech { BlockCritical = true };
        var guard = new Guard();
        await using var output = new AnnouncementQueue(speech, guard);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([new BatchRule()]));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(30);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        feed.Send(60);
        await speech.Spoken.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var manual = app.ExecuteAsync(HotkeyCommand.Speed).AsTask();
        feed.Send(60, status: status);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        speech.CriticalFinished.TrySetResult();
        await manual.WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["critical"], speech.Messages);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Product_warning_is_critical_stoppable_and_quiet_on_an_already_critical_startup(bool wear)
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var speech = new TestSpeech { BlockCritical = true };
        var guard = new Guard();
        await using var output = new AnnouncementQueue(speech, guard);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([
            wear ? (ITelemetryRule)new WearWarningRule(OutputLanguage.English) : new FuelWarningRule(OutputLanguage.English)]));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(new(TelemetryStatus.Live, 1, 0, Fuel: new(3, 100), Wear: new(EngineRatio: .8)));
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(speech.Messages);
        feed.Send(new(TelemetryStatus.Live, 2, 0, Fuel: new(80, 100), Wear: new(EngineRatio: 0)));
        feed.Send(new(TelemetryStatus.Live, 3, 0, Fuel: new(5, 100), Wear: new(EngineRatio: .5)));
        await speech.Spoken.Task.WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.TryWrite(HotkeyCommand.StopSpeech);
        await speech.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal([wear ? "Critical: Truck wear, Engine, 50 percent threshold reached."
            : "Critical fuel: at or below 5 percent."], speech.Messages);
    }

    [Fact]
    public async Task Connection_loss_deadline_is_processed_without_new_telemetry_or_hotkeys()
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var clock = new ManualTimeProvider();
        var output = new ImmediateOutput();
        var app = new ApplicationLifecycle(feed, output, Settings, connectionAnnouncements: new(OutputLanguage.English, clock));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        Assert.Equal("HaulCue started. Waiting for telemetry.", (await output.Received.Reader.ReadAsync()).Text);
        feed.Send(30);
        Assert.Equal("Telemetry connected.", (await output.Received.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5))).Text);
        feed.Send(30, status: TelemetryStatus.Disconnected);
        await clock.TimerCreated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal("Telemetry connection lost.", (await output.Received.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5))).Text);
        feed.Send(30);
        Assert.Equal("Telemetry reconnected.", (await output.Received.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5))).Text);
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(0, feed.CurrentReads);
        Assert.True(feed.ReaderClosed);
    }

    [Fact]
    public async Task Connection_messages_are_not_replayed_after_a_protected_desktop()
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var guard = new Guard { IsOutputAllowed = false };
        var output = new ImmediateOutput();
        var app = new ApplicationLifecycle(feed, output, Settings, guard,
            connectionAnnouncements: new(OutputLanguage.English, TimeProvider.System));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(30);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        guard.IsOutputAllowed = true;
        feed.Send(30);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(output.Messages);
    }

    [Fact]
    public async Task Completed_update_stream_still_cancels_active_critical_speech_on_exit()
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var speech = new TestSpeech { BlockCritical = true };
        var guard = new Guard();
        await using var output = new AnnouncementQueue(speech, guard);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([new BatchRule()]));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(30);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        feed.Send(60);
        await speech.Spoken.Task.WaitAsync(TimeSpan.FromSeconds(5));
        feed.Complete();
        await feed.Closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.Complete();
        try
        {
            await run.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(speech.Cancelled.Task.IsCompleted);
            Assert.Equal(["critical"], speech.Messages);
        }
        finally
        {
            speech.CriticalFinished.TrySetResult();
            await run.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task Desktop_interruption_between_updates_is_latched_until_the_next_baseline()
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        string? desktopName = "Default";
        var guard = new WindowsInputDesktopGuard(() => desktopName);
        var output = new ImmediateOutput();
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([new TestRule()]));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        try
        {
            feed.Send(30);
            await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            desktopName = "Winlogon";
            Assert.False(guard.IsOutputAllowed); // The independent desktop monitor observes the lock.
            desktopName = "Default";
            Assert.True(guard.IsOutputAllowed);
            feed.Send(60);
            await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Empty(output.Messages);
            feed.Send(30);
            feed.Send(60);
            await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Single(output.Messages);
        }
        finally
        {
            commands.Writer.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Theory]
    [InlineData(TelemetryStatus.Paused, TelemetryUpdateKind.Status)]
    [InlineData(TelemetryStatus.Stale, TelemetryUpdateKind.Status)]
    [InlineData(TelemetryStatus.Live, TelemetryUpdateKind.Baseline)]
    public async Task A_new_baseline_or_pause_discards_unstarted_old_rule_messages(TelemetryStatus status, TelemetryUpdateKind kind)
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var speech = new TestSpeech { BlockCritical = true };
        var guard = new Guard();
        await using var output = new AnnouncementQueue(speech, guard);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([new BatchRule()]));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(30);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        feed.Send(60);
        await speech.Spoken.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        feed.Send(60, kind, status: status);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        speech.CriticalFinished.TrySetResult();
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["critical"], speech.Messages);
    }

    [Fact]
    public async Task Stop_between_two_rule_submissions_invalidates_the_remaining_candidate()
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var speech = new TestSpeech();
        var guard = new Guard();
        await using var queue = new AnnouncementQueue(speech, guard);
        var output = new StopDuringBatchOutput(queue);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([new BatchRule()]));
        output.Stop = () => app.ExecuteAsync(HotkeyCommand.StopSpeech);
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(30);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        feed.Send(60);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.DoesNotContain("older pending message", speech.Messages);
    }

    [Fact]
    public async Task Stop_discards_the_whole_rule_batch_not_just_its_first_critical_message()
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var speech = new TestSpeech { BlockCritical = true };
        var guard = new Guard();
        await using var output = new AnnouncementQueue(speech, guard);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([new BatchRule()]));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(30);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        feed.Send(60);
        await speech.Spoken.Task.WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.TryWrite(HotkeyCommand.StopSpeech);
        await speech.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["critical"], speech.Messages);
    }

    [Theory]
    [InlineData(TelemetryBaselineReason.Startup)]
    [InlineData(TelemetryBaselineReason.ProfileChanged)]
    [InlineData(TelemetryBaselineReason.WriterChanged)]
    [InlineData(TelemetryBaselineReason.DataGap)]
    public async Task Rules_use_the_single_ordered_stream_and_never_read_current(TelemetryBaselineReason reason)
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var speech = new TestSpeech();
        var guard = new Guard();
        await using var output = new AnnouncementQueue(speech, guard);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([new TestRule()]));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(60, TelemetryUpdateKind.Baseline, reason);
        feed.Send(60);
        feed.Send(30);
        feed.Send(60);
        await speech.Spoken.Task.WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["synthetic condition"], speech.Messages);
        Assert.Equal(0, feed.CurrentReads);
        Assert.Equal(1, feed.Readers);
        Assert.True(feed.ReaderClosed);
    }

    [Fact]
    public async Task Rule_failure_is_observed_without_another_hotkey_and_closes_readers()
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var speech = new TestSpeech();
        var guard = new Guard();
        await using var output = new AnnouncementQueue(speech, guard);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([new FailingRule()]));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(10);
        await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.True(feed.ReaderClosed);
        Assert.Empty(speech.Messages);
    }

    [Fact]
    public async Task Protected_desktop_updates_do_not_warn_and_unlock_requires_a_baseline()
    {
        var feed = new StreamFeed();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var speech = new TestSpeech();
        var guard = new Guard { IsOutputAllowed = false };
        await using var output = new AnnouncementQueue(speech, guard);
        var app = new ApplicationLifecycle(feed, output, Settings, guard, new TelemetryRuleEngine([new TestRule()]));
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        feed.Send(30);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        guard.IsOutputAllowed = true;
        feed.Send(60);
        await feed.Processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(speech.Messages);
        feed.Send(30);
        feed.Send(60);
        await speech.Spoken.Task.WaitAsync(TimeSpan.FromSeconds(5));
        commands.Writer.Complete();
        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(speech.Messages);
    }

    private static EffectiveSettings Settings => new(ConfiguredLanguage.English, UnitSystem.Metric);

    private sealed class StreamFeed : ITelemetryFeed
    {
        private TelemetrySnapshot current = new(TelemetryStatus.Disconnected, 0, null);
        public bool AllowCurrentReads { get; init; }
        private readonly Channel<TelemetryUpdate> updates = Channel.CreateUnbounded<TelemetryUpdate>();
        public Channel<bool> Processed { get; } = Channel.CreateUnbounded<bool>();
        public TaskCompletionSource Closed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int CurrentReads { get; private set; }
        public int Readers { get; private set; }
        public bool ReaderClosed { get; private set; }
        public TelemetrySnapshot Current { get { CurrentReads++; return AllowCurrentReads ? current : throw new InvalidOperationException("Rules must not read Current."); } }
        public IAsyncEnumerable<TelemetryUpdate> Updates => Read();
        public void Complete() => updates.Writer.Complete();
        public void SendUpdate(TelemetryUpdate update) => updates.Writer.TryWrite(update);
        public void Send(TelemetrySnapshot snapshot) { current = snapshot; updates.Writer.TryWrite(new(snapshot)); }
        public void Send(double value, TelemetryUpdateKind kind = TelemetryUpdateKind.Continuous, TelemetryBaselineReason? reason = null,
            TelemetryStatus status = TelemetryStatus.Live)
        {
            current = new(status, 1, value);
            updates.Writer.TryWrite(new(current, kind, reason));
        }
        private async IAsyncEnumerable<TelemetryUpdate> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            Readers++;
            try
            {
                await foreach (var update in updates.Reader.ReadAllAsync(cancellationToken))
                {
                    yield return update;
                    Processed.Writer.TryWrite(true);
                }
            }
            finally { ReaderClosed = true; Closed.TrySetResult(); }
        }
    }

    private sealed class TestRule : ITelemetryRule
    {
        public IReadOnlyList<RuleSignal> Evaluate(TelemetrySnapshot snapshot) =>
            [new("synthetic", snapshot.SpeedMetresPerSecond >= 50, snapshot.SpeedMetresPerSecond <= 40,
                new(MessagePriority.Automatic, "synthetic condition"))];
    }

    private sealed class FailingRule : ITelemetryRule
    {
        public IReadOnlyList<RuleSignal> Evaluate(TelemetrySnapshot snapshot) => throw new InvalidOperationException("Rule failure");
    }

    private sealed class BatchRule : ITelemetryRule
    {
        public IReadOnlyList<RuleSignal> Evaluate(TelemetrySnapshot snapshot) =>
        [
            new("critical", snapshot.SpeedMetresPerSecond >= 50, snapshot.SpeedMetresPerSecond <= 40, new(MessagePriority.Critical, "critical")),
            new("other", snapshot.SpeedMetresPerSecond >= 50, snapshot.SpeedMetresPerSecond <= 40, new(MessagePriority.Automatic, "older pending message")),
        ];
    }

    private sealed class Guard : IOutputGuard
    {
        public bool IsOutputAllowed { get; set; } = true;
    }

    private sealed class StopOnSecondCheckGuard : IOutputGuard
    {
        public int RemainingChecks;
        public Action? Stop { get; set; }
        public bool IsOutputAllowed
        {
            get { if (Interlocked.Decrement(ref RemainingChecks) == 0) Stop?.Invoke(); return true; }
        }
    }

    private sealed class ImmediateOutput : IAnnouncementOutput
    {
        public List<Announcement> Messages { get; } = [];
        public Channel<Announcement> Received { get; } = Channel.CreateUnbounded<Announcement>();
        public ValueTask AnnounceAsync(Announcement announcement, CancellationToken cancellationToken = default)
        {
            Messages.Add(announcement);
            Received.Writer.TryWrite(announcement);
            return ValueTask.CompletedTask;
        }
        public ValueTask StopAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }

    private sealed class StopDuringBatchOutput(IAnnouncementOutput queue) : IAnnouncementOutput
    {
        private bool stopped;
        public Func<ValueTask>? Stop { get; set; }
        public ValueTask StopAsync(CancellationToken cancellationToken = default) => queue.StopAsync(cancellationToken);
        public ValueTask AnnounceAsync(Announcement announcement, CancellationToken cancellationToken = default)
        {
            var result = queue.AnnounceAsync(announcement, cancellationToken);
            if (!stopped)
            {
                stopped = true;
                Stop!().GetAwaiter().GetResult();
            }
            return result;
        }
    }

    private sealed class TestSpeech : ISpeechBackend
    {
        public bool BlockCritical { get; init; }
        public List<string> Messages { get; } = [];
        public TaskCompletionSource Spoken { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CriticalFinished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void EnsureAvailable() { }
        public void CancelSpeech()
        {
            Cancelled.TrySetResult();
            CriticalFinished.TrySetResult();
        }
        public async ValueTask SpeakAsync(string text, MessagePriority priority, CancellationToken cancellationToken)
        {
            Messages.Add(text);
            Spoken.TrySetResult();
            if (BlockCritical && priority == MessagePriority.Critical)
                await CriticalFinished.Task.WaitAsync(cancellationToken);
        }
    }
}
