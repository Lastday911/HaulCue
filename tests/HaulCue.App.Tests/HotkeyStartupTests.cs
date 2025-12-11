using HaulCue.Core;

namespace HaulCue.App.Tests;

public sealed class HotkeyStartupTests
{
    [Theory]
    [InlineData(false, true, 1, 1)]
    [InlineData(true, true, 1, 0)]
    [InlineData(false, false, 0, 0)]
    public void Invalid_hotkey_aborts_start_and_reports_without_stealing_game_focus(
        bool gameForeground, bool allowed, int spoken, int dialogs)
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-hotkeys-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "config.json"), """{"hotkeys":{"speed":"G"}}""");
            var output = new Output();
            var interaction = new Interaction { IsEts2Foreground = gameForeground };
            var startup = new HotkeyStartup(directory, output, new Guard(allowed), interaction, OutputLanguage.German);
            var registered = false;

            Assert.False(startup.TryStart(_ => registered = true));
            Assert.False(registered);
            Assert.Equal(spoken, output.Messages.Count);
            Assert.Equal(dialogs, interaction.Messages.Count);
            Assert.Equal(dialogs == 0, File.Exists(Path.Combine(directory, "pending-hotkey-error.txt")));
            if (spoken > 0)
            {
                Assert.Contains("Fahrt: G", output.Messages[0]);
                Assert.Contains(Path.Combine(directory, "config.json"), output.Messages[0]);
                Assert.Contains("$.hotkeys.speed", output.Messages[0]);
                Assert.Contains("Zeile 1", output.Messages[0]);
            }
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void File_is_loaded_only_at_start_and_absence_uses_defaults()
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-hotkeys-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var startup = new HotkeyStartup(directory, new Output(), new Guard(true), new Interaction(), OutputLanguage.English);
            IReadOnlyList<HotkeyBinding>? bindings = null;
            Assert.True(startup.TryStart(value => bindings = value));
            Assert.Equal(HotkeyConfiguration.Defaults, bindings);
            File.WriteAllText(Path.Combine(directory, "config.json"), """{"hotkeys":{"speed":"Alt+F8"}}""");
            Assert.Equal(new HotkeyChord(14, 'G'), bindings![2].Chord);
            Assert.True(startup.TryStart(value => bindings = value));
            Assert.Equal(new HotkeyChord(1, 0x77), bindings![2].Chord);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void Registration_conflict_is_retained_until_a_safe_start()
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-hotkeys-" + Guid.NewGuid());
        try
        {
            var interaction = new Interaction { IsEts2Foreground = true };
            var output = new Output();
            var startup = new HotkeyStartup(directory, output, new Guard(true), interaction, OutputLanguage.English);
            Assert.False(startup.TryStart(_ => throw new HotkeyConfigurationException(
                HotkeyFailureKind.RegistrationFailed, "fuel", "Ctrl+Shift+Windows+F", nativeError: 1409)));
            Assert.Empty(interaction.Messages);
            interaction.IsEts2Foreground = false;
            startup.PresentPending();
            Assert.Contains("Fuel: Ctrl+Shift+Windows+F", Assert.Single(interaction.Messages));
            startup.PresentPending();
            Assert.Single(interaction.Messages);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    private sealed record Guard(bool IsOutputAllowed) : IOutputGuard;

    [Fact]
    public async Task Foreground_startup_failure_finishes_speaking_before_the_queue_is_disposed()
    {
        var directory = Path.Combine(Path.GetTempPath(), "HaulCue-hotkeys-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "config.json"), ConfigurationParser.DefaultJson);
        var backend = new CompletionBackend();
        var guard = new Guard(true);
        var interaction = new Interaction { IsEts2Foreground = true };
        using var queue = new AnnouncementQueue(backend, guard);
        var startup = new HotkeyStartup(directory, queue, guard, interaction, OutputLanguage.English);
        var starting = Task.Run(() => startup.TryStart(_ => throw new HotkeyConfigurationException(
            HotkeyFailureKind.RegistrationFailed, "fuel", "Ctrl+Shift+Windows+F", nativeError: 1409)));
        try
        {
            var priority = await backend.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(MessagePriority.Critical, priority);
            Assert.False(starting.IsCompleted);
            backend.Completed.TrySetResult();
            Assert.False(await starting.WaitAsync(TimeSpan.FromSeconds(5)));
            await queue.DisposeAsync();
            Assert.False(backend.Interrupted);
            Assert.Empty(interaction.Messages);
        }
        finally
        {
            backend.Completed.TrySetResult();
            await starting.WaitAsync(TimeSpan.FromSeconds(5));
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    private sealed class CompletionBackend : ISpeechBackend
    {
        public TaskCompletionSource<MessagePriority> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Interrupted { get; private set; }
        public void EnsureAvailable() { }
        public void CancelSpeech() => Interrupted |= Started.Task.IsCompleted && !Completed.Task.IsCompleted;
        public ValueTask SpeakAsync(string text, MessagePriority priority, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult(priority);
            return priority == MessagePriority.Critical ? new ValueTask(Completed.Task.WaitAsync(cancellationToken)) : ValueTask.CompletedTask;
        }
    }

    private sealed class Interaction : IHotkeyStartupInteraction
    {
        public bool IsEts2Foreground { get; set; }
        public List<string> Messages { get; } = [];
        public void ShowHotkeyError(string message, OutputLanguage language) => Messages.Add(message);
    }

    private sealed class Output : IAnnouncementOutput
    {
        public List<string> Messages { get; } = [];
        public ValueTask AnnounceAsync(Announcement message, CancellationToken cancellationToken = default)
        { Messages.Add(message.Text); return ValueTask.CompletedTask; }
        public ValueTask StopAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }
}
