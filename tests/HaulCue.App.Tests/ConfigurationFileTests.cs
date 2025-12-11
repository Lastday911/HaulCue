using System.Text;
using HaulCue.Core;

namespace HaulCue.App.Tests;

public sealed class ConfigurationFileTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "HaulCue-config-" + Guid.NewGuid());
    private string ConfigPath => Path.Combine(directory, "config.json");

    [Fact]
    public void Invalid_utf8_fuzz_uses_defaults_and_never_rewrites_original_bytes()
    {
        Directory.CreateDirectory(directory);
        var random = new Random(20260906);
        for (var index = 0; index < 32; index++)
        {
            var bytes = new byte[random.Next(1, 512)];
            random.NextBytes(bytes);
            bytes[0] = 0xff; // Never a valid UTF-8 leading byte.
            File.WriteAllBytes(ConfigPath, bytes);
            var loaded = ConfigurationFile.Load(directory);
            Assert.NotEmpty(loaded.Result.Errors);
            Assert.Equal(ConfiguredLanguage.Auto, loaded.Result.Settings.Language);
            Assert.False(loaded.Result.Settings.Diagnostics.IncludeNames);
            Assert.Equal(bytes, File.ReadAllBytes(ConfigPath));
        }
    }

    [Fact]
    public void Legacy_config_is_migrated_once_with_exact_original_backup_and_settings_preserved()
    {
        Directory.CreateDirectory(directory);
        const string original = "{\"language\":\"en\",\"units\":\"imperial\",\"nvdaPortablePath\":\"custom/nvda.exe\"}";
        File.WriteAllText(ConfigPath, original);
        var loaded = ConfigurationFile.Load(directory);
        Assert.Empty(loaded.Result.Errors);
        Assert.Equal(ConfiguredLanguage.English, loaded.Result.Settings.Language);
        Assert.Equal(UnitSystem.Imperial, loaded.Result.Settings.Units);
        Assert.Equal("custom/nvda.exe", loaded.Result.Settings.NvdaPortablePath);
        var backup = Assert.Single(Directory.GetFiles(directory, "config.json.*.bak"));
        Assert.Equal(original, File.ReadAllText(backup));
        Assert.Contains("\"schemaVersion\": 1", File.ReadAllText(ConfigPath));
        var migrated = File.ReadAllBytes(ConfigPath);
        ConfigurationFile.Load(directory);
        Assert.Equal(migrated, File.ReadAllBytes(ConfigPath));
        Assert.Single(Directory.GetFiles(directory, "*.bak"));
    }

    [Fact]
    public void Read_only_legacy_file_stops_migration_without_losing_original_or_leaving_temporary_files()
    {
        Directory.CreateDirectory(directory);
        const string original = "{\"language\":\"en\"}";
        File.WriteAllText(ConfigPath, original);
        File.SetAttributes(ConfigPath, FileAttributes.ReadOnly);
        try
        {
            Assert.True(ConfigurationFile.Load(directory).Result.IsFatal);
            Assert.Equal(original, File.ReadAllText(ConfigPath));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { File.SetAttributes(ConfigPath, FileAttributes.Normal); }
    }

    [Theory]
    [InlineData("{\"language\":\"en\",\"extra\":1}")]
    [InlineData("{\"language\":\"en\",\"units\":\"bad\"}")]
    [InlineData("{\"language\":\"en\",\"language\":\"de\"}")]
    public void Migration_never_rewrites_partially_invalid_or_unknown_fields(string original)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(ConfigPath, original);
        Assert.NotEmpty(ConfigurationFile.Load(directory).Result.Errors);
        Assert.Equal(original, File.ReadAllText(ConfigPath));
        Assert.Empty(Directory.GetFiles(directory, "*.bak"));
    }

    [Fact]
    public void Loaded_settings_remain_unchanged_until_next_load()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(ConfigPath, "{\"schemaVersion\":1,\"language\":\"en\"}");
        var loaded = ConfigurationFile.Load(directory);
        File.WriteAllText(ConfigPath, "{\"schemaVersion\":1,\"language\":\"de\"}");
        Assert.Equal(ConfiguredLanguage.English, loaded.Result.Settings.Language);
        Assert.Equal(ConfiguredLanguage.German, ConfigurationFile.Load(directory).Result.Settings.Language);
    }

    [Fact]
    public void Missing_file_creates_full_defaults_and_an_existing_file_is_never_rewritten()
    {
        var first = ConfigurationFile.Load(directory);
        Assert.True(first.Created);
        Assert.Equal(ConfigPath, first.Path);
        Assert.Equal(ConfigurationParser.DefaultJson, File.ReadAllText(ConfigPath));
        Assert.Empty(first.Result.Errors);
        const string text = "{\"language\":\"en\",\"units\":\"invalid\"}";
        File.WriteAllText(ConfigPath, text);
        var second = ConfigurationFile.Load(directory);
        Assert.False(second.Created);
        Assert.Equal(ConfiguredLanguage.English, second.Result.Settings.Language);
        Assert.Single(second.Result.Errors);
        Assert.Equal(text, File.ReadAllText(ConfigPath));
    }

    [Theory]
    [InlineData("{\"units\":}")]
    [InlineData("{\"schemaVersion\":999}")]
    public void Malformed_and_future_files_remain_byte_identical(string text)
    {
        Directory.CreateDirectory(directory);
        var bytes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(ConfigPath, bytes);
        Assert.NotEmpty(ConfigurationFile.Load(directory).Result.Errors);
        Assert.Equal(bytes, File.ReadAllBytes(ConfigPath));
    }

    [Fact]
    public void Invalid_utf8_is_not_replaced_silently_and_does_not_overwrite_user_data()
    {
        Directory.CreateDirectory(directory);
        byte[] bytes = [0xFF, 0xFE, 0, 1];
        File.WriteAllBytes(ConfigPath, bytes);
        var loaded = ConfigurationFile.Load(directory);
        Assert.Single(loaded.Result.Errors);
        Assert.False(loaded.Result.IsFatal);
        Assert.Equal(ConfiguredLanguage.Auto, loaded.Result.Settings.Language);
        Assert.Equal(bytes, File.ReadAllBytes(ConfigPath));
    }

    [Theory]
    [InlineData(false, true, 1, 1)]
    [InlineData(true, true, 1, 0)]
    [InlineData(false, false, 0, 0)]
    public void Partial_errors_are_collected_and_presented_safely_before_registering(bool foreground, bool allowed, int spoken, int dialogs)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(ConfigPath, "{\n\"language\":\"en\",\n\"units\":\"bad\",\n\"diagnostics\":{\"includeNames\":2}\n}");
        var config = ConfigurationFile.Load(directory);
        var output = new Output();
        var interaction = new Interaction(foreground);
        var startup = new HotkeyStartup(directory, output, new Guard(allowed), interaction, OutputLanguage.English);
        IReadOnlyList<HotkeyBinding>? registered = null;
        Assert.True(startup.TryStart(config, bindings => registered = bindings));
        Assert.Equal(HotkeyConfiguration.Defaults, registered);
        Assert.Equal(spoken, output.Messages.Count);
        Assert.Equal(dialogs, interaction.Messages.Count);
        if (spoken == 1)
        {
            Assert.Equal(MessagePriority.Manual, output.Messages[0].Priority);
            var text = output.Messages[0].Text;
            Assert.Contains(ConfigPath, text);
            Assert.Contains("field $.units, line 3", text);
            Assert.Contains("field $.diagnostics.includeNames, line 4", text);
        }
    }

    [Fact]
    public async Task Created_path_is_spoken_and_loaded_settings_drive_the_real_lifecycle()
    {
        var output = new Output();
        var guard = new Guard(true);
        var startup = new HotkeyStartup(directory, output, guard, new Interaction(false), OutputLanguage.English);
        Assert.True(startup.TryStart(_ => { }));
        Assert.Contains(ConfigPath, Assert.Single(output.Messages).Text);
        File.WriteAllText(ConfigPath, """{"language":"en","units":"imperial"}""");
        var config = ConfigurationFile.Load(directory);
        var feed = new HaulCue.Telemetry.SyntheticTelemetryFeed(new(TelemetryStatus.Live, 1, 80 / 3.6));
        var app = new ApplicationLifecycle(feed, output, config.Result.Settings, guard);
        await app.ExecuteAsync(HotkeyCommand.Speed);
        Assert.StartsWith("50 miles per hour.", output.Messages[^1].Text);
    }

    [Fact]
    public void Future_version_aborts_without_registering_and_large_file_is_preserved()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(ConfigPath, """{"schemaVersion":2}""");
        var output = new Output();
        var startup = new HotkeyStartup(directory, output, new Guard(true), new Interaction(false), OutputLanguage.English);
        Assert.False(startup.TryStart(_ => Assert.Fail("Must not register")));
        Assert.Contains("startup stopped", Assert.Single(output.Messages).Text);
        File.WriteAllBytes(ConfigPath, new byte[ConfigurationFile.MaximumBytes + 1]);
        Assert.Single(ConfigurationFile.Load(directory).Result.Errors);
        Assert.Equal(ConfigurationFile.MaximumBytes + 1, new FileInfo(ConfigPath).Length);
    }

    [Fact]
    public void Long_error_lists_remain_complete_on_disk_and_in_the_safe_dialog()
    {
        Directory.CreateDirectory(directory);
        var errors = Enumerable.Range(1, 60).Select(i => new ConfigurationError("$.field" + i,
            "An invalid configuration value must be corrected.", i)).ToArray();
        var configuration = new LoadedConfiguration(ConfigPath, new(new(ConfiguredLanguage.English, UnitSystem.Metric), errors));
        var output = new Output();
        var interaction = new Interaction(false);
        var startup = new HotkeyStartup(directory, output, new Guard(true), interaction, OutputLanguage.English);
        Assert.True(startup.TryStart(configuration, _ => { }));
        Assert.Contains("field $.field60, line 60", Assert.Single(interaction.Messages));
        Assert.Contains("field $.field60, line 60", File.ReadAllText(Path.Combine(directory, "pending-hotkey-error.txt")));
        Assert.Contains("Full error list:", Assert.Single(output.Messages).Text);
    }

    [Fact]
    public void Failed_first_path_announcement_uses_the_failure_handler_before_registering_keys()
    {
        var configuration = ConfigurationFile.Load(directory);
        var failure = new InvalidOperationException("NVDA unavailable after startup check");
        Exception? observed = null;
        var startup = new HotkeyStartup(directory, new FailingOutput(failure), new Guard(true),
            new Interaction(true), OutputLanguage.English);
        Assert.False(startup.TryStart(configuration, _ => Assert.Fail("No keys before startup notice succeeds"), error => observed = error));
        Assert.Same(failure, observed);
    }

    private sealed class FailingOutput(Exception error) : IAnnouncementOutput
    {
        public ValueTask AnnounceAsync(Announcement announcement, CancellationToken cancellationToken = default) => ValueTask.FromException(error);
        public ValueTask StopAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }

    private sealed record Guard(bool IsOutputAllowed) : IOutputGuard;
    private sealed class Interaction(bool foreground) : IHotkeyStartupInteraction
    {
        public bool IsEts2Foreground => foreground;
        public List<string> Messages { get; } = [];
        public void ShowHotkeyError(string message, OutputLanguage language) => Messages.Add(message);
    }
    private sealed class Output : IAnnouncementOutput
    {
        public List<Announcement> Messages { get; } = [];
        public ValueTask AnnounceAsync(Announcement announcement, CancellationToken cancellationToken = default)
        { Messages.Add(announcement); return ValueTask.CompletedTask; }
        public ValueTask StopAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }

    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
