using HaulCue.Core;
using HaulCue.Telemetry;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace HaulCue.App.Tests;

[Collection(DesktopFocusCollection.Name)]
public sealed class PluginFailureCoordinatorTests
{
    [Theory]
    [InlineData("0.1.0-alpha.2+previous", "0.1.0-alpha.2+previous")]
    [InlineData(null, "unknown")]
    public async Task Pending_backend_failure_keeps_its_origin_build_or_explicitly_says_unknown(string? build, string expected)
    {
        var store = new RecordingFailureStore
        {
            Pending = new(TelemetryConnectionFailure.Backend(errorCode: 5), ConfiguredLanguage.English, DateTimeOffset.UtcNow)
            { Build = build },
        };
        var speech = new RecordingSpeechOutput();
        var interaction = new RecordingInteraction();
        await Coordinator(store, speech, AllowOutput.Instance, interaction).PresentPendingAsync();
        Assert.Contains(expected, Assert.Single(speech.Messages));
        Assert.Contains(expected, Assert.Single(interaction.Confirmations).Message);
    }

    [Theory]
    [InlineData(ConfiguredLanguage.German, "Zugriff", "Backend")]
    [InlineData(ConfiguredLanguage.English, "access", "backend")]
    public void Backend_failure_names_the_stage_and_code_instead_of_claiming_a_missing_plugin(
        ConfiguredLanguage language, string expectedCause, string expectedTitle)
    {
        var text = PluginFailureTextFormatter.Format(TelemetryConnectionFailure.Backend(
            errorCode: unchecked((int)0x80070005)), language);
        Assert.Contains(expectedCause, text.Message);
        Assert.Contains("80070005", text.Message);
        Assert.Contains(expectedTitle, text.Title);
        Assert.DoesNotContain("Install", text.Message);
    }

