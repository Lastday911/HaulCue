using HaulCue.Core;
using HaulCue.Telemetry;
using System.Runtime.CompilerServices;

namespace HaulCue.App.Tests;

public sealed class ApplicationLifecycleSmokeTests
{
    [Theory]
    [InlineData("de", "metric", "80 Kilometer pro Stunde. Gang 12. Tempomat aktiv, 90 Kilometer pro Stunde.",
        "Reststrecke 12,3 Kilometer. Restzeit 1 Stunde und 1 Minute. Tempolimit 80 Kilometer pro Stunde.")]
    [InlineData("en", "metric", "80 kilometers per hour. Gear 12. Cruise control active, 90 kilometers per hour.",
        "Remaining distance 12.3 kilometers. Remaining time 1 hour and 1 minute. Speed limit 80 kilometers per hour.")]
    [InlineData("de", "imperial", "50 Meilen pro Stunde. Gang 12. Tempomat aktiv, 56 Meilen pro Stunde.",
        "Reststrecke 7,6 Meilen. Restzeit 1 Stunde und 1 Minute. Tempolimit 50 Meilen pro Stunde.")]
    [InlineData("en", "imperial", "50 miles per hour. Gear 12. Cruise control active, 56 miles per hour.",
        "Remaining distance 7.6 miles. Remaining time 1 hour and 1 minute. Speed limit 50 miles per hour.")]
    public async Task Test_telemetry_reaches_test_speech_through_the_real_application_lifecycle(
        string language,
        string units,
        string expectedDriving,
        string expectedNavigation)
    {
        var configuration = ConfigurationParser.Parse(
            $$"""{"language":"{{language}}","units":"{{units}}"}""");
        var telemetry = new SyntheticTelemetryFeed(
            new TelemetrySnapshot(TelemetryStatus.Live, 1, 80d / 3.6d,
                Driving: new DrivingTelemetry(DisplayedGear: 12, CruiseSpeedMetresPerSecond: 25),
                Navigation: new NavigationTelemetry(12300, 3660, 80 / 3.6)));
        var speech = new RecordingSpeechBackend();
        await using var output = new AnnouncementQueue(speech, AllowOutput.Instance);
        var application = new ApplicationLifecycle(
            telemetry,
            output,
            configuration.Settings,
            AllowOutput.Instance);

        Assert.Empty(configuration.Errors);
        await application.ExecuteAsync(HotkeyCommand.Speed);
        await application.ExecuteAsync(HotkeyCommand.Navigation);

        Assert.Equal([expectedDriving, expectedNavigation], speech.Messages);
    }

    [Fact]
    public async Task Secure_screen_guard_suppresses_speech_before_the_backend_is_called()
    {
        var telemetry = new SyntheticTelemetryFeed(
            new TelemetrySnapshot(TelemetryStatus.Live, 1, 80d / 3.6d));
        var speech = new RecordingAnnouncementOutput();
        var application = new ApplicationLifecycle(
            telemetry,
            speech,
            new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            DenyOutput.Instance);

        await application.ExecuteAsync(HotkeyCommand.Speed);

        Assert.Empty(speech.Announcements);
    }

    [Fact]
    public async Task Asking_the_same_command_again_uses_current_telemetry_and_respects_staleness()
    {
        var telemetry = new SyntheticTelemetryFeed(new TelemetrySnapshot(TelemetryStatus.Live, 1, 80 / 3.6));
        var speech = new RecordingSpeechBackend();
        await using var output = new AnnouncementQueue(speech, AllowOutput.Instance);
        var application = new ApplicationLifecycle(telemetry, output,
            new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric), AllowOutput.Instance);

        await application.ExecuteAsync(HotkeyCommand.Speed);
        await telemetry.PublishAsync(new TelemetrySnapshot(TelemetryStatus.Live, 2, 60 / 3.6));
        await application.ExecuteAsync(HotkeyCommand.Speed);
        await application.ExecuteAsync(HotkeyCommand.Speed);
        await telemetry.PublishAsync(new TelemetrySnapshot(TelemetryStatus.Stale, 3, 60 / 3.6));
        await application.ExecuteAsync(HotkeyCommand.Speed);

