using HaulCue.Core;
using System.ComponentModel;

namespace HaulCue.App.Tests;

public sealed class AnnouncementQueueTests
{
    [Fact]
    public async Task Pending_messages_are_spoken_in_confirmed_priority_order()
    {
        var backend = new ControlledSpeechBackend(
            blockFirstMessage: true,
            releaseFirstOnCancel: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var active = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "active automatic")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var automatic = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "queued automatic")).AsTask();
        var connection = queue.AnnounceAsync(
            new Announcement(MessagePriority.ConnectionOrJob, "queued connection")).AsTask();

        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "queued critical")).AsTask();
        backend.ReleaseFirstMessage();

        await Task.WhenAll(active, automatic, connection, critical).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(
            ["active automatic", "queued critical", "queued connection", "queued automatic"],
            backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Manual_announcement_interrupts_speech_and_discards_pending_noncritical_messages()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: true);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var active = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "active automatic")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var obsolete = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "obsolete automatic")).AsTask();

        var manual = queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "manual answer")).AsTask();

        await Task.WhenAll(active, obsolete, manual).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["active automatic", "manual answer"], backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Stop_cancels_nvda_and_discards_pending_haulcue_messages()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: true);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var active = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "active automatic")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var pending = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "queued automatic")).AsTask();

        await queue.StopAsync();

        await Task.WhenAll(active, pending).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["active automatic"], backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task New_manual_answer_interrupts_external_nvda_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "last HaulCue message"));
        backend.RecordExternalMessage("other NVDA output");

        await queue.AnnounceAsync(new Announcement(MessagePriority.Manual, "new answer"));

        Assert.Equal(
            ["last HaulCue message", "other NVDA output", "new answer"],
            backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Secure_screen_suppresses_messages()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        await using var queue = new AnnouncementQueue(backend, DenyOutput.Instance);

        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "must remain silent"));

        Assert.Empty(backend.Messages);
        Assert.Equal(0, backend.CancelCount);
    }

    [Fact]
    public async Task Message_created_on_a_secure_screen_is_discarded_before_unlock()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var guard = new ScriptOutputGuard(false, true, true);
        await using var queue = new AnnouncementQueue(backend, guard);

        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "private job details"));

        Assert.Empty(backend.Messages);
    }

    [Fact]
    public async Task A_manual_answer_whose_interruption_nvda_rejects_is_dropped_without_failing_its_caller()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "active automatic"));
        backend.CancelFailure = new SpeechUnavailableException("NVDA is restarting.", 1722);

        await queue.AnnounceAsync(
                new Announcement(MessagePriority.Manual, "answer during the outage"))
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(5));
        await queue.AnnounceAsync(
                new Announcement(MessagePriority.Automatic, "later automatic"))
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(5));

        // The lost answer is neither spoken late nor does it hold back later messages.
        Assert.Equal(["active automatic", "later automatic"], backend.Messages);
    }

    [Fact]
    public async Task A_stop_nvda_rejects_still_discards_haulcue_messages_and_does_not_fail()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: true, releaseFirstOnCancel: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var active = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "active automatic")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var waiting = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "waiting automatic")).AsTask();
        backend.CancelFailure = new SpeechUnavailableException("NVDA is restarting.", 1722);

        await queue.StopAsync();

        await waiting.WaitAsync(TimeSpan.FromSeconds(5));
        backend.ReleaseFirstMessage();
        await active.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["active automatic"], backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task A_message_the_screen_reader_refuses_is_dropped_and_the_next_one_is_spoken()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false)
        {
            SpeakFailure = new SpeechUnavailableException("NVDA is restarting.", 1722),
        };
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);

        await queue.AnnounceAsync(new Announcement(MessagePriority.Critical, "refused warning"))
            .AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        await queue.AnnounceAsync(new Announcement(MessagePriority.Automatic, "later automatic"))
            .AsTask().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["speak:refused warning", "speak:later automatic"], backend.Operations);
    }

    [Fact]
    public async Task A_caller_that_asked_for_it_is_told_that_the_screen_reader_did_not_take_the_message()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false)
        {
            SpeakFailure = new SpeechUnavailableException("NVDA is restarting.", 1722),
        };
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);

        var error = await Assert.ThrowsAsync<SpeechUnavailableException>(async () =>
            await queue.AnnounceAsync(
                    new Announcement(MessagePriority.Manual, "NVDA speech test"),
                    reportUnavailable: true)
                .AsTask()
                .WaitAsync(TimeSpan.FromSeconds(5)));

        Assert.Equal(1722, error.NativeErrorCode);
    }

    [Fact]
    public async Task A_defect_in_the_speech_backend_is_still_passed_to_the_caller()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false)
        {
            SpeakFailure = new InvalidOperationException("Not a screen reader outage."),
        };
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await queue.AnnounceAsync(new Announcement(MessagePriority.Automatic, "automatic"))
                .AsTask()
                .WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task Failed_nvda_interruption_does_not_replay_or_block_the_failed_message()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "active automatic"));
        backend.CancelFailure = new Win32Exception(5, "NVDA cancellation failed.");

        await Assert.ThrowsAsync<Win32Exception>(async () =>
            await queue.AnnounceAsync(
                new Announcement(MessagePriority.Manual, "failed manual")));
        await queue.AnnounceAsync(
                new Announcement(MessagePriority.Automatic, "later automatic"))
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["active automatic", "later automatic"], backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task First_manual_query_cancels_global_nvda_speech_before_speaking()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);

        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "first manual answer"));

        Assert.Equal(["first manual answer"], backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Manual_query_after_a_completed_critical_message_still_cancels_nvda_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "completed critical"));

        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "manual answer"));

        Assert.Equal(["completed critical", "manual answer"], backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Manual_query_waits_for_active_critical_speech_then_cancels_before_its_answer()
    {
        var backend = new ControlledSpeechBackend(
            blockFirstMessage: true,
            releaseFirstOnCancel: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "active critical")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var manual = queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "manual answer")).AsTask();
        Assert.Equal(0, backend.CancelCount);
        backend.ReleaseFirstMessage();

        await Task.WhenAll(critical, manual).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["active critical", "manual answer"], backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Manual_query_waits_for_dequeued_critical_then_cancels_immediately_before_dispatch()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var guard = new BlockingSecondCheckOutputGuard();
        await using var queue = new AnnouncementQueue(backend, guard);
        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "dequeued critical")).AsTask();
        await guard.WorkerCheckStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var manual = queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "manual answer")).AsTask();
        Assert.Equal(0, backend.CancelCount);
        guard.ReleaseWorkerCheck();

        await Task.WhenAll(critical, manual).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(
            ["speak:dequeued critical", "cancel", "speak:manual answer"],
            backend.Operations);
    }

    [Fact]
    public async Task Manual_query_waits_for_pending_critical_then_cancels_immediately_before_dispatch()
    {
        var backend = new ControlledSpeechBackend(
            blockFirstMessage: true,
            releaseFirstOnCancel: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var automatic = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "active automatic")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "pending critical")).AsTask();

        var manual = queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "manual answer")).AsTask();
        await backend.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(
            ["speak:active automatic", "cancel"],
            backend.Operations);
        backend.ReleaseFirstMessage();

        await Task.WhenAll(automatic, critical, manual).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(
            [
                "speak:active automatic",
                "cancel",
                "speak:pending critical",
                "cancel",
                "speak:manual answer",
            ],
            backend.Operations);
    }

    [Fact]
    public async Task Critical_connection_and_automatic_messages_wait_for_an_active_guidance_announcement()
    {
        var backend = new ControlledSpeechBackend(
            blockFirstMessage: true,
            releaseFirstOnCancel: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var guidance = queue.AnnounceAsync(
            new Announcement(MessagePriority.Guidance, "fuel station ahead")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "critical fuel")).AsTask();
        var connection = queue.AnnounceAsync(
            new Announcement(MessagePriority.ConnectionOrJob, "job delivered")).AsTask();
        var automatic = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "fuel warning")).AsTask();

        Assert.Equal(0, backend.CancelCount);
        Assert.False(guidance.IsCompleted);
        Assert.Equal(["fuel station ahead"], backend.Messages);
        backend.ReleaseFirstMessage();

        await Task.WhenAll(guidance, critical, connection, automatic).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(
            ["speak:fuel station ahead", "speak:critical fuel", "speak:job delivered", "speak:fuel warning"],
            backend.Operations);
    }

    [Fact]
    public async Task An_explicit_query_interrupts_an_active_guidance_announcement()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: true);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var guidance = queue.AnnounceAsync(
            new Announcement(MessagePriority.Guidance, "fuel station ahead")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var manual = queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "manual answer")).AsTask();

        await Task.WhenAll(guidance, manual).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(
            ["speak:fuel station ahead", "cancel", "speak:manual answer"],
            backend.Operations);
    }

    [Fact]
    public async Task Stop_interrupts_an_active_guidance_announcement()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: true);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var guidance = queue.AnnounceAsync(
            new Announcement(MessagePriority.Guidance, "fuel station ahead")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await queue.StopAsync();

        await guidance.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, backend.CancelCount);
    }

    [Theory]
    [InlineData(MessagePriority.Automatic)]
    [InlineData(MessagePriority.ConnectionOrJob)]
    [InlineData(MessagePriority.Manual)]
    public async Task A_guidance_announcement_never_cuts_off_other_speech(MessagePriority earlier)
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(new Announcement(earlier, "earlier message"));
        var cancelsBefore = backend.CancelCount;

        await queue.AnnounceAsync(new Announcement(MessagePriority.Guidance, "fuel station ahead"));

        Assert.Equal(cancelsBefore, backend.CancelCount);
        Assert.Equal(["earlier message", "fuel station ahead"], backend.Messages);
    }

    [Fact]
    public async Task After_a_finished_guidance_announcement_nothing_earlier_is_left_to_interrupt()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(new Announcement(MessagePriority.Automatic, "earlier message"));
        await queue.AnnounceAsync(new Announcement(MessagePriority.Guidance, "fuel station ahead"));

        await queue.AnnounceAsync(new Announcement(MessagePriority.ConnectionOrJob, "job delivered"));

        Assert.Equal(
            ["speak:earlier message", "speak:fuel station ahead", "speak:job delivered"],
            backend.Operations);
    }

    [Fact]
    public async Task After_a_finished_guidance_announcement_a_critical_message_interrupts_automatic_speech_as_before()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(new Announcement(MessagePriority.Guidance, "fuel station ahead"));
        await queue.AnnounceAsync(new Announcement(MessagePriority.Automatic, "long automatic message"));

        await queue.AnnounceAsync(new Announcement(MessagePriority.Critical, "critical fuel"));

        Assert.Equal(
            ["speak:fuel station ahead", "speak:long automatic message", "cancel", "speak:critical fuel"],
            backend.Operations);
    }

    [Fact]
    public async Task Locking_windows_cancels_active_critical_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: true);
        var guard = new MutableMonitoredOutputGuard();
        await using var queue = new AnnouncementQueue(backend, guard);
        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "private critical details")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        guard.IsOutputAllowed = false;

        await backend.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await critical.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Locking_windows_cancels_possibly_active_noncritical_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var guard = new MutableMonitoredOutputGuard();
        await using var queue = new AnnouncementQueue(backend, guard);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "private automatic details"));

        guard.IsOutputAllowed = false;

        await backend.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Locked_windows_retries_a_transient_nvda_cancellation_failure()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: true)
        {
            CancelFailure = new Win32Exception(1722, "Transient NVDA failure."),
        };
        var guard = new MutableMonitoredOutputGuard();
        await using var queue = new AnnouncementQueue(backend, guard);
        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "private critical details")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        guard.IsOutputAllowed = false;

        await backend.SecondCancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await critical.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, backend.CancelCount);
    }

    [Fact]
    public async Task Stop_invalidates_a_message_already_dequeued_before_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var guard = new BlockingSecondCheckOutputGuard();
        await using var queue = new AnnouncementQueue(backend, guard);
        var message = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "must be stopped")).AsTask();
        await guard.WorkerCheckStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await queue.StopAsync();
        guard.ReleaseWorkerCheck();
        await message.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Empty(backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Manual_query_invalidates_a_dequeued_noncritical_message_before_cancelling()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var guard = new BlockingSecondCheckOutputGuard();
        await using var queue = new AnnouncementQueue(backend, guard);
        var obsolete = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "obsolete automatic")).AsTask();
        await guard.WorkerCheckStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var manual = queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "manual answer")).AsTask();
        guard.ReleaseWorkerCheck();
        await Task.WhenAll(obsolete, manual).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["manual answer"], backend.Messages);
        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Critical_message_invalidates_a_dequeued_automatic_message_before_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var guard = new BlockingSecondCheckOutputGuard();
        await using var queue = new AnnouncementQueue(backend, guard);
        var obsolete = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "obsolete automatic")).AsTask();
        await guard.WorkerCheckStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "critical warning")).AsTask();
        guard.ReleaseWorkerCheck();
        await Task.WhenAll(obsolete, critical).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["critical warning"], backend.Messages);
    }

    [Fact]
    public async Task Connection_message_invalidates_a_dequeued_automatic_message_before_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var guard = new BlockingSecondCheckOutputGuard();
        await using var queue = new AnnouncementQueue(backend, guard);
        var obsolete = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "obsolete automatic")).AsTask();
        await guard.WorkerCheckStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var connection = queue.AnnounceAsync(
            new Announcement(MessagePriority.ConnectionOrJob, "connection event")).AsTask();
        guard.ReleaseWorkerCheck();
        await Task.WhenAll(obsolete, connection).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["speak:connection event"], backend.Operations);
    }

    [Fact]
    public async Task Locking_windows_during_a_failed_priority_cancel_retries_the_cancel()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false)
        {
            BlockFirstCancellation = true,
            CancelFailure = new Win32Exception(1722, "Transient NVDA failure."),
        };
        var guard = new MutableMonitoredOutputGuard();
        await using var queue = new AnnouncementQueue(backend, guard);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "private automatic details"));

        var manual = Task.Run(async () => await queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "manual answer")));
        await backend.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        guard.IsOutputAllowed = false;
        await guard.DeniedObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        backend.ReleaseFirstCancellation();

        await manual.WaitAsync(TimeSpan.FromSeconds(5));
        await backend.SecondCancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, backend.CancelCount);
        Assert.Equal(["private automatic details"], backend.Messages);
    }

    [Fact]
    public async Task Stop_supersedes_an_announcement_whose_priority_cancel_is_in_flight()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false)
        {
            BlockFirstCancellation = true,
        };
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "initial automatic"));
        var manual = Task.Run(async () => await queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "must be stopped")));
        await backend.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var stop = Task.Run(async () => await queue.StopAsync());
        await Task.Delay(TimeSpan.FromMilliseconds(50));
        backend.ReleaseFirstCancellation();

        await Task.WhenAll(manual, stop).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["initial automatic"], backend.Messages);
    }

    [Fact]
    public async Task Critical_reservation_blocks_lower_priority_dispatch_during_cancellation()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false)
        {
            BlockFirstCancellation = true,
        };
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "initial automatic"));
        var critical = Task.Run(async () => await queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "reserved critical")));
        await backend.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var connection = queue.AnnounceAsync(
            new Announcement(MessagePriority.ConnectionOrJob, "connection event")).AsTask();
        await Task.Delay(TimeSpan.FromMilliseconds(50));
        Assert.Equal(["initial automatic"], backend.Messages);
        backend.ReleaseFirstCancellation();

        await Task.WhenAll(critical, connection).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(
            ["initial automatic", "reserved critical", "connection event"],
            backend.Messages);
    }

    [Fact]
    public async Task Critical_inherits_a_pending_interruption_before_it_can_dispatch()
    {
        var backend = new ControlledSpeechBackend(
            blockFirstMessage: true,
            releaseFirstOnCancel: false);
        var scheduler = new GatedTaskScheduler();
        await using var queue = new AnnouncementQueue(
            backend,
            AllowOutput.Instance,
            scheduler);
        var automatic = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "initial automatic")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var connection = queue.AnnounceAsync(
            new Announcement(MessagePriority.ConnectionOrJob, "reserved connection")).AsTask();
        await scheduler.TaskQueued.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "critical warning")).AsTask();
        try
        {
            await scheduler.SecondTaskQueued.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            scheduler.ReleaseAll();
            backend.ReleaseFirstMessage();
        }

        await Task.WhenAll(automatic, connection, critical)
            .WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(
            [
                "speak:initial automatic",
                "cancel",
                "speak:critical warning",
                "speak:reserved connection",
            ],
            backend.Operations);
    }

    [Fact]
    public async Task Follower_rechecks_cancellation_after_a_reserved_cancel_fails()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false)
        {
            BlockFirstCancellation = true,
            CancelFailure = new Win32Exception(1722, "Transient NVDA failure."),
        };
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "initial automatic"));
        var firstConnection = queue.AnnounceAsync(
            new Announcement(MessagePriority.ConnectionOrJob, "failed connection")).AsTask();
        await backend.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var secondConnection = queue.AnnounceAsync(
            new Announcement(MessagePriority.ConnectionOrJob, "second connection")).AsTask();

        backend.ReleaseFirstCancellation();

        Assert.Equal(
            1,
            await backend.CancellationFailureObserved.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        await Assert.ThrowsAsync<Win32Exception>(async () => await firstConnection);
        await secondConnection.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, backend.CancelCount);
        Assert.Equal(
            ["initial automatic", "second connection"],
            backend.Messages);
    }

    [Fact]
    public async Task Stop_invalidates_a_scheduled_priority_cancel_before_new_output()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var scheduler = new GatedTaskScheduler();
        await using var queue = new AnnouncementQueue(
            backend,
            AllowOutput.Instance,
            scheduler);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "initial automatic"));
        var obsoleteManual = queue.AnnounceAsync(
            new Announcement(MessagePriority.Manual, "obsolete manual")).AsTask();
        await scheduler.TaskQueued.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await queue.StopAsync();
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "new automatic"));
        scheduler.ReleaseAll();

        await obsoleteManual.WaitAsync(TimeSpan.FromSeconds(5));
        await scheduler.AllReleased.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, backend.CancelCount);
        Assert.Equal(
            ["initial automatic", "new automatic"],
            backend.Messages);
    }

    [Fact]
    public async Task Disposing_cancels_a_blocked_backend_and_completes_promptly()
    {
        var backend = new ControlledSpeechBackend(
            blockFirstMessage: true,
            releaseFirstOnCancel: false);
        var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var active = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "blocked automatic")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await queue.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        await active.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Disposing_an_idle_queue_does_not_cancel_other_nvda_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var queue = new AnnouncementQueue(backend, AllowOutput.Instance);

        await queue.DisposeAsync();

        Assert.Equal(0, backend.CancelCount);
    }

    [Fact]
    public async Task Disposing_cancels_possibly_active_noncritical_haulcue_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: false);
        var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        await queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "possibly active automatic"));

        await queue.DisposeAsync();

        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Disposing_retries_a_secure_screen_cancellation_that_just_failed()
    {
        var backend = new ControlledSpeechBackend(
            blockFirstMessage: true,
            releaseFirstOnCancel: false)
        {
            CancelFailure = new Win32Exception(1722, "Transient NVDA failure."),
        };
        var guard = new MutableMonitoredOutputGuard();
        var queue = new AnnouncementQueue(backend, guard);
        var critical = queue.AnnounceAsync(
            new Announcement(MessagePriority.Critical, "private critical details")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        guard.IsOutputAllowed = false;
        await backend.CancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await queue.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        await critical.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(2, backend.CancelCount);
    }

    [Fact]
    public async Task Disposing_tolerates_nvda_disappearing_during_active_speech()
    {
        var backend = new ControlledSpeechBackend(
            blockFirstMessage: true,
            releaseFirstOnCancel: false)
        {
            CancelFailure = new Win32Exception(1722, "NVDA disappeared."),
        };
        var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var active = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "active automatic")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await queue.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        await active.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, backend.CancelCount);
    }

    [Fact]
    public async Task Cancelling_a_waiting_message_completes_its_caller_and_prevents_speech()
    {
        var backend = new ControlledSpeechBackend(blockFirstMessage: true);
        await using var queue = new AnnouncementQueue(backend, AllowOutput.Instance);
        var active = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "active automatic")).AsTask();
        await backend.FirstMessageStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var cancellation = new CancellationTokenSource();
        var waiting = queue.AnnounceAsync(
            new Announcement(MessagePriority.Automatic, "cancelled automatic"),
            cancellation.Token).AsTask();

        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await waiting.WaitAsync(TimeSpan.FromSeconds(5)));
        await queue.StopAsync();
        await active.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(["active automatic"], backend.Messages);
    }

    private sealed class ControlledSpeechBackend : ISpeechBackend
    {
        private readonly Lock gate = new();
        private readonly TaskCompletionSource releaseFirstMessage =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource releaseFirstCancellation =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<string> messages = [];
        private readonly List<string> operations = [];
        private int cancelCount;
        private int messageCount;

        public ControlledSpeechBackend(bool blockFirstMessage, bool releaseFirstOnCancel = true)
        {
            ReleaseFirstOnCancel = releaseFirstOnCancel;
            if (!blockFirstMessage)
            {
                releaseFirstMessage.TrySetResult();
            }
        }

        public TaskCompletionSource FirstMessageStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (gate)
                {
                    return [.. messages];
                }
            }
        }

        public IReadOnlyList<string> Operations
        {
            get
            {
                lock (gate)
                {
                    return [.. operations];
                }
            }
        }

        public int CancelCount
        {
            get
            {
                lock (gate)
                {
                    return cancelCount;
                }
            }
        }

        public TaskCompletionSource CancellationObserved { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource SecondCancellationObserved { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource<int> CancellationFailureObserved { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Exception? CancelFailure { get; set; }

        // Thrown once by the next speech call.
        public Exception? SpeakFailure { get; set; }

        public bool BlockFirstCancellation { get; init; }

        public bool ReleaseFirstOnCancel { get; }

        public void RecordExternalMessage(string text)
        {
            lock (gate)
            {
                messages.Add(text);
            }
        }

        public void EnsureAvailable()
        {
        }

        public void CancelSpeech()
        {
            int cancellationNumber;
            lock (gate)
            {
                cancelCount++;
                cancellationNumber = cancelCount;
                operations.Add("cancel");
            }

            CancellationObserved.TrySetResult();
            if (cancellationNumber >= 2)
            {
                SecondCancellationObserved.TrySetResult();
            }

            if (cancellationNumber == 1 && BlockFirstCancellation)
            {
                releaseFirstCancellation.Task.GetAwaiter().GetResult();
            }

            if (CancelFailure is { } failure)
            {
                CancelFailure = null;
                CancellationFailureObserved.TrySetResult(cancellationNumber);
                throw failure;
            }

            if (ReleaseFirstOnCancel)
            {
                releaseFirstMessage.TrySetResult();
            }
        }

        public ValueTask SpeakAsync(
            string text,
            MessagePriority priority,
            CancellationToken cancellationToken)
        {
            var isFirst = false;
            lock (gate)
            {
                messages.Add(text);
                operations.Add($"speak:{text}");
                isFirst = messageCount++ == 0;
            }

            if (SpeakFailure is { } failure)
            {
                SpeakFailure = null;
                return ValueTask.FromException(failure);
            }

            if (isFirst)
            {
                FirstMessageStarted.TrySetResult();
                return new ValueTask(releaseFirstMessage.Task.WaitAsync(cancellationToken));
            }

            return ValueTask.CompletedTask;
        }

        public void ReleaseFirstMessage()
        {
            releaseFirstMessage.TrySetResult();
        }

        public void ReleaseFirstCancellation()
        {
            releaseFirstCancellation.TrySetResult();
        }

    }

    private sealed class AllowOutput : IOutputGuard
    {
        public static AllowOutput Instance { get; } = new();

        public bool IsOutputAllowed => true;
    }

    private sealed class DenyOutput : IOutputGuard
    {
        public static DenyOutput Instance { get; } = new();

        public bool IsOutputAllowed => false;
    }

    private sealed class ScriptOutputGuard(params bool[] values) : IOutputGuard
    {
        private readonly Queue<bool> remaining = new(values);

        public bool IsOutputAllowed => remaining.Count > 0 && remaining.Dequeue();
    }

    private sealed class BlockingSecondCheckOutputGuard : IOutputGuard
    {
        private readonly ManualResetEventSlim releaseWorkerCheck = new(false);
        private int checkCount;

        public TaskCompletionSource WorkerCheckStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsOutputAllowed
        {
            get
            {
                if (Interlocked.Increment(ref checkCount) == 2)
                {
                    WorkerCheckStarted.TrySetResult();
                    releaseWorkerCheck.Wait(TimeSpan.FromSeconds(5));
                }

                return true;
            }
        }

        public void ReleaseWorkerCheck()
        {
            releaseWorkerCheck.Set();
        }
    }

    private sealed class MutableMonitoredOutputGuard : IContinuouslyMonitoredOutputGuard
    {
        private volatile bool isOutputAllowed = true;
        private long suppressionGeneration;
        public long SuppressionGeneration => Interlocked.Read(ref suppressionGeneration);

        public TaskCompletionSource DeniedObserved { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public bool IsOutputAllowed
        {
            get
            {
                var allowed = isOutputAllowed;
                if (!allowed)
                {
                    Interlocked.Increment(ref suppressionGeneration);
                    DeniedObserved.TrySetResult();
                }

                return allowed;
            }
            set => isOutputAllowed = value;
        }
    }

    private sealed class GatedTaskScheduler : TaskScheduler
    {
        private readonly Lock gate = new();
        private readonly List<Task> queued = [];

        public TaskCompletionSource TaskQueued { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource AllReleased { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource SecondTaskQueued { get; } =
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
            int queueCount;
            lock (gate)
            {
                queued.Add(task);
                queueCount = queued.Count;
            }

            TaskQueued.TrySetResult();
            if (queueCount >= 2)
            {
                SecondTaskQueued.TrySetResult();
            }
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

            _ = Task.Run(() =>
            {
                foreach (var task in tasks)
                {
                    TryExecuteTask(task);
                }

                AllReleased.TrySetResult();
            });
        }
    }
}