    [Fact]
    public async Task Deferred_auto_plugin_error_uses_the_same_language_as_current_output()
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            var store = new RecordingFailureStore { Pending = new(IncompatibleFailure(), ConfiguredLanguage.Auto, DateTimeOffset.UtcNow) };
            var speech = new RecordingSpeechOutput();
            var interaction = new RecordingInteraction { ShouldOpenGuide = true };
            await Coordinator(store, speech, AllowOutput.Instance, interaction).PresentPendingAsync();
            Assert.Contains("HaulCue requires", Assert.Single(speech.Messages));
            Assert.Equal("HaulCue: Telemetry plugin error", Assert.Single(interaction.Confirmations).Title);
            Assert.Equal("installation.en.md", PluginFailureTextFormatter.GuideFileName(Assert.Single(interaction.OpenedLanguages)));
        }
        finally { System.Globalization.CultureInfo.CurrentUICulture = previous; }
    }
    [Fact]
    public void Auto_language_localizes_plugin_errors_and_guide_selection_on_english_windows()
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("HaulCue: Telemetry plugin error", PluginFailureTextFormatter.Format(
                new(TelemetryConnectionFailureKind.MissingPlugin, new(1, 0), null), ConfiguredLanguage.Auto).Title);
            Assert.Equal("installation.en.md", PluginFailureTextFormatter.GuideFileName(ConfiguredLanguage.Auto));
        }
        finally { System.Globalization.CultureInfo.CurrentUICulture = previous; }
    }
    [Theory]
    [InlineData(
        ConfiguredLanguage.German,
        TelemetryConnectionFailureKind.MissingPlugin,
        null,
        "HaulCue: Telemetrie-Pluginfehler",
        "HaulCue benötigt das Telemetrieprotokoll 1.0. Gefunden: kein kompatibles Plugin. Installieren Sie das passende HaulCue-Telemetrie-Plugin.")]
    [InlineData(
        ConfiguredLanguage.English,
        TelemetryConnectionFailureKind.IncompatibleProtocol,
        "2.0",
        "HaulCue: Telemetry plugin error",
        "HaulCue requires telemetry protocol 1.0. Found: 2.0. Install the matching HaulCue telemetry plugin.")]
    [InlineData(
        ConfiguredLanguage.German,
        TelemetryConnectionFailureKind.UnsupportedEnvironment,
        "1.0",
        "HaulCue: Telemetrie-Pluginfehler",
        "HaulCue benötigt das Telemetrieprotokoll 1.0. Gefunden: 1.0. Das Plugin meldet eine nicht unterstützte ETS2- oder Telemetrie-SDK-Version.")]
    public void Failure_text_names_expected_and_found_protocol_versions(
        ConfiguredLanguage language,
        TelemetryConnectionFailureKind kind,
        string? foundVersion,
        string expectedTitle,
        string expectedMessage)
    {
        var versionParts = foundVersion?.Split('.');
        TelemetryProtocolVersion? found = versionParts is null
            ? null
            : new TelemetryProtocolVersion(
                ushort.Parse(versionParts[0], System.Globalization.CultureInfo.InvariantCulture),
                ushort.Parse(versionParts[1], System.Globalization.CultureInfo.InvariantCulture));
        var failure = new TelemetryConnectionFailure(
            kind,
            TelemetryProtocolVersion.Supported,
            found);

        var text = PluginFailureTextFormatter.Format(failure, language);

        Assert.Equal(expectedTitle, text.Title);
        Assert.Equal(expectedMessage, text.Message);
    }

    [Fact]
    public async Task Foreground_ETS2_gets_speech_and_a_retained_error_without_a_dialog()
    {
        var store = new RecordingFailureStore();
        var speech = new RecordingSpeechOutput();
        var interaction = new RecordingInteraction { IsEts2Foreground = true };
        var coordinator = Coordinator(store, speech, AllowOutput.Instance, interaction);

        await coordinator.HandleAsync(IncompatibleFailure(), ConfiguredLanguage.German);

        Assert.NotNull(store.Pending);
        Assert.Equal(BuildIdentity.Version, store.Pending.Build);
        Assert.Single(store.Saved);
        Assert.Single(speech.Messages);
        Assert.Empty(interaction.Confirmations);
        Assert.Empty(interaction.OpenedLanguages);
    }

    [Fact]
    public async Task Secure_screen_retains_and_logs_the_error_without_any_output()
    {
        var store = new RecordingFailureStore();
        var speech = new RecordingSpeechOutput();
        var interaction = new RecordingInteraction();
        var coordinator = Coordinator(store, speech, DenyOutput.Instance, interaction);

        await coordinator.HandleAsync(IncompatibleFailure(), ConfiguredLanguage.German);

        Assert.NotNull(store.Pending);
        Assert.Single(store.Saved);
        Assert.Empty(speech.Messages);
        Assert.Empty(interaction.Confirmations);
        Assert.Empty(interaction.OpenedLanguages);
    }

    [Fact]
    public async Task Secure_screen_is_checked_again_after_speech_before_showing_a_prompt()
    {
        var store = new RecordingFailureStore();
        var speech = new RecordingSpeechOutput();
        var interaction = new RecordingInteraction();
        var guard = new ScriptOutputGuard(true, false);
        var coordinator = Coordinator(store, speech, guard, interaction);

        await coordinator.HandleAsync(IncompatibleFailure(), ConfiguredLanguage.German);

        Assert.NotNull(store.Pending);
        Assert.Single(speech.Messages);
        Assert.Empty(interaction.Confirmations);
    }

    [Fact]
    public async Task Persistence_failure_does_not_suppress_the_accessible_error_path()
    {
        var store = new ThrowingSaveFailureStore();
        var speech = new RecordingSpeechOutput();
        var interaction = new RecordingInteraction();
        var coordinator = Coordinator(store, speech, AllowOutput.Instance, interaction);

        await coordinator.HandleAsync(IncompatibleFailure(), ConfiguredLanguage.German);

        Assert.Single(speech.Messages);
        Assert.Single(interaction.Confirmations);
    }

    [Fact]
    public async Task Cancellation_never_continues_into_speech_or_a_visual_prompt()
    {
        var store = new RecordingFailureStore();
        var speech = new RecordingSpeechOutput();
        var interaction = new RecordingInteraction();
        var coordinator = Coordinator(store, speech, AllowOutput.Instance, interaction);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => coordinator.HandleAsync(
                IncompatibleFailure(),
                ConfiguredLanguage.German,
                cancellation.Token).AsTask());

        Assert.Empty(store.Saved);
        Assert.Empty(speech.Messages);
        Assert.Empty(interaction.Confirmations);
    }

    [Fact]
    public async Task Safe_user_confirmation_is_the_only_path_that_opens_the_guide()
    {
        var store = new RecordingFailureStore();
        var speech = new RecordingSpeechOutput();
        var interaction = new RecordingInteraction { ShouldOpenGuide = true };
        var coordinator = Coordinator(store, speech, AllowOutput.Instance, interaction);

        await coordinator.HandleAsync(IncompatibleFailure(), ConfiguredLanguage.English);

        Assert.Null(store.Pending);
        Assert.Single(speech.Messages);
        Assert.Single(interaction.Confirmations);
        Assert.Equal([ConfiguredLanguage.English], interaction.OpenedLanguages);
    }

    [Fact]
    public async Task Retained_error_is_presented_and_cleared_on_the_next_safe_start()
    {
        var store = new RecordingFailureStore
        {
            Pending = new PluginFailureRecord(
                IncompatibleFailure(),
                ConfiguredLanguage.German,
                DateTimeOffset.Parse("2026-08-31T10:00:00+02:00")),
        };
        var speech = new RecordingSpeechOutput();
        var interaction = new RecordingInteraction();
        var coordinator = Coordinator(store, speech, AllowOutput.Instance, interaction);

        await coordinator.PresentPendingAsync();

        Assert.Null(store.Pending);
        Assert.Single(speech.Messages);
        Assert.Single(interaction.Confirmations);
        Assert.Empty(interaction.OpenedLanguages);
    }

    [Fact]
    public async Task Retained_error_waits_silently_while_ETS2_is_the_foreground_window()
    {
        var store = new RecordingFailureStore
        {
            Pending = new PluginFailureRecord(
                IncompatibleFailure(),
                ConfiguredLanguage.German,
                DateTimeOffset.Parse("2026-08-31T10:00:00+02:00")),
        };
        var speech = new RecordingSpeechOutput();
        var interaction = new RecordingInteraction { IsEts2Foreground = true };
        var coordinator = Coordinator(store, speech, AllowOutput.Instance, interaction);

        await coordinator.PresentPendingAsync();

        Assert.NotNull(store.Pending);
        Assert.Empty(speech.Messages);
        Assert.Empty(interaction.Confirmations);
    }

    [Fact]
    public async Task File_store_writes_a_local_log_and_round_trips_the_pending_failure()
    {
        var directory = Path.Combine(Path.GetTempPath(), "haulcue-hc033-" + Guid.NewGuid());
        try
        {
            var store = new FilePluginFailureStore(directory);
            var expected = new PluginFailureRecord(
                IncompatibleFailure(),
                ConfiguredLanguage.English,
                DateTimeOffset.Parse("2026-08-31T10:00:00+02:00"));

            await store.SaveAsync(expected);
            var actual = await store.LoadPendingAsync();

            Assert.Equal(expected, actual);
            Assert.Single(Directory.GetFiles(directory, "*.jsonl"));

            await store.ClearPendingAsync();
            Assert.Null(await store.LoadPendingAsync());
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task File_store_keeps_at_most_the_configured_number_of_bounded_logs()
    {
        var directory = Path.Combine(Path.GetTempPath(), "haulcue-hc033-" + Guid.NewGuid());
        try
        {
            const int maximumLogBytes = 700;
            const int maximumLogFiles = 3;
            var store = new FilePluginFailureStore(
                directory,
                maximumLogBytes,
                maximumLogFiles);
            var record = new PluginFailureRecord(
                IncompatibleFailure(),
                ConfiguredLanguage.English,
                DateTimeOffset.Parse("2026-08-31T10:00:00+02:00"));

            for (var index = 0; index < 20; index++)
            {
                await store.SaveAsync(record);
            }

            var logs = Directory.GetFiles(directory, "plugin-failures*.jsonl");
            Assert.InRange(logs.Length, 2, maximumLogFiles);
            Assert.All(logs, path => Assert.InRange(new FileInfo(path).Length, 1, maximumLogBytes));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Portable_flag_places_pending_failure_and_logs_beside_the_application()
    {
        var applicationDirectory = Path.Combine(
            Path.GetTempPath(),
            "haulcue-hc033-" + Guid.NewGuid());
        try
        {
            Directory.CreateDirectory(applicationDirectory);
            await File.WriteAllTextAsync(
                Path.Combine(applicationDirectory, "portable.flag"),
                string.Empty);
            var store = FilePluginFailureStore.CreateDefault(applicationDirectory);
            var record = new PluginFailureRecord(
                IncompatibleFailure(),
                ConfiguredLanguage.German,
                DateTimeOffset.Parse("2026-08-31T10:00:00+02:00"));

            await store.SaveAsync(record);

            var dataDirectory = Path.Combine(applicationDirectory, "data");
            Assert.True(File.Exists(Path.Combine(dataDirectory, "pending-plugin-failure.json")));
            Assert.Single(Directory.GetFiles(dataDirectory, "plugin-failures*.jsonl"));
        }
        finally
        {
            if (Directory.Exists(applicationDirectory))
            {
                Directory.Delete(applicationDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public void Production_plugin_prompt_does_not_become_the_active_window_when_shown()
    {
        using var sentinel = ShowActiveSentinel();
        using var prompt = new NoActivatePluginFailureDialog(
            PluginFailureTextFormatter.Format(
                IncompatibleFailure(),
                ConfiguredLanguage.German));

        prompt.Show();
        Application.DoEvents();

        Assert.Equal(sentinel.Handle, NativeMethods.GetActiveWindow());
        prompt.Close();
    }

    [Fact]
    public void Nvda_startup_prompt_does_not_become_the_active_window_when_shown()
    {
        using var sentinel = ShowActiveSentinel();
        using var prompt = new NoActivateNvdaStartupDialog(
            new NvdaStartupErrorText("NVDA unavailable", "Start NVDA first."));

        prompt.Show();
        Application.DoEvents();

        Assert.Equal(sentinel.Handle, NativeMethods.GetActiveWindow());
        prompt.Close();
    }

    private static Form ShowActiveSentinel()
    {
        var sentinel = new Form { ShowInTaskbar = false };
        sentinel.Show();
        NativeMethods.SetActiveWindow(sentinel.Handle);
        Application.DoEvents();
        Assert.Equal(sentinel.Handle, NativeMethods.GetActiveWindow());
        return sentinel;
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        internal static extern nint GetActiveWindow();

        [DllImport("user32.dll")]
        internal static extern nint SetActiveWindow(nint window);
    }

    private static PluginFailureCoordinator Coordinator(
        IPluginFailureStore store,
        IAnnouncementOutput speech,
        IOutputGuard guard,
        RecordingInteraction interaction)
    {
        return new PluginFailureCoordinator(
            store,
            speech,
            guard,
            interaction,
            new FixedTimeProvider(DateTimeOffset.Parse("2026-08-31T10:00:00+02:00")));
    }

    private sealed class ThrowingSaveFailureStore : IPluginFailureStore
    {
        public ValueTask SaveAsync(
            PluginFailureRecord failure,
            CancellationToken cancellationToken = default)
            => ValueTask.FromException(new IOException("The log directory is unavailable."));

        public ValueTask<PluginFailureRecord?> LoadPendingAsync(
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult<PluginFailureRecord?>(null);

        public ValueTask ClearPendingAsync(CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }

    private static TelemetryConnectionFailure IncompatibleFailure()
    {
        return new TelemetryConnectionFailure(
            TelemetryConnectionFailureKind.IncompatibleProtocol,
            TelemetryProtocolVersion.Supported,
            new TelemetryProtocolVersion(2, 0));
    }

    private sealed class RecordingFailureStore : IPluginFailureStore
    {
        public PluginFailureRecord? Pending { get; set; }

        public List<PluginFailureRecord> Saved { get; } = [];

        public ValueTask SaveAsync(
            PluginFailureRecord failure,
            CancellationToken cancellationToken = default)
        {
            Saved.Add(failure);
            Pending = failure;
            return ValueTask.CompletedTask;
        }

        public ValueTask<PluginFailureRecord?> LoadPendingAsync(
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(Pending);

        public ValueTask ClearPendingAsync(CancellationToken cancellationToken = default)
        {
            Pending = null;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RecordingSpeechOutput : IAnnouncementOutput
    {
        public List<string> Messages { get; } = [];

        public ValueTask AnnounceAsync(
            Announcement announcement,
            CancellationToken cancellationToken = default)
        {
            Messages.Add(announcement.Text);
            return ValueTask.CompletedTask;
        }

        public ValueTask StopAsync(CancellationToken cancellationToken = default)
            => ValueTask.CompletedTask;
    }

    private sealed class RecordingInteraction : IPluginFailureInteraction
    {
        public bool IsEts2Foreground { get; init; }

        public bool ShouldOpenGuide { get; init; }

        public List<PluginFailureText> Confirmations { get; } = [];

        public List<ConfiguredLanguage> OpenedLanguages { get; } = [];

        public bool ConfirmOpenInstallationGuide(PluginFailureText text)
        {
            Confirmations.Add(text);
            return ShouldOpenGuide;
        }

        public void OpenInstallationGuide(ConfiguredLanguage language)
        {
            OpenedLanguages.Add(language);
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

    private sealed class ScriptOutputGuard(params bool[] states) : IOutputGuard
    {
        private readonly Queue<bool> states = new(states);

        public bool IsOutputAllowed => states.Count > 0 && states.Dequeue();
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
