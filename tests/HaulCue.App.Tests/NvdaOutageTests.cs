using HaulCue.Core;
using HaulCue.Telemetry;
using System.Diagnostics;
using System.Threading.Channels;

namespace HaulCue.App.Tests;

// Drives the real lifecycle, queue, written-speech wrapper and controller client.
// Only the native NVDA boundary is synthetic, so NVDA itself is never touched.
public sealed class NvdaOutageTests
{
    private const int RpcServerUnavailable = 1722;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task A_lone_control_stop_rejected_by_nvda_does_not_end_the_application()
    {
        var nvda = new ScriptedNvda { CancelResult = RpcServerUnavailable };
        await using var app = new RunningApplication(nvda);

        app.Press(HotkeyCommand.StopSpeech);
        await nvda.WaitForCancelCallsAsync(1);

        await app.FinishAsync();
        Assert.Empty(nvda.Spoken);
    }

    [Fact]
    public async Task Queries_and_repeated_stops_during_the_outage_are_discarded_without_a_failure()
    {
        var nvda = new ScriptedNvda { CancelResult = RpcServerUnavailable, SpeakResult = RpcServerUnavailable };
        await using var app = new RunningApplication(nvda);

        app.Press(HotkeyCommand.StopSpeech);
        app.Press(HotkeyCommand.Speed);
        app.Press(HotkeyCommand.StopSpeech);
        app.Press(HotkeyCommand.Navigation);
        app.Press(HotkeyCommand.StopSpeech);

        await app.FinishAsync();
        Assert.Empty(nvda.Spoken);
    }

