using System.ComponentModel;
using HaulCue.Core;

namespace HaulCue.App.Tests;

public sealed class NvdaStartupCoordinatorTests
{
    [Fact]
    public void Portable_start_precedes_controller_check_and_clears_an_obsolete_failure()
    {
        var store = new RecordingFailureStore { Pending = new(ConfiguredLanguage.German, DateTimeOffset.UtcNow) };
        var backend = new StartupSpeechBackend();
        var interaction = new RecordingInteraction();
        var prepared = false;
        Assert.True(Coordinator(store, interaction).TryEnsureAvailable(backend, ConfiguredLanguage.German, () =>
        {
            Assert.Equal(0, backend.EnsureAvailableCount);
            prepared = true;
        }));
        Assert.True(prepared);
        Assert.Equal(0, backend.EnsureAvailableCount);
        Assert.Null(store.Pending);
        Assert.Empty(interaction.Errors);
    }

    [Theory]
    [InlineData(ConfiguredLanguage.German, "NVDA-Kopie")]
    [InlineData(ConfiguredLanguage.English, "NVDA copy")]
    public void Portable_failure_preserves_the_path_and_reason_for_safe_later_presentation(ConfiguredLanguage language, string expected)
    {
        var store = new RecordingFailureStore();
        var backend = new StartupSpeechBackend();
        var path = "C:/Portable NVDA/nvda.exe";
        var coordinator = Coordinator(store, new RecordingInteraction { IsEts2Foreground = true });
        Assert.False(coordinator.TryEnsureAvailable(backend, language, () =>
            throw new PortableNvdaStartupException(PortableNvdaFailure.MissingCopy, path)));
        Assert.Equal(0, backend.EnsureAvailableCount);
        Assert.Equal(path, store.Pending?.PortablePath);
        var interaction = new RecordingInteraction();
        Coordinator(store, interaction).PresentPending();
        var message = Assert.Single(interaction.Errors).Message;
        Assert.Contains(path, message);
        Assert.Contains(expected, message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Auto_language_uses_english_windows_for_current_and_deferred_errors(bool pending)
    {
        var previous = System.Globalization.CultureInfo.CurrentUICulture;
        try
        {
            System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            var interaction = new RecordingInteraction();
            var store = new RecordingFailureStore();
            var coordinator = Coordinator(store, interaction);
            if (pending)
            {
                store.Pending = new(ConfiguredLanguage.Auto, DateTimeOffset.UtcNow);
                coordinator.PresentPending();
            }
            else coordinator.HandleRuntimeFailure(ConfiguredLanguage.Auto);
            Assert.Equal("HaulCue cannot start", Assert.Single(interaction.Errors).Title);
        }
        finally { System.Globalization.CultureInfo.CurrentUICulture = previous; }
    }
    [Fact]
    public void File_store_round_trips_and_clears_a_deferred_error()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var store = new FileNvdaStartupFailureStore(directory);
            var expected = new NvdaStartupFailureRecord(
                ConfiguredLanguage.German,
                DateTimeOffset.Parse("2026-08-31T10:00:00+02:00"));

            store.Save(expected);

            Assert.Equal(expected, store.LoadPending());
            store.ClearPending();
            Assert.Null(store.LoadPending());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Portable_flag_places_the_deferred_error_beside_the_application()
    {
        var applicationDirectory = CreateTemporaryDirectory();
        try
        {
            File.WriteAllText(Path.Combine(applicationDirectory, "portable.flag"), string.Empty);
            var store = FileNvdaStartupFailureStore.CreateDefault(applicationDirectory);

            store.Save(new NvdaStartupFailureRecord(
                ConfiguredLanguage.English,
                DateTimeOffset.Parse("2026-08-31T10:00:00+02:00")));

            Assert.True(File.Exists(Path.Combine(
                applicationDirectory,
                "data",
                "pending-nvda-startup-failure.json")));
        }
        finally
        {
            Directory.Delete(applicationDirectory, recursive: true);
        }
    }

    [Fact]
    public void Available_nvda_allows_start_without_a_dialog()
    {
        var backend = new StartupSpeechBackend();
        var interaction = new RecordingInteraction();
        var coordinator = Coordinator(new RecordingFailureStore(), interaction);

        var canStart = coordinator.TryEnsureAvailable(
            backend,
            ConfiguredLanguage.German);

        Assert.True(canStart);
        Assert.Equal(1, backend.EnsureAvailableCount);
        Assert.Empty(interaction.Errors);
    }

    [Theory]
    [InlineData(
        ConfiguredLanguage.German,
        "HaulCue kann nicht gestartet werden",
        "NVDA ist nicht verfügbar. Starten Sie NVDA und anschließend HaulCue erneut.")]
    [InlineData(
        ConfiguredLanguage.English,
        "HaulCue cannot start",
        "NVDA is not available. Start NVDA, then start HaulCue again.")]
    public void Missing_nvda_shows_a_localized_accessible_error_when_focus_is_safe(
        ConfiguredLanguage language,
        string expectedTitle,
        string expectedMessage)
    {
        var interaction = new RecordingInteraction();
        var store = new RecordingFailureStore();
        var coordinator = Coordinator(store, interaction);

        var canStart = coordinator.TryEnsureAvailable(
            new StartupSpeechBackend(new Win32Exception(5, "NVDA is unavailable.")),
            language);

        Assert.False(canStart);
        var error = Assert.Single(interaction.Errors);
        Assert.Equal(expectedTitle, error.Title);
        Assert.Equal(expectedMessage, error.Message);
        Assert.Single(store.Saved);
        Assert.Null(store.Pending);
    }

    [Fact]
    public void Missing_nvda_never_opens_a_dialog_over_foreground_ets2()
    {
        var interaction = new RecordingInteraction { IsEts2Foreground = true };
        var store = new RecordingFailureStore();
        var coordinator = Coordinator(store, interaction);

        var canStart = coordinator.TryEnsureAvailable(
            new StartupSpeechBackend(new DllNotFoundException("nvdaControllerClient.dll")),
            ConfiguredLanguage.German);

        Assert.False(canStart);
        Assert.Empty(interaction.Errors);
        Assert.NotNull(store.Pending);
    }

    [Fact]
    public void Deferred_error_is_presented_and_cleared_on_the_next_safe_start()
    {
        var store = new RecordingFailureStore
        {
            Pending = new NvdaStartupFailureRecord(
                ConfiguredLanguage.English,
                DateTimeOffset.Parse("2026-08-31T10:00:00+02:00")),
        };
        var interaction = new RecordingInteraction();
        var coordinator = Coordinator(store, interaction);

        coordinator.PresentPending();

        var error = Assert.Single(interaction.Errors);
        Assert.Equal("HaulCue cannot start", error.Title);
        Assert.Null(store.Pending);
    }

    [Fact]
    public void Missing_nvda_is_deferred_while_the_output_guard_blocks_the_screen()
    {
        var interaction = new RecordingInteraction();
        var store = new RecordingFailureStore();
        var coordinator = Coordinator(store, interaction, DenyOutput.Instance);

        var canStart = coordinator.TryEnsureAvailable(
            new StartupSpeechBackend(new DllNotFoundException("nvdaControllerClient.dll")),
            ConfiguredLanguage.German);

        Assert.False(canStart);
        Assert.Empty(interaction.Errors);
        Assert.NotNull(store.Pending);
    }

    [Fact]
    public void Deferred_nvda_error_remains_pending_on_a_blocked_screen()
    {
        var store = new RecordingFailureStore
        {
            Pending = new NvdaStartupFailureRecord(
                ConfiguredLanguage.German,
                DateTimeOffset.Parse("2026-08-31T10:00:00+02:00")),
        };
        var interaction = new RecordingInteraction();
        var coordinator = Coordinator(store, interaction, DenyOutput.Instance);

        coordinator.PresentPending();

        Assert.Empty(interaction.Errors);
        Assert.NotNull(store.Pending);
    }

    [Fact]
    public void Runtime_output_failure_is_deferred_while_ets2_has_focus()
    {
        var interaction = new RecordingInteraction { IsEts2Foreground = true };
        var store = new RecordingFailureStore();
        var coordinator = Coordinator(store, interaction);

        coordinator.HandleRuntimeFailure(ConfiguredLanguage.German);

        Assert.Empty(interaction.Errors);
        Assert.NotNull(store.Pending);
    }

    [Fact]
    public void Runtime_output_failure_uses_the_accessible_error_path_when_focus_is_safe()
    {
        var interaction = new RecordingInteraction();
        var store = new RecordingFailureStore();
        var coordinator = Coordinator(store, interaction);

        coordinator.HandleRuntimeFailure(ConfiguredLanguage.English);

        Assert.Single(interaction.Errors);
        Assert.Null(store.Pending);
    }

    private static NvdaStartupCoordinator Coordinator(
        INvdaStartupFailureStore store,
        INvdaStartupInteraction interaction,
        IOutputGuard? outputGuard = null)
    {
        return new NvdaStartupCoordinator(
            store,
            interaction,
            outputGuard ?? AllowOutput.Instance,
            new FixedTimeProvider(DateTimeOffset.Parse("2026-08-31T10:00:00+02:00")));
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "HaulCue.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class StartupSpeechBackend(Exception? availabilityFailure = null) : ISpeechBackend
    {
        public int EnsureAvailableCount { get; private set; }

        public void EnsureAvailable()
        {
            EnsureAvailableCount++;
            if (availabilityFailure is not null)
            {
                throw availabilityFailure;
            }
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
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RecordingInteraction : INvdaStartupInteraction
    {
        public bool IsEts2Foreground { get; init; }

        public List<NvdaStartupErrorText> Errors { get; } = [];

        public void ShowNvdaUnavailable(NvdaStartupErrorText text)
        {
            Errors.Add(text);
        }
    }

    private sealed class RecordingFailureStore : INvdaStartupFailureStore
    {
        public NvdaStartupFailureRecord? Pending { get; set; }

        public List<NvdaStartupFailureRecord> Saved { get; } = [];

        public void Save(NvdaStartupFailureRecord failure)
        {
            Saved.Add(failure);
            Pending = failure;
        }

        public NvdaStartupFailureRecord? LoadPending() => Pending;

        public void ClearPending()
        {
            Pending = null;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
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
