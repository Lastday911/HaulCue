using HaulCue.Core;

namespace HaulCue.Core.Tests;

public sealed class ConfigurationContractTests
{
    [Fact]
    public void Full_defaults_roundtrip_without_a_speech_provider()
    {
        var json = ConfigurationParser.DefaultJson;
        var result = ConfigurationParser.Parse(json);
        Assert.Empty(result.Errors);
        Assert.False(result.IsFatal);
        Assert.Equal(1, result.Settings.SchemaVersion);
        Assert.Equal(HotkeyConfiguration.Defaults, result.Settings.Hotkeys);
        Assert.False(result.Settings.Diagnostics.IncludeNames);
        Assert.False(result.Settings.Diagnostics.IncludePosition);
        Assert.Contains("includePosition", json);
        Assert.DoesNotContain("provider", json);
        Assert.Contains("fuelPercent", json);
        Assert.Contains("wearPercent", json);
    }

    [Fact]
    public void Generated_defaults_stay_hand_editable_without_unicode_escapes()
    {
        var json = ConfigurationParser.DefaultJson;

        Assert.Contains("\"Ctrl+Shift+Windows+S\"", json);
        Assert.DoesNotContain(@"\u", json);
    }

    [Fact]
    public void All_invalid_fields_are_reported_with_lines_while_valid_fields_survive()
    {
        var result = ConfigurationParser.Parse("""
            {
              "language": "en",
              "units": "nautical",
              "diagnostics": {"includeNames": "yes"},
              "thresholds": {"fuelPercent": [1], "wearPercent": [5,10,25,50]},
              "hotkeys": {"speed": "Alt+F8"}
            }
            """);
        Assert.Equal(ConfiguredLanguage.English, result.Settings.Language);
        Assert.Equal(UnitSystem.Metric, result.Settings.Units);
        Assert.False(result.Settings.Diagnostics.IncludeNames);
        Assert.Equal(new HotkeyChord(1, 0x77), result.Settings.Hotkeys.Single(x => x.Command == HotkeyCommand.Speed).Chord);
        Assert.Equal(["$.units", "$.diagnostics.includeNames", "$.thresholds.fuelPercent"], result.Errors.Select(x => x.Field));
        Assert.Equal([3L, 4L, 5L], result.Errors.Select(x => x.LineNumber));
        Assert.False(result.IsFatal);
    }

    [Theory]
    [InlineData("{\"language\":\"en\",\"language\":\"de\"}")]
    [InlineData("{\"language\":/*comment*/\"en\"}")]
    [InlineData("{\"language\":\"en\",}")]
    [InlineData("[]")]
    public void Ambiguous_or_malformed_settings_use_safe_defaults(string json)
    {
        var result = ConfigurationParser.Parse(json);
        Assert.NotEmpty(result.Errors);
        Assert.Equal(ConfiguredLanguage.Auto, result.Settings.Language);
    }

    [Fact]
    public void Future_schema_and_bad_hotkeys_are_fatal_but_other_errors_are_still_collected()
    {
        var result = ConfigurationParser.Parse("""{"schemaVersion":2,"units":"bad","hotkeys":{"speed":"G","fuel":"F"}}""");
        Assert.True(result.IsFatal);
        Assert.Equal(4, result.Errors.Count);
    }

    [Fact]
    public void Valid_privacy_opt_in_and_independent_units_are_retained()
    {
        var result = ConfigurationParser.Parse("""{"language":"de","units":"imperial","diagnostics":{"includeNames":true}}""");
        Assert.Empty(result.Errors);
        Assert.True(result.Settings.Diagnostics.IncludeNames);
        Assert.Equal(UnitSystem.Imperial, result.Settings.Units);
    }

    [Fact]
    public void Service_announcements_default_to_always_and_accept_the_three_modes_per_kind()
    {
        var defaults = ConfigurationParser.Parse(ConfigurationParser.DefaultJson);
        var chosen = ConfigurationParser.Parse("""{"serviceAnnouncements":{"fuel":"whenNeeded","rest":"off"}}""");
        var partial = ConfigurationParser.Parse("""{"serviceAnnouncements":{"rest":"whenNeeded"}}""");

        Assert.Empty(defaults.Errors);
        Assert.Contains("\"serviceAnnouncements\"", ConfigurationParser.DefaultJson);
        Assert.Equal(new ServiceAnnouncementSettings(), defaults.Settings.ServiceAnnouncements);
        Assert.Equal(ServiceAnnouncementMode.Always, defaults.Settings.ServiceAnnouncements.Fuel);
        Assert.Empty(chosen.Errors);
        Assert.Equal(new ServiceAnnouncementSettings(ServiceAnnouncementMode.WhenNeeded, ServiceAnnouncementMode.Off), chosen.Settings.ServiceAnnouncements);
        Assert.Equal(new ServiceAnnouncementSettings(ServiceAnnouncementMode.Always, ServiceAnnouncementMode.WhenNeeded), partial.Settings.ServiceAnnouncements);
    }