        Assert.Equal(["80 Kilometer pro Stunde. Gang nicht verfügbar. Tempomat nicht verfügbar.",
            "60 Kilometer pro Stunde. Gang nicht verfügbar. Tempomat nicht verfügbar.",
            "60 Kilometer pro Stunde. Gang nicht verfügbar. Tempomat nicht verfügbar.",
            "Telemetrie nicht verfügbar."], speech.Messages);
    }

    [Fact]
    public async Task Stop_command_uses_the_central_announcement_control()
    {
        var telemetry = new SyntheticTelemetryFeed(
            new TelemetrySnapshot(TelemetryStatus.Disconnected, 0, null));
        var output = new RecordingAnnouncementOutput();
        var application = new ApplicationLifecycle(
            telemetry,
            output,
            new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            AllowOutput.Instance);

        await application.ExecuteAsync(HotkeyCommand.StopSpeech);

        Assert.Equal(1, output.StopCount);
        Assert.Empty(output.Announcements);
    }

    [Fact]
    public async Task Command_reader_processes_stop_while_an_announcement_is_still_running()
    {
        var telemetry = new SyntheticTelemetryFeed(
            new TelemetrySnapshot(TelemetryStatus.Live, 1, 80d / 3.6d));
        var output = new BlockingAnnouncementOutput();
        var application = new ApplicationLifecycle(
            telemetry,
            output,
            new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            AllowOutput.Instance);
        var run = application.RunAsync(
            Commands(HotkeyCommand.Speed, HotkeyCommand.StopSpeech)).AsTask();

        try
        {
            await output.AnnouncementStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await run.WaitAsync(TimeSpan.FromMilliseconds(500));
        }
        finally
        {
            output.ReleaseAnnouncement();
        }

        Assert.Equal(1, output.StopCount);
    }

    [Fact]
    public async Task Command_reader_submits_nonstop_commands_in_input_order()
    {
        var snapshot = new TelemetrySnapshot(TelemetryStatus.Live, 1, 80d / 3.6d);
        var telemetry = new SyntheticTelemetryFeed(snapshot);
        var output = new OrderedBlockingAnnouncementOutput(expectedCount: 2);
        var settings = new EffectiveSettings(
            ConfiguredLanguage.German,
            UnitSystem.Metric);
        var application = new ApplicationLifecycle(
            telemetry,
            output,
            settings,
            AllowOutput.Instance);
        var run = application.RunAsync(
            Commands(HotkeyCommand.Speed, HotkeyCommand.Navigation)).AsTask();

        try
        {
            await output.ExpectedOperationsStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(["announce", "announce"], output.Operations);
            Assert.Equal(["80 Kilometer pro Stunde. Gang nicht verfügbar. Tempomat nicht verfügbar.",
                "Reststrecke nicht verfügbar. Restzeit nicht verfügbar. Tempolimit nicht verfügbar."],
                output.Announcements.Select(announcement => announcement.Text));
        }
        finally
        {
            output.ReleaseAnnouncements();
        }

        await run.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Command_reader_propagates_output_failure_without_waiting_for_another_command()
    {
        var telemetry = new SyntheticTelemetryFeed(
            new TelemetrySnapshot(TelemetryStatus.Live, 1, 80d / 3.6d));
        var application = new ApplicationLifecycle(
            telemetry,
            new FailingAnnouncementOutput(),
            new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            AllowOutput.Instance);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await application.RunAsync(OneCommandThenWaitForever())
                .AsTask()
                .WaitAsync(TimeSpan.FromMilliseconds(500)));

        Assert.Equal("Synthetic output failure.", error.Message);
    }

    [Fact]
    public async Task Command_reader_observes_output_failure_while_commands_remain_synchronously_buffered()
    {
        var telemetry = new SyntheticTelemetryFeed(
            new TelemetrySnapshot(TelemetryStatus.Live, 1, 80d / 3.6d));
        var application = new ApplicationLifecycle(
            telemetry,
            new ImmediatelyFailingAnnouncementOutput(),
            new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            AllowOutput.Instance);
        var source = new BufferedCommandSource(10_000);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await application.RunAsync(source)
                .AsTask()
                .WaitAsync(TimeSpan.FromMilliseconds(500)));

        Assert.Equal("Immediate synthetic output failure.", error.Message);
        Assert.InRange(source.YieldCount, 1, 2);
    }

    [Fact]
    public async Task Buffered_stop_reaches_nvda_before_an_older_output_failure_is_propagated()
    {
        var telemetry = new SyntheticTelemetryFeed(
            new TelemetrySnapshot(TelemetryStatus.Live, 1, 80d / 3.6d));
        var output = new ImmediatelyFailingAnnouncementOutput();
        var application = new ApplicationLifecycle(
            telemetry,
            output,
            new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            AllowOutput.Instance);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await application.RunAsync(Commands(
                HotkeyCommand.Speed,
                HotkeyCommand.StopSpeech)));

        Assert.Equal("Immediate synthetic output failure.", error.Message);
        Assert.Equal(1, output.StopCount);
    }

    [Theory]
    [InlineData("Default", true)]
    [InlineData("default", true)]
    [InlineData("Winlogon", false)]
    [InlineData(null, false)]
    public void Only_the_normal_input_desktop_allows_output(string? desktopName, bool expected)
    {
        var guard = new WindowsInputDesktopGuard(() => desktopName);

        Assert.Equal(expected, guard.IsOutputAllowed);
    }

    private static async IAsyncEnumerable<HotkeyCommand> Commands(params HotkeyCommand[] commands)
    {
        foreach (var command in commands)
        {
            yield return command;
        }

        await Task.CompletedTask;
    }

    private static async IAsyncEnumerable<HotkeyCommand> OneCommandThenWaitForever(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        yield return HotkeyCommand.Speed;
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
    }

    private sealed class RecordingAnnouncementOutput : IAnnouncementOutput
    {
        public List<Announcement> Announcements { get; } = [];

        public int StopCount { get; private set; }

        public ValueTask AnnounceAsync(
            Announcement announcement,
            CancellationToken cancellationToken = default)
        {
            Announcements.Add(announcement);
            return ValueTask.CompletedTask;
        }

        public ValueTask StopAsync(CancellationToken cancellationToken = default)
        {
            StopCount++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RecordingSpeechBackend : ISpeechBackend
    {
        public List<string> Messages { get; } = [];

        public void EnsureAvailable()
        {
        }

        public void CancelSpeech()
        {
        }

        public ValueTask SpeakAsync(
            string text,
            MessagePriority priority,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Messages.Add(text);
            return ValueTask.CompletedTask;
        }
    }

    private sealed class BlockingAnnouncementOutput : IAnnouncementOutput
    {
        private readonly TaskCompletionSource releaseAnnouncement =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource AnnouncementStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int StopCount { get; private set; }

        public async ValueTask AnnounceAsync(
            Announcement announcement,
            CancellationToken cancellationToken = default)
        {
            AnnouncementStarted.TrySetResult();
            await releaseAnnouncement.Task.WaitAsync(cancellationToken);
        }

        public ValueTask StopAsync(CancellationToken cancellationToken = default)
        {
            StopCount++;
            releaseAnnouncement.TrySetResult();
            return ValueTask.CompletedTask;
        }

        public void ReleaseAnnouncement()
        {
            releaseAnnouncement.TrySetResult();
        }
    }

    private sealed class OrderedBlockingAnnouncementOutput(int expectedCount)
        : IAnnouncementOutput
    {
        private readonly Lock gate = new();
        private readonly TaskCompletionSource releaseAnnouncements =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public List<Announcement> Announcements { get; } = [];

        public List<string> Operations { get; } = [];

        public TaskCompletionSource ExpectedOperationsStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask AnnounceAsync(
            Announcement announcement,
            CancellationToken cancellationToken = default)
        {
            lock (gate)
            {
                Announcements.Add(announcement);
                RecordOperationUnderLock("announce");
            }

            await releaseAnnouncements.Task.WaitAsync(cancellationToken);
        }

        public ValueTask StopAsync(CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;

        public void ReleaseAnnouncements()
        {
            releaseAnnouncements.TrySetResult();
        }

        private void RecordOperationUnderLock(string operation)
        {
            Operations.Add(operation);
            if (Operations.Count == expectedCount)
            {
                ExpectedOperationsStarted.TrySetResult();
            }
        }
    }

    private sealed class FailingAnnouncementOutput : IAnnouncementOutput
    {
        public async ValueTask AnnounceAsync(
            Announcement announcement,
            CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            throw new InvalidOperationException("Synthetic output failure.");
        }

        public ValueTask StopAsync(CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }

    private sealed class ImmediatelyFailingAnnouncementOutput : IAnnouncementOutput
    {
        public int StopCount { get; private set; }

        public ValueTask AnnounceAsync(
            Announcement announcement,
            CancellationToken cancellationToken = default)
            => ValueTask.FromException(
                new InvalidOperationException("Immediate synthetic output failure."));

        public ValueTask StopAsync(CancellationToken cancellationToken = default)
        {
            StopCount++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class BufferedCommandSource(int count) : IAsyncEnumerable<HotkeyCommand>
    {
        public int YieldCount { get; private set; }

        public IAsyncEnumerator<HotkeyCommand> GetAsyncEnumerator(
            CancellationToken cancellationToken = default)
            => new Enumerator(this, count);

        private sealed class Enumerator(BufferedCommandSource owner, int count)
            : IAsyncEnumerator<HotkeyCommand>
        {
            public HotkeyCommand Current => HotkeyCommand.Speed;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;

            public ValueTask<bool> MoveNextAsync()
            {
                owner.YieldCount++;
                return ValueTask.FromResult(owner.YieldCount <= count);
            }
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
}