    [Fact]
    public async Task Speech_returns_without_a_restart_once_nvda_answers_again()
    {
        var nvda = new ScriptedNvda { CancelResult = RpcServerUnavailable, SpeakResult = RpcServerUnavailable };
        await using var app = new RunningApplication(nvda, speedKilometresPerHour: 80);
        app.Press(HotkeyCommand.StopSpeech);
        app.Press(HotkeyCommand.Speed);
        await app.DrainAsync();

        nvda.CancelResult = 0;
        nvda.SpeakResult = 0;
        app.Press(HotkeyCommand.Navigation);

        await app.FinishAsync();
        // The speed asked for during the outage must not be replayed later.
        var spoken = Assert.Single(nvda.Spoken);
        Assert.StartsWith("Reststrecke", spoken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_message_nvda_refuses_to_speak_is_dropped_and_the_next_one_is_spoken()
    {
        var nvda = new ScriptedNvda { SpeakResult = RpcServerUnavailable };
        await using var app = new RunningApplication(nvda, speedKilometresPerHour: 80);
        app.Press(HotkeyCommand.Speed);
        await app.DrainAsync();

        nvda.SpeakResult = 0;
        app.Press(HotkeyCommand.Navigation);

        await app.FinishAsync();
        var spoken = Assert.Single(nvda.Spoken);
        Assert.StartsWith("Reststrecke", spoken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_automatic_warning_during_the_outage_is_dropped_without_ending_the_application()
    {
        var nvda = new ScriptedNvda { CancelResult = RpcServerUnavailable, SpeakResult = RpcServerUnavailable };
        await using var app = new RunningApplication(nvda);
        app.Press(HotkeyCommand.StopSpeech);
        await app.DrainAsync();

        await app.Output.AnnounceAsync(new Announcement(MessagePriority.Critical, "Kraftstoff kritisch")).AsTask().WaitAsync(Limit);
        await app.Output.AnnounceAsync(new Announcement(MessagePriority.Automatic, "Kraftstoff niedrig")).AsTask().WaitAsync(Limit);

        await app.FinishAsync();
        Assert.Empty(nvda.Spoken);
    }

    [Fact]
    public async Task Automatic_messages_return_on_their_own_once_nvda_confirms_a_cancel()
    {
        var nvda = new ScriptedNvda { CancelResult = RpcServerUnavailable, SpeakResult = RpcServerUnavailable };
        await using var app = new RunningApplication(nvda);
        app.Press(HotkeyCommand.StopSpeech);
        await app.DrainAsync();
        await app.Output.AnnounceAsync(new Announcement(MessagePriority.Automatic, "lost warning")).AsTask().WaitAsync(Limit);

        // No key is pressed: the guard alone has to notice that NVDA is back.
        nvda.CancelResult = 0;
        nvda.SpeakResult = 0;
        await app.Restored.Task.WaitAsync(Limit);
        await app.Output.AnnounceAsync(new Announcement(MessagePriority.Automatic, "Kraftstoff niedrig")).AsTask().WaitAsync(Limit);

        await app.FinishAsync();
        Assert.Equal(["Kraftstoff niedrig"], nvda.Spoken);
        Assert.Equal([(false, RpcServerUnavailable), (true, null)], app.AvailabilityChanges);
    }

    [Fact]
    public async Task A_stop_right_after_nvda_returned_reopens_speech_without_waiting_for_the_guard()
    {
        var nvda = new ScriptedNvda { CancelResult = RpcServerUnavailable };
        // The guard would only retry after thirty seconds.
        await using var app = new RunningApplication(nvda, guardRetryInterval: TimeSpan.FromSeconds(30));
        app.Press(HotkeyCommand.StopSpeech);
        await app.DrainAsync();
        await nvda.WaitForCancelCallsAsync(2);

        nvda.CancelResult = 0;
        app.Press(HotkeyCommand.StopSpeech);
        app.Press(HotkeyCommand.Speed);

        await app.FinishAsync();
        var spoken = Assert.Single(nvda.Spoken);
        Assert.StartsWith("80 Kilometer pro Stunde", spoken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_answer_given_right_after_nvda_returned_is_not_cut_off_by_the_guard()
    {
        var nvda = new ScriptedNvda { CancelResult = RpcServerUnavailable };
        await using var app = new RunningApplication(nvda, guardRetryInterval: TimeSpan.FromMilliseconds(300));
        app.Press(HotkeyCommand.StopSpeech);
        await app.DrainAsync();
        // The stop and the guard's first attempt were both rejected; the guard now pauses.
        await nvda.WaitForRejectedCancelsAsync(2);

        nvda.CancelResult = 0;
        app.Press(HotkeyCommand.Speed);
        await app.DrainAsync();
        Assert.Single(nvda.Spoken);
        var cancelsWhenAnswered = nvda.CancelCalls;

        // The guard wakes up after its pause. The path is open again, so a
        // cancel from it now would interrupt the answer NVDA is speaking.
        await Task.Delay(TimeSpan.FromMilliseconds(900));

        Assert.Equal(cancelsWhenAnswered, nvda.CancelCalls);
        await app.FinishAsync();
    }

    [Fact]
    public async Task Speech_stays_closed_while_nvda_accepts_messages_but_has_not_confirmed_a_cancel()
    {
        // The dangerous half-state: NVDA would speak, but a cancel it rejected
        // may have left older speech running. Nothing new may be handed over.
        var nvda = new ScriptedNvda { CancelResult = RpcServerUnavailable };
        await using var app = new RunningApplication(nvda);
        app.Press(HotkeyCommand.StopSpeech);
        await app.DrainAsync();

        app.Press(HotkeyCommand.Speed);
        await app.DrainAsync();
        await app.Output.AnnounceAsync(new Announcement(MessagePriority.Critical, "Kraftstoff kritisch")).AsTask().WaitAsync(Limit);

        await app.FinishAsync();
        Assert.Empty(nvda.Spoken);
    }

    [Fact]
    public async Task Stops_pressed_while_nvda_hangs_do_not_pile_up_behind_the_stuck_call()
    {
        var nvda = new ScriptedNvda { HangCancel = true };
        await using var app = new RunningApplication(nvda, cancellationAttemptTimeout: TimeSpan.FromMilliseconds(200));
        try
        {
            var elapsed = Stopwatch.StartNew();
            for (var press = 0; press < 20; press++) app.Press(HotkeyCommand.StopSpeech);
            await app.DrainAsync();

            // One press may wait for the safety timeout; the other nineteen must not each wait again.
            Assert.InRange(elapsed.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(2));
        }
        finally
        {
            nvda.ReleaseHungCalls();
        }

        await app.FinishAsync();
    }

    private sealed class RunningApplication : IAsyncDisposable
    {
        private readonly Channel<HotkeyCommand> commands = Channel.CreateUnbounded<HotkeyCommand>();
        private readonly ApplicationLifecycle lifecycle;
        private readonly Task run;
        private readonly CountingOutput counted;
        private readonly ScriptedNvda nvda;
        private readonly NvdaControllerClient client;
        private int pressed;

        private readonly Lock availabilityGate = new();
        private readonly List<(bool Available, int? Code)> availabilityChanges = [];

        public RunningApplication(
            ScriptedNvda nvda,
            double speedKilometresPerHour = 80,
            TimeSpan? cancellationAttemptTimeout = null,
            TimeSpan? guardRetryInterval = null)
        {
            var telemetry = new SyntheticTelemetryFeed(
                new TelemetrySnapshot(TelemetryStatus.Live, 1, speedKilometresPerHour / 3.6));
            this.nvda = nvda;
            client = new NvdaControllerClient(
                nvda,
                cancellationAttemptTimeout: cancellationAttemptTimeout,
                lateCancellationRetryInterval: guardRetryInterval ?? TimeSpan.FromMilliseconds(10),
                availabilityChanged: (available, code) =>
                {
                    lock (availabilityGate) availabilityChanges.Add((available, code));
                    if (available) Restored.TrySetResult();
                });
            var guard = new AllowOutput();
            Queue = new AnnouncementQueue(new WrittenSpeechBackend(client, new MessageHistory(guard)), guard);
            counted = new CountingOutput(Queue);
            lifecycle = new ApplicationLifecycle(
                telemetry,
                counted,
                new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
                guard);
            run = lifecycle.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        }

        public AnnouncementQueue Queue { get; }

        // Messages that do not come from a key, such as warnings and connection notices.
        public IAnnouncementOutput Output => Queue;

        public TaskCompletionSource Restored { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<(bool Available, int? Code)> AvailabilityChanges
        {
            get { lock (availabilityGate) return [.. availabilityChanges]; }
        }

        public void Press(HotkeyCommand command)
        {
            Interlocked.Increment(ref pressed);
            Assert.True(commands.Writer.TryWrite(command));
        }

        // Waits until every pressed key was handed to the output, or the application ended.
        public async Task DrainAsync()
        {
            var waited = Stopwatch.StartNew();
            while (counted.Completed < Volatile.Read(ref pressed))
            {
                if (run.IsCompleted) await run;
                Assert.True(waited.Elapsed < Limit, "The command reader did not process every key.");
                await Task.Delay(5);
            }
        }

        public async Task FinishAsync()
        {
            commands.Writer.TryComplete();
            await run.WaitAsync(Limit);
        }

        public async ValueTask DisposeAsync()
        {
            commands.Writer.TryComplete();
            try { await run.WaitAsync(Limit); }
            catch (Exception error) when (error is not OutOfMemoryException) { }
            await Queue.DisposeAsync();

            // A test may end during the outage. Let NVDA answer again so the
            // guard confirms a cancel and stops; otherwise it would keep
            // retrying, and starting a thread per attempt, under later tests.
            nvda.CancelResult = 0;
            nvda.SpeakResult = 0;
            nvda.ReleaseHungCalls();
            nvda.ReleaseSpeech();
            var waited = Stopwatch.StartNew();
            while (client.IsSpeechPathClosed && waited.Elapsed < Limit) await Task.Delay(5);
        }
    }

    private sealed class AllowOutput : IOutputGuard
    {
        public bool IsOutputAllowed => true;
    }
}
