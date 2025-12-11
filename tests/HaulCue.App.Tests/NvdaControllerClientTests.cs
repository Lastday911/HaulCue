using HaulCue.Core;
using System.ComponentModel;

namespace HaulCue.App.Tests;

public sealed class NvdaControllerClientTests
{
    [Fact]
    public void Availability_uses_the_controller_return_code()
    {
        var native = new RecordingNativeController();
        var client = new NvdaControllerClient(native);

        client.EnsureAvailable();

        Assert.Equal(1, native.TestCount);
    }

    [Fact]
    public void Nonzero_controller_return_code_becomes_a_windows_error()
    {
        var client = new NvdaControllerClient(
            new RecordingNativeController { TestResult = 5 });

        var error = Assert.Throws<Win32Exception>(client.EnsureAvailable);

        Assert.Equal(5, error.NativeErrorCode);
    }

    [Fact]
    public async Task Noncritical_speech_uses_the_nonblocking_text_api_without_implicit_cancel()
    {
        var native = new RecordingNativeController();
        var client = new NvdaControllerClient(native);

        await client.SpeakAsync("HaulCue message", MessagePriority.Automatic);

        Assert.Equal(["HaulCue message"], native.TextMessages);
        Assert.Empty(native.SsmlMessages);
        Assert.Equal(0, native.CancelCount);
        Assert.Equal(0, native.TestCount);
    }

