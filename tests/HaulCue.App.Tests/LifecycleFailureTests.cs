using HaulCue.Core;
using System.Text.Json;

namespace HaulCue.App.Tests;

public sealed class LifecycleFailureTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "HaulCue-failure-" + Guid.NewGuid());

    [Theory]
    [InlineData(true, true, 0)]
    [InlineData(false, false, 0)]
    [InlineData(false, true, 1)]
    public void Fatal_errors_are_recorded_locally_and_shown_only_on_safe_non_game_desktop(bool foreground, bool allowed, int dialogs)
    {
        var interaction = new Interaction { IsEts2Foreground = foreground };
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(allowed), interaction);
        handler.Report(new InvalidOperationException("private cargo must not be recorded"), OutputLanguage.English);
        Assert.Equal(dialogs, interaction.Messages.Count);
        var report = File.ReadAllText(Path.Combine(directory, "crashes", "last-error.json"));
        Assert.Contains("InvalidOperationException", report);
        Assert.DoesNotContain("private cargo", report);
        interaction.IsEts2Foreground = false;
        var next = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        next.PresentPending(OutputLanguage.English);
        Assert.Single(interaction.Messages);
        next.PresentPending(OutputLanguage.English);
        Assert.Single(interaction.Messages);
    }

    [Fact]
    public void The_same_failure_rethrown_through_shutdown_is_presented_only_once()
    {
        var interaction = new Interaction();
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        var failure = new InvalidOperationException("speech failed");

        handler.Report(failure, OutputLanguage.English);
        handler.Report(failure, OutputLanguage.English);
        handler.Report(new InvalidOperationException("a different failure"), OutputLanguage.English);

        Assert.Equal(2, interaction.Messages.Count);
    }

    [Fact]
    public void A_wrapped_failure_and_its_cause_are_presented_only_once()
    {
        // The tray path reports the innermost cause, shutdown then rethrows the wrapper.
        var interaction = new Interaction();
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        var cause = new TimeoutException("native call timed out");
        var wrapper = new TimeoutException("NVDA did not accept the message", cause);

        handler.Report(cause, OutputLanguage.English);
        handler.Report(wrapper, OutputLanguage.English);
        handler.Report(new AggregateException(wrapper), OutputLanguage.English);

        Assert.Single(interaction.Messages);
    }

    [Fact]
    public void A_failure_first_recorded_without_dialog_is_still_presented_once_later()
    {
        var interaction = new Interaction();
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        var failure = new InvalidOperationException("background failure");

        handler.Report(failure, OutputLanguage.English, allowDialog: false);
        Assert.Empty(interaction.Messages);
        handler.Report(failure, OutputLanguage.English);
        handler.Report(failure, OutputLanguage.English);

        Assert.Single(interaction.Messages);
    }

    [Fact]
    public void Real_shutdown_scope_rethrowing_a_handled_tray_failure_shows_one_dialog()
    {
        // Mirrors Program: the timer reports the faulted tray task's base exception,
        // then disposing the task scope rethrows the task failure into Main's handler.
        var interaction = new Interaction();
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        var trayAction = Task.FromException(
            new TimeoutException("NVDA did not accept the message", new TimeoutException("native call timed out")));
        var inputStopped = 0;

        handler.Report(trayAction.Exception!.GetBaseException(), OutputLanguage.German);
        try
        {
            using var scope = new ApplicationTaskScope(() => trayAction, () => inputStopped++);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            handler.Report(error, OutputLanguage.German);
        }

        Assert.Equal(1, inputStopped);
        Assert.Single(interaction.Messages);
    }

    private sealed record Guard(bool IsOutputAllowed) : IOutputGuard;

    [Fact]
    public void Crash_report_identifies_own_call_sites_without_recording_private_exception_content()
    {
        var native = new ThrowingNativeController();
        var client = new NvdaControllerClient(native);
        var error = Assert.Throws<InvalidOperationException>(client.EnsureAvailable);
        error.Data["private-key"] = "private-data";
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(false), new Interaction());

        handler.Report(error, OutputLanguage.English);

        var report = File.ReadAllText(Path.Combine(directory, "crashes", "last-error.json"));
        using var json = JsonDocument.Parse(report);
        var callSites = json.RootElement.GetProperty("CallSites").EnumerateArray().ToArray();
        Assert.NotEmpty(callSites);
        Assert.All(callSites, site =>
        {
            Assert.Equal("App", site.GetProperty("Module").GetString());
            Assert.True(site.GetProperty("MethodToken").GetInt32() > 0);
            Assert.True(site.GetProperty("IlOffset").GetInt32() >= -1);
            Assert.Equal(3, site.EnumerateObject().Count());
        });
        Assert.DoesNotContain("private", report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Tests", report, StringComparison.Ordinal);
        Assert.DoesNotContain("C:", report, StringComparison.Ordinal);
        Assert.Equal(report, File.ReadAllText(Path.Combine(directory, "pending-lifecycle-error.json")));
    }

    [Theory]
    [InlineData(1722)]
    [InlineData(5)]
    public void A_windows_error_report_keeps_the_numeric_code_that_tells_such_errors_apart(int nativeErrorCode)
    {
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(false), new Interaction());

        handler.Report(new System.ComponentModel.Win32Exception(nativeErrorCode, "private detail"), OutputLanguage.English);

        var report = File.ReadAllText(Path.Combine(directory, "crashes", "last-error.json"));
        using var json = JsonDocument.Parse(report);
        Assert.Equal(nativeErrorCode, json.RootElement.GetProperty("NativeErrorCode").GetInt32());
        Assert.Equal(unchecked((int)0x80004005), json.RootElement.GetProperty("HResult").GetInt32());
        Assert.DoesNotContain("private", report, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Other_error_reports_carry_no_native_code()
    {
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(false), new Interaction());

        handler.Report(new IOException("disk"), OutputLanguage.English);

        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "crashes", "last-error.json")));
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("NativeErrorCode").ValueKind);
    }

    [Fact]
    public void Crash_call_sites_are_bounded_even_for_a_deep_failure()
    {
        var native = new ThrowingNativeController { RemainingCalls = 40 };
        var client = new NvdaControllerClient(native);
        native.Reenter = client.EnsureAvailable;
        var error = Assert.Throws<InvalidOperationException>(client.EnsureAvailable);
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(false), new Interaction());

        handler.Report(error, OutputLanguage.German);

        using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory, "crashes", "last-error.json")));
        Assert.Equal(16, json.RootElement.GetProperty("CallSites").GetArrayLength());
    }

    [Fact]
    public async Task Asynchronous_speech_failure_retains_call_sites_through_the_real_queue()
    {
        var client = new NvdaControllerClient(new ThrowingNativeController { FailSpeech = true });
        await using var queue = new AnnouncementQueue(client, new Guard(true));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await queue.AnnounceAsync(new Announcement(MessagePriority.Automatic, "private speech"))
                .AsTask().WaitAsync(TimeSpan.FromSeconds(5)));
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(false), new Interaction());

        handler.Report(error, OutputLanguage.English);

        var report = File.ReadAllText(Path.Combine(directory, "crashes", "last-error.json"));
        using var json = JsonDocument.Parse(report);
        Assert.NotEmpty(json.RootElement.GetProperty("CallSites").EnumerateArray());
        Assert.DoesNotContain("private", report, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public void Missing_storage_still_uses_safe_error_presentation_without_choosing_another_directory(bool foreground, int dialogs)
    {
        var interaction = new Interaction { IsEts2Foreground = foreground };
        var handler = new LifecycleFailureHandler(null, new Guard(true), interaction);
        handler.Report(new IOException("No Windows local directory"), OutputLanguage.English);
        Assert.Equal(dialogs, interaction.Messages.Count);
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public void Failed_error_dialog_does_not_crash_the_error_path_and_keeps_pending_report()
    {
        var interaction = new Interaction { Fail = true };
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        handler.Report(new IOException("test"), OutputLanguage.German);
        interaction.Fail = false;
        handler.PresentPending(OutputLanguage.German);
        Assert.Single(interaction.Messages);
    }

    [Fact]
    public void A_failure_whose_dialog_could_not_be_shown_is_offered_again_but_never_twice()
    {
        var interaction = new Interaction { Fail = true };
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        var failure = new InvalidOperationException("speech failed");

        handler.Report(failure, OutputLanguage.English);
        Assert.Empty(interaction.Messages);
        interaction.Fail = false;
        handler.Report(failure, OutputLanguage.English);
        handler.Report(failure, OutputLanguage.English);

        Assert.Single(interaction.Messages);
    }

    [Fact]
    public void A_failure_hidden_while_the_game_had_focus_is_shown_once_focus_allows_it()
    {
        var interaction = new Interaction { IsEts2Foreground = true };
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        var failure = new InvalidOperationException("speech failed");

        handler.Report(failure, OutputLanguage.English);
        Assert.Empty(interaction.Messages);
        interaction.IsEts2Foreground = false;
        handler.Report(failure, OutputLanguage.English);
        handler.Report(failure, OutputLanguage.English);

        Assert.Single(interaction.Messages);
    }

    [Fact]
    public void A_report_interrupted_before_completion_is_not_treated_as_done()
    {
        var interaction = new Interaction { ThrowOnForegroundQuery = true };
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        var failure = new InvalidOperationException("speech failed");

        Assert.Throws<NotSupportedException>(() => handler.Report(failure, OutputLanguage.English));
        interaction.ThrowOnForegroundQuery = false;
        handler.Report(failure, OutputLanguage.English);

        Assert.Single(interaction.Messages);
    }

    [Fact]
    public void A_repeated_report_arriving_while_the_dialog_is_open_does_not_stack_a_second_dialog()
    {
        // The real dialog pumps window messages, so a timer can report again from inside it.
        var interaction = new Interaction();
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        var failure = new InvalidOperationException("speech failed");
        var reentered = 0;
        interaction.WhileShowing = () =>
        {
            if (reentered++ < 5) handler.Report(failure, OutputLanguage.English);
        };

        handler.Report(failure, OutputLanguage.English);

        Assert.Equal(1, reentered);
        Assert.Single(interaction.Messages);
    }

    [Fact]
    public void A_running_timer_reporting_through_a_real_message_pump_shows_exactly_one_dialog()
    {
        // Simulates Program: a 50 ms WinForms timer sees the faulted task on every
        // tick while the no-activate error dialog pumps window messages.
        var interaction = new Interaction();
        var handler = new LifecycleFailureHandler(new ApplicationStorage(directory), new Guard(true), interaction);
        var failure = new InvalidOperationException("speech failed");
        var ticksWhileShowing = 0;
        var showing = false;
        using var timer = new System.Windows.Forms.Timer { Interval = 10 };
        timer.Tick += (_, _) =>
        {
            if (showing) ticksWhileShowing++;
            handler.Report(failure, OutputLanguage.German);
        };
        interaction.WhileShowing = () =>
        {
            showing = true;
            var pumped = System.Diagnostics.Stopwatch.StartNew();
            while (pumped.ElapsedMilliseconds < 5_000 && ticksWhileShowing < 5)
                System.Windows.Forms.Application.DoEvents();
            showing = false;
        };

        timer.Start();
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (waited.ElapsedMilliseconds < 5_000 && interaction.Messages.Count == 0)
            System.Windows.Forms.Application.DoEvents();
        timer.Stop();

        Assert.True(ticksWhileShowing >= 5, "The timer must have re-entered while the dialog was pumping.");
        Assert.Single(interaction.Messages);
    }

    private sealed class Interaction : ILifecycleFailureInteraction
    {
        private bool ets2Foreground;
        public bool IsEts2Foreground
        {
            get => ThrowOnForegroundQuery ? throw new NotSupportedException("foreground query failed") : ets2Foreground;
            set => ets2Foreground = value;
        }
        public bool ThrowOnForegroundQuery { get; set; }
        public bool Fail { get; set; }
        public Action? WhileShowing { get; set; }
        public List<string> Messages { get; } = [];
        public void ShowLifecycleError(string message, OutputLanguage language)
        {
            if (Fail) throw new InvalidOperationException("UI failure");
            Messages.Add(message);
            WhileShowing?.Invoke();
        }
    }

    private sealed class ThrowingNativeController : INvdaControllerClientNative
    {
        public int RemainingCalls { get; set; }
        public Action? Reenter { get; set; }
        public bool FailSpeech { get; init; }
        public int TestIfRunning()
        {
            if (RemainingCalls-- > 0) Reenter!();
            throw new InvalidOperationException("private message C:\\private\\file.json");
        }
        public int CancelSpeech() => 0;
        public int SpeakText(string text) => FailSpeech ? throw new InvalidOperationException(text) : 0;
        public int SpeakSsml(string ssml, int symbolLevel, int priority, byte asynchronous) => 0;
    }
    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
