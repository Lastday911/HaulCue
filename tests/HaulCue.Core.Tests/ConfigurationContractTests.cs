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
}