    [Fact]
    public async Task Stop_reaches_nvda_cancel_when_a_noncritical_native_call_blocks()
    {
        var native = new RecordingNativeController { BlockTextSpeech = true };
        var client = new NvdaControllerClient(
            native,
            noncriticalSpeechTimeout: TimeSpan.FromSeconds(5),
            cancellationAttemptTimeout: TimeSpan.FromMilliseconds(100));
        var queue = new AnnouncementQueue(client, AllowOutput.Instance);
        var announcement = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "blocked text")).AsTask();
        await native.TextSpeechStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        try
        {
            await Task.Run(async () => await queue.StopAsync())
                .WaitAsync(TimeSpan.FromMilliseconds(500));
            await announcement.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(2, native.CancelCount);
        }
        finally
        {
            native.ReleaseTextSpeech();
            await queue.DisposeAsync();
        }
    }

    [Fact]
    public async Task Noncritical_watchdog_fails_instead_of_hanging_and_speech_returns_after_the_confirmed_cancel()
    {
        var native = new RecordingNativeController { BlockTextSpeech = true };
        var client = new NvdaControllerClient(
            native,
            noncriticalSpeechTimeout: TimeSpan.FromMilliseconds(50));

        try
        {
            var error = await Assert.ThrowsAsync<SpeechUnavailableException>(async () =>
                await client.SpeakAsync("blocked text", MessagePriority.Automatic));
            Assert.Contains("safety timeout", error.Message, StringComparison.Ordinal);
            Assert.IsType<TimeoutException>(error.InnerException);
            Assert.Equal(1460, error.NativeErrorCode);
            // The cancel released the stuck call and was confirmed after it had returned.
            Assert.Equal(2, native.CancelCount);
            native.ReleaseTextSpeech();
            await client.SpeakAsync("later text", MessagePriority.Automatic);
            Assert.Equal(["blocked text", "later text"], native.TextMessages);
        }
        finally
        {
            native.ReleaseTextSpeech();
        }
    }

    [Theory]
    [InlineData(MessagePriority.Automatic)]
    [InlineData(MessagePriority.Critical)]
    public async Task Stop_prevents_a_scheduled_native_speech_call_from_starting_late(
        MessagePriority priority)
    {
        var native = new RecordingNativeController();
        var scheduler = new GatedTaskScheduler();
        var client = new NvdaControllerClient(native, speechCallScheduler: scheduler);
        await using var queue = new AnnouncementQueue(client, AllowOutput.Instance);
        var announcement = queue.AnnounceAsync(
            new Announcement(priority, "must never start")).AsTask();
        await scheduler.TaskQueued.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await queue.StopAsync();
        scheduler.ReleaseAll();

        await announcement.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(native.TextMessages);
        Assert.Empty(native.SsmlMessages);
        Assert.Equal(2, native.CancelCount);
    }

    [Theory]
    [InlineData(MessagePriority.Automatic)]
    [InlineData(MessagePriority.Critical)]
    public async Task Stop_prevents_an_admitted_native_call_from_starting_after_cancellation(
        MessagePriority priority)
    {
        var native = new RecordingNativeController();
        var admitted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var releaseAdmission = new ManualResetEventSlim(false);
        var client = new NvdaControllerClient(
            native,
            cancellationAttemptTimeout: TimeSpan.FromSeconds(30),
            beforeNativeSpeechCall: () =>
            {
                admitted.TrySetResult();
                releaseAdmission.Wait(TimeSpan.FromSeconds(5));
            });
        await using var queue = new AnnouncementQueue(client, AllowOutput.Instance);
        var announcement = queue.AnnounceAsync(
            new Announcement(priority, "admitted text")).AsTask();
        await admitted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var stop = Task.Run(async () => await queue.StopAsync());
        try
        {
            await native.SecondCancellationStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.False(stop.IsCompleted);
        }
        finally
        {
            releaseAdmission.Set();
        }

        await stop.WaitAsync(TimeSpan.FromSeconds(5));
        await announcement.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(native.TextMessages);
        Assert.Empty(native.SsmlMessages);
        Assert.True(native.CancelCount >= 3);
    }

    [Fact]
    public async Task Admission_timeout_keeps_cancelling_until_the_old_owner_has_exited()
    {
        var native = new RecordingNativeController
        {
            BlockCancellationNumber = 3,
            FailCancellationNumber = 4,
        };
        var admitted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        using var releaseAdmission = new ManualResetEventSlim(false);
        var client = new NvdaControllerClient(
            native,
            cancellationAttemptTimeout: TimeSpan.FromMilliseconds(50),
            lateCancellationRetryInterval: TimeSpan.FromMilliseconds(10),
            beforeNativeSpeechCall: () =>
            {
                admitted.TrySetResult();
                releaseAdmission.Wait(TimeSpan.FromSeconds(5));
            });
        await using var queue = new AnnouncementQueue(client, AllowOutput.Instance);
        var announcement = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "late critical text")).AsTask();
        await admitted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var stop = Task.Run(async () => await queue.StopAsync());
        try
        {
            // The stop itself gives up after the safety timeout without failing.
            await stop.WaitAsync(TimeSpan.FromSeconds(5));
            await native.ThirdCancellationStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            releaseAdmission.Set();
            native.ReleaseCancellation();
        }

        await announcement.WaitAsync(TimeSpan.FromSeconds(5));
        await native.FourthCancellationStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await native.FifthCancellationStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(native.SsmlMessages);
    }

    [Fact]
    public async Task Failed_final_cancellation_reopens_speech_only_after_a_retry_succeeds()
    {
        var native = new RecordingNativeController
        {
            BlockCancellationNumber = 3,
            FailCancellationNumber = 2,
        };
        var scheduler = new GatedTaskScheduler();
        var client = new NvdaControllerClient(
            native,
            speechCallScheduler: scheduler,
            // This test deliberately gates scheduling and cancellation; the separate
            // watchdog test verifies the bounded native-call failure path.
            noncriticalSpeechTimeout: TimeSpan.FromSeconds(30),
            lateCancellationRetryInterval: TimeSpan.FromMilliseconds(10));
        var speech = client.SpeakAsync(
            "must remain cancelled",
            MessagePriority.Automatic).AsTask();
        try
        {
            await scheduler.TaskQueued.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var rejected = Assert.Throws<SpeechUnavailableException>(client.CancelSpeech);
            Assert.Equal(1722, rejected.NativeErrorCode);
            await native.ThirdCancellationStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            scheduler.ReleaseAll();

            // The retry holds the admission while NVDA has not answered it.
            Assert.False(speech.IsCompleted);
            var closed = await Assert.ThrowsAsync<SpeechUnavailableException>(async () =>
                await client.SpeakAsync("speech while closed", MessagePriority.Automatic));
            Assert.Equal(1722, closed.NativeErrorCode);
        }
        finally
        {
            native.ReleaseCancellation();
            scheduler.ReleaseAll();
        }

        await speech.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(native.TextMessages);
        // The path was opened before the admission was released to the old call.
        var later = client.SpeakAsync("later speech", MessagePriority.Automatic).AsTask();
        await scheduler.WaitForQueuedTaskAsync();
        scheduler.ReleaseAll();
        await later.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["later speech"], native.TextMessages);
    }

    [Fact]
    public async Task Guidance_speech_uses_synchronous_normal_priority_ssml_until_nvda_finishes()
    {
        var native = new RecordingNativeController();
        var client = new NvdaControllerClient(native);

        var speech = client.SpeakAsync(
            "Tankstelle <voraus>",
            MessagePriority.Guidance).AsTask();
        await native.CriticalSpeechStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // HaulCue must know when the announcement has ended, and it must queue
        // behind running speech instead of cutting it off.
        Assert.False(speech.IsCompleted);
        var ssml = Assert.Single(native.SsmlMessages);
        Assert.Contains("Tankstelle &lt;voraus&gt;", ssml, StringComparison.Ordinal);
        Assert.Equal(-1, native.LastSymbolLevel);
        Assert.Equal(0, native.LastSpeechPriority);
        Assert.Equal(0, native.LastAsynchronous);

        native.CompleteCriticalSpeech();
        await speech.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Cancelling_releases_a_synchronous_guidance_call_as_an_expected_interruption()
    {
        var native = new RecordingNativeController();
        var client = new NvdaControllerClient(native);
        var speech = client.SpeakAsync(
            "active guidance",
            MessagePriority.Guidance).AsTask();
        await native.CriticalSpeechStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        client.CancelSpeech();

        await speech.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Critical_speech_uses_synchronous_now_ssml_until_nvda_finishes()
    {
        var native = new RecordingNativeController();
        var client = new NvdaControllerClient(native);

        var speech = client.SpeakAsync(
            "Critical <warning>",
            MessagePriority.Critical).AsTask();
        await native.CriticalSpeechStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(speech.IsCompleted);
        var ssml = Assert.Single(native.SsmlMessages);
        Assert.Contains("Critical &lt;warning&gt;", ssml, StringComparison.Ordinal);
        Assert.Equal(-1, native.LastSymbolLevel);
        Assert.Equal(2, native.LastSpeechPriority);
        Assert.Equal(0, native.LastAsynchronous);

        native.CompleteCriticalSpeech();
        await speech.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Cancelling_releases_a_synchronous_critical_call_as_an_expected_interruption()
    {
        var native = new RecordingNativeController();
        var client = new NvdaControllerClient(native);
        var speech = client.SpeakAsync(
            "active critical",
            MessagePriority.Critical).AsTask();
        await native.CriticalSpeechStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        client.CancelSpeech();

        await speech.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, native.CancelCount);
    }

    [Fact]
    public async Task Critical_watchdog_cancels_and_fails_instead_of_hanging_forever()
    {
        var native = new RecordingNativeController();
        var client = new NvdaControllerClient(native, TimeSpan.FromMilliseconds(50));

        var error = await Assert.ThrowsAsync<SpeechUnavailableException>(async () =>
            await client.SpeakAsync("critical timeout", MessagePriority.Critical));

        Assert.Contains("safety timeout", error.Message, StringComparison.Ordinal);
        Assert.IsType<TimeoutException>(error.InnerException);
        Assert.Equal(2, native.CancelCount);
        // NVDA confirmed the cancel after the stuck call had returned.
        await client.SpeakAsync("later automatic", MessagePriority.Automatic);
        Assert.Single(native.SsmlMessages);
        Assert.Equal(["later automatic"], native.TextMessages);
    }

    [Fact]
    public async Task Critical_watchdog_still_fails_promptly_when_nvda_cancel_blocks()
    {
        var native = new RecordingNativeController { BlockCancellation = true };
        var client = new NvdaControllerClient(
            native,
            criticalSpeechTimeout: TimeSpan.FromMilliseconds(50),
            cancellationAttemptTimeout: TimeSpan.FromMilliseconds(50));
        var speech = client.SpeakAsync(
            "critical blocked cancellation",
            MessagePriority.Critical).AsTask();
        await native.CriticalSpeechStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        try
        {
            var assertion = Assert.ThrowsAsync<SpeechUnavailableException>(async () => await speech);
            await native.CancellationStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await assertion.WaitAsync(TimeSpan.FromMilliseconds(500));
            // No cancel has been confirmed yet, so nothing new may be spoken.
            await Assert.ThrowsAsync<SpeechUnavailableException>(async () =>
                await client.SpeakAsync("later automatic", MessagePriority.Automatic));
            Assert.Empty(native.TextMessages);
        }
        finally
        {
            native.ReleaseCancellation();
        }
    }

    [Fact]
    public async Task A_warning_spoken_after_speech_reopened_is_not_cancelled_by_the_guard_waiting_for_admission()
    {
        var nvda = new ScriptedNvda { CancelResult = 1722 };
        var client = new NvdaControllerClient(
            nvda,
            lateCancellationRetryInterval: TimeSpan.FromMilliseconds(300));
        Assert.Throws<SpeechUnavailableException>(client.CancelSpeech);
        await nvda.WaitForRejectedCancelsAsync(2);

        nvda.CancelResult = 0;
        client.CancelSpeech();
        nvda.HoldSpeech = true;
        var warning = client.SpeakAsync("critical warning", MessagePriority.Critical).AsTask();
        try
        {
            await nvda.WaitForSpeechCallsAsync(1);
            var cancelsWhenSpeaking = nvda.CancelCalls;

            // The guard wakes up while the warning holds the admission inside NVDA.
            await Task.Delay(TimeSpan.FromMilliseconds(900));

            Assert.Equal(cancelsWhenSpeaking, nvda.CancelCalls);
        }
        finally
        {
            nvda.ReleaseSpeech();
        }

        await warning.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_stop_that_times_out_is_one_failure_and_each_guard_attempt_another()
    {
        // Counting one outage twice would let a cancellation that began after
        // it look outdated, and speech would stay closed for another retry.
        var nvda = new ScriptedNvda { HangCancel = true };
        var client = new NvdaControllerClient(
            nvda,
            cancellationAttemptTimeout: TimeSpan.FromMilliseconds(100),
            lateCancellationRetryInterval: TimeSpan.FromSeconds(30));
        try
        {
            Assert.Throws<SpeechUnavailableException>(client.CancelSpeech);

            // The guard tries once behind the stuck call and then pauses for thirty seconds.
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (client.SpeechPathFailureCount < 2 && waited.Elapsed < TimeSpan.FromSeconds(5)) await Task.Delay(5);
            await Task.Delay(TimeSpan.FromMilliseconds(200));

            Assert.Equal(2, client.SpeechPathFailureCount);

            // A further stop behind the stuck call is one more failure, not two.
            Assert.Throws<SpeechUnavailableException>(client.CancelSpeech);
            Assert.Equal(3, client.SpeechPathFailureCount);
        }
        finally
        {
            nvda.ReleaseHungCalls();
        }

        // Once the stuck call has returned, an ordinary stop reopens speech.
        var reopening = System.Diagnostics.Stopwatch.StartNew();
        while (client.IsSpeechPathClosed && reopening.Elapsed < TimeSpan.FromSeconds(5))
        {
            try { client.CancelSpeech(); }
            catch (SpeechUnavailableException) { await Task.Delay(5); }
        }

        Assert.False(client.IsSpeechPathClosed);
    }

    [Fact]
    public async Task A_message_nvda_itself_interrupted_still_shows_that_nvda_answers_again()
    {
        List<(bool Available, int? Code)> changes = [];
        var nvda = new ScriptedNvda { SpeakResult = 1722 };
        var client = new NvdaControllerClient(
            nvda,
            availabilityChanged: (available, code) => { lock (changes) changes.Add((available, code)); });
        await Assert.ThrowsAsync<SpeechUnavailableException>(async () =>
            await client.SpeakAsync("refused", MessagePriority.Automatic));

        // 1223: NVDA took the message and something on its side interrupted it.
        nvda.SpeakResult = 1223;
        await client.SpeakAsync("interrupted by NVDA", MessagePriority.Automatic);

        lock (changes) Assert.Equal([(false, 1722), (true, null)], changes);
    }

    [Fact]
    public async Task A_message_discarded_before_it_reached_nvda_says_nothing_about_nvda()
    {
        List<(bool Available, int? Code)> changes = [];
        var nvda = new ScriptedNvda { SpeakResult = 1722 };
        var scheduler = new GatedTaskScheduler();
        var client = new NvdaControllerClient(
            nvda,
            cancellationAttemptTimeout: TimeSpan.FromSeconds(30),
            noncriticalSpeechTimeout: TimeSpan.FromSeconds(30),
            speechCallScheduler: scheduler,
            availabilityChanged: (available, code) => { lock (changes) changes.Add((available, code)); });
        var refused = client.SpeakAsync("refused", MessagePriority.Automatic).AsTask();
        await scheduler.WaitForQueuedTaskAsync();
        scheduler.ReleaseAll();
        await Assert.ThrowsAsync<SpeechUnavailableException>(async () => await refused);

        // A stop supersedes the next message while NVDA has not answered the stop yet.
        var superseded = client.SpeakAsync("superseded", MessagePriority.Automatic).AsTask();
        await scheduler.WaitForQueuedTaskAsync();
        nvda.HangCancel = true;
        var stop = Task.Run(client.CancelSpeech);
        try
        {
            await nvda.WaitForCancelCallsAsync(1);
            scheduler.ReleaseAll();
            await superseded.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(1, nvda.SpeechCallsStarted);
            lock (changes) Assert.Equal([(false, 1722)], changes);
        }
        finally
        {
            nvda.ReleaseHungCalls();
        }

        await stop.WaitAsync(TimeSpan.FromSeconds(5));
        lock (changes) Assert.Equal([(false, 1722), (true, null)], changes);
    }

    [Fact]
    public async Task Queue_cancels_possibly_active_normal_nvda_speech_before_critical_output()
    {
        var native = new RecordingNativeController();
        var client = new NvdaControllerClient(native);
        await using var queue = new AnnouncementQueue(client, AllowOutput.Instance);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "automatic message"));

        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "critical warning")).AsTask();
        await native.CriticalSpeechStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        native.CompleteCriticalSpeech();

        await critical.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, native.CancelCount);
        Assert.Equal(["automatic message"], native.TextMessages);
        Assert.Single(native.SsmlMessages);
    }

    [Fact]
    public void Cancelling_uses_the_global_nvda_cancel_command()
    {
        var native = new RecordingNativeController();
        var client = new NvdaControllerClient(native);

        client.CancelSpeech();

        Assert.Equal(2, native.CancelCount);
    }

    private sealed class RecordingNativeController : INvdaControllerClientNative
    {
        private readonly ManualResetEventSlim releaseCriticalSpeech = new(false);
        private readonly ManualResetEventSlim releaseCancellation = new(false);
        private readonly ManualResetEventSlim releaseTextSpeech = new(false);
        private int criticalResult;

        public int TestResult { get; init; }

        public int TestCount { get; private set; }

        public int CancelCount { get; private set; }

        public bool BlockCancellation { get; init; }

        public int BlockCancellationNumber { get; init; }

        public bool BlockTextSpeech { get; init; }

        public int FailCancellationNumber { get; init; }

        public List<string> TextMessages { get; } = [];

        public List<string> SsmlMessages { get; } = [];

        public int LastSymbolLevel { get; private set; }

        public int LastSpeechPriority { get; private set; }

        public byte LastAsynchronous { get; private set; }

        public TaskCompletionSource CriticalSpeechStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource CancellationStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource SecondCancellationStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource ThirdCancellationStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource FourthCancellationStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource FifthCancellationStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource TextSpeechStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int TestIfRunning()
        {
            TestCount++;
            return TestResult;
        }

        public int CancelSpeech()
        {
            CancelCount++;
            CancellationStarted.TrySetResult();
            if (CancelCount >= 2)
            {
                SecondCancellationStarted.TrySetResult();
            }

            if (CancelCount >= 3)
            {
                ThirdCancellationStarted.TrySetResult();
            }

            if (CancelCount >= 4)
            {
                FourthCancellationStarted.TrySetResult();
            }

            if (CancelCount >= 5)
            {
                FifthCancellationStarted.TrySetResult();
            }

            if (CancelCount == FailCancellationNumber)
            {
                return 1722;
            }

            if (BlockCancellation || CancelCount == BlockCancellationNumber)
            {
                releaseCancellation.Wait(TimeSpan.FromSeconds(5));
            }

            CompleteCriticalSpeech(1223);
            releaseTextSpeech.Set();
            return 0;
        }

        public int SpeakText(string text)
        {
            TextMessages.Add(text);
            TextSpeechStarted.TrySetResult();
            if (BlockTextSpeech)
            {
                releaseTextSpeech.Wait(TimeSpan.FromSeconds(5));
            }

            return 0;
        }

        public int SpeakSsml(
            string ssml,
            int symbolLevel,
            int priority,
            byte asynchronous)
        {
            SsmlMessages.Add(ssml);
            LastSymbolLevel = symbolLevel;
            LastSpeechPriority = priority;
            LastAsynchronous = asynchronous;
            CriticalSpeechStarted.TrySetResult();
            releaseCriticalSpeech.Wait(TimeSpan.FromSeconds(5));
            return criticalResult;
        }

        public void CompleteCriticalSpeech(int result = 0)
        {
            criticalResult = result;
            releaseCriticalSpeech.Set();
        }

        public void ReleaseCancellation()
        {
            releaseCancellation.Set();
        }

        public void ReleaseTextSpeech()
        {
            releaseTextSpeech.Set();
        }
    }

    private sealed class GatedTaskScheduler : TaskScheduler
    {
        private readonly Lock gate = new();
        private readonly List<Task> queued = [];

        public TaskCompletionSource TaskQueued { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override IEnumerable<Task>? GetScheduledTasks()
        {
            lock (gate)
            {
                return [.. queued];
            }
        }

        protected override void QueueTask(Task task)
        {
            lock (gate)
            {
                queued.Add(task);
            }

            TaskQueued.TrySetResult();
        }

        protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued)
            => false;

        public void ReleaseAll()
        {
            Task[] tasks;
            lock (gate)
            {
                tasks = [.. queued];
                queued.Clear();
            }

            foreach (var task in tasks)
            {
                ThreadPool.QueueUserWorkItem(_ => TryExecuteTask(task));
            }
        }

        public async Task WaitForQueuedTaskAsync()
        {
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                lock (gate)
                {
                    if (queued.Count > 0) return;
                }

                Assert.True(waited.Elapsed < TimeSpan.FromSeconds(5), "No speech call was scheduled.");
                await Task.Delay(5);
            }
        }
    }

    private sealed class AllowOutput : IOutputGuard
    {
        public static AllowOutput Instance { get; } = new();

        public bool IsOutputAllowed => true;
    }
}