    [Fact]
    public void An_unknown_service_announcement_mode_is_reported_and_switches_that_kind_off()
    {
        var result = ConfigurationParser.Parse("{\n\"serviceAnnouncements\":{\n\"fuel\":\"sometimes\",\n\"rest\":true,\n\"parking\":\"always\"}}");

        Assert.False(result.IsFatal);
        Assert.Equal(new ServiceAnnouncementSettings(ServiceAnnouncementMode.Off, ServiceAnnouncementMode.Off), result.Settings.ServiceAnnouncements);
        Assert.Equal(
            ["$.serviceAnnouncements.parking", "$.serviceAnnouncements.fuel", "$.serviceAnnouncements.rest"],
            result.Errors.Select(x => x.Field));
        Assert.Equal([5L, 3L, 4L], result.Errors.Select(x => x.LineNumber));
    }

    [Fact]
    public void Position_recording_is_a_separate_opt_in_that_only_true_enables()
    {
        var enabled = ConfigurationParser.Parse("""{"diagnostics":{"includePosition":true}}""");
        var namesOnly = ConfigurationParser.Parse("""{"diagnostics":{"includeNames":true}}""");
        var wrongType = ConfigurationParser.Parse("""{"diagnostics":{"includePosition":"yes"}}""");

        Assert.Empty(enabled.Errors);
        Assert.True(enabled.Settings.Diagnostics.IncludePosition);
        Assert.False(enabled.Settings.Diagnostics.IncludeNames);
        Assert.False(namesOnly.Settings.Diagnostics.IncludePosition);
        Assert.False(wrongType.Settings.Diagnostics.IncludePosition);
        Assert.Equal(["$.diagnostics.includePosition"], wrongType.Errors.Select(x => x.Field));
        Assert.False(wrongType.IsFatal);
    }

    [Theory]
    [InlineData("{\n\"language\":\"\\uD800\"}", "$.language")]
    [InlineData("{\n\"\\uD800\":true}", "$")]
    [InlineData("{\n\"language\":\"\\uDC00\"}", "$.language")]
    public void Invalid_unicode_escapes_are_reported_instead_of_crashing(string json, string field)
    {
        var result = ConfigurationParser.Parse(json);
        var error = Assert.Single(result.Errors);
        Assert.Equal(field, error.Field);
        Assert.Equal(2, error.LineNumber);
        Assert.Equal(ConfiguredLanguage.Auto, result.Settings.Language);
    }

    [Fact]
    public void Valid_unicode_pairs_do_not_invalidate_neighbouring_settings()
    {
        var result = ConfigurationParser.Parse("""{"language":"en","unused":"\uD83D\uDE80"}""");
        Assert.Equal(ConfiguredLanguage.English, result.Settings.Language);
        Assert.Equal("$.unused", Assert.Single(result.Errors).Field);
    }

    [Fact]
    public void Written_settings_parse_back_without_errors_or_changes()
    {
        var settings = ConfigurationParser.Parse(ConfigurationParser.DefaultJson).Settings with
        {
            Language = ConfiguredLanguage.German,
            Units = UnitSystem.Imperial,
            OpenWindowAtStart = false,
            NvdaPortablePath = "C:/Größe \"x\"/nvda.exe",
            MapImportPath = "D:/import.exe",
            Diagnostics = new(true, true),
            ServiceAnnouncements = new(ServiceAnnouncementMode.Off, ServiceAnnouncementMode.WhenNeeded),
        };
        var parsed = ConfigurationParser.Parse(ConfigurationParser.Write(settings));
        Assert.Empty(parsed.Errors);
        Assert.Equal(settings with { Hotkeys = [] }, parsed.Settings with { Hotkeys = [] });
        Assert.Equal(settings.Hotkeys, parsed.Settings.Hotkeys);
    }

    [Fact]
    public void Window_and_map_import_settings_are_optional_and_never_stop_the_start()
    {
        var missing = ConfigurationParser.Parse("{}").Settings;
        Assert.True(missing.OpenWindowAtStart);
        Assert.Equal("MapImport/HaulCue.MapImport.exe", missing.MapImportPath);
        var wrong = ConfigurationParser.Parse("""{ "openWindowAtStart": 1, "mapImportPath": "" }""");
        Assert.False(wrong.IsFatal);
        Assert.Equal(["$.mapImportPath", "$.openWindowAtStart"], wrong.Errors.Select(x => x.Field).Order());
        Assert.True(wrong.Settings.OpenWindowAtStart);
    }

    [Fact]
    public void Described_combinations_can_be_read_back_in_both_languages()
    {
        foreach (var binding in HotkeyConfiguration.Defaults)
            foreach (var language in Enum.GetValues<OutputLanguage>())
            {
                Assert.True(HotkeyChord.TryParse(binding.Chord.Describe(language), out var parsed));
                Assert.Equal(binding.Chord, parsed);
            }
        Assert.Equal("Strg+Umschalt+Windows+G", new HotkeyChord(14, 'G').Describe(OutputLanguage.German));
    }
}
