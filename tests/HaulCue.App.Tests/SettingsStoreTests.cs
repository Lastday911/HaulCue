using HaulCue.Core;

namespace HaulCue.App.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("haulcue-settings-").FullName;
    private static readonly EffectiveSettings Defaults = ConfigurationParser.Parse(ConfigurationParser.DefaultJson).Settings;

    private string FilePath => Path.Combine(directory, "config.json");

    [Fact]
    public void Saved_settings_are_read_back_and_the_previous_file_is_kept()
    {
        File.WriteAllText(FilePath, ConfigurationParser.DefaultJson);
        var changed = Defaults with
        {
            Language = ConfiguredLanguage.English,
            Units = UnitSystem.Imperial,
            OpenWindowAtStart = false,
            NvdaPortablePath = @"C:\Prüfung\nvda.exe",
            ServiceAnnouncements = new(ServiceAnnouncementMode.WhenNeeded, ServiceAnnouncementMode.Off),
            Diagnostics = new(true, true),
        };

        Assert.Null(Store().Save(changed));

        var loaded = ConfigurationFile.Load(directory).Result;
        Assert.Empty(loaded.Errors);
        Assert.Equal(ConfigurationParser.Write(changed), ConfigurationParser.Write(loaded.Settings));
        Assert.Equal(ConfigurationParser.DefaultJson, File.ReadAllText(FilePath + ".bak"));
        Assert.Equal(["config.json", "config.json.bak"], Directory.GetFiles(directory).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void One_store_can_save_repeatedly()
    {
        File.WriteAllText(FilePath, ConfigurationParser.DefaultJson);
        var store = Store();
        Assert.Null(store.Save(Defaults with { Units = UnitSystem.Imperial }));
        Assert.Null(store.Save(Defaults));
        Assert.Equal(ConfigurationParser.DefaultJson, File.ReadAllText(FilePath));
    }

    [Fact]
    public void A_file_changed_elsewhere_is_not_overwritten()
    {
        File.WriteAllText(FilePath, ConfigurationParser.DefaultJson);
        var store = Store();
        File.WriteAllText(FilePath, "{ \"units\": \"imperial\" }");
        Assert.Equal(SettingsField.File, store.Save(Defaults)!.Field);
        Assert.Equal("{ \"units\": \"imperial\" }", File.ReadAllText(FilePath));
    }

    [Fact]
    public void An_interrupted_migration_blocks_saving()
    {
        File.WriteAllText(FilePath + ".migration-original", "original");
        Assert.Equal(SettingsField.File, Store().Save(Defaults)!.Field);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void A_damaged_file_is_replaced_only_on_request_and_stays_as_backup()
    {
        File.WriteAllText(FilePath, "{ broken");
        Assert.Null(Store().Save(Defaults));
        Assert.Equal("{ broken", File.ReadAllText(FilePath + ".bak"));
    }

    [Fact]
    public void Duplicate_combinations_name_both_queries()
    {
        var problem = Store().Save(WithChord(HotkeyCommand.Fuel, Chord(HotkeyCommand.Speed)))!;
        Assert.Equal(SettingsField.Hotkey, problem.Field);
        Assert.Contains("Kraftstoff", problem.Message);
        Assert.Contains("Fahrt", problem.Message);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void A_combination_without_a_modifier_is_refused()
    {
        var problem = Store().Save(WithChord(HotkeyCommand.Fuel, new HotkeyChord(0, 'F')))!;
        Assert.Equal(HotkeyCommand.Fuel, problem.Command);
    }

    [Fact]
    public void A_combination_taken_by_another_program_is_refused_before_it_can_stop_the_next_start()
    {
        var taken = new HotkeyChord(14, 'B');
        var problem = Store(free: chord => chord != taken).Save(WithChord(HotkeyCommand.Fuel, taken))!;
        Assert.Equal((SettingsField.Hotkey, HotkeyCommand.Fuel), (problem.Field, problem.Command));
        Assert.Contains("Strg+Umschalt+Windows+B", problem.Message);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void Swapping_two_own_combinations_does_not_ask_Windows()
    {
        var swapped = Defaults with
        {
            Hotkeys = [.. Defaults.Hotkeys.Select(x => x.Command switch
            {
                HotkeyCommand.Fuel => x with { Chord = Chord(HotkeyCommand.Speed) },
                HotkeyCommand.Speed => x with { Chord = Chord(HotkeyCommand.Fuel) },
                _ => x,
            })],
        };
        Assert.Null(Store(free: _ => false).Save(swapped));
    }

    [Fact]
    public void A_path_without_the_prepared_nvda_copy_is_refused()
    {
        Assert.Equal(SettingsField.NvdaPath, Store(nvda: _ => false).Save(Defaults)!.Field);
        Assert.False(File.Exists(FilePath));
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private SettingsStore Store(Func<HotkeyChord, bool>? free = null, Func<string, bool>? nvda = null) =>
        new(FilePath, OutputLanguage.German, Defaults.Hotkeys.Select(x => x.Chord), free ?? (_ => true), nvda ?? (_ => true));

    private static HotkeyChord Chord(HotkeyCommand command) => Defaults.Hotkeys.Single(x => x.Command == command).Chord;

    private static EffectiveSettings WithChord(HotkeyCommand command, HotkeyChord chord) => Defaults with
    {
        Hotkeys = [.. Defaults.Hotkeys.Select(x => x.Command == command ? x with { Chord = chord } : x)],
    };
}
