namespace HaulCue.Core.Tests;

public sealed class HotkeyConfigurationTests
{
    [Fact]
    public void Defaults_cover_twelve_queries_without_repeat_or_stop_shortcuts()
    {
        var bindings = HotkeyConfiguration.Parse("{}");

        Assert.Equal("SUGNJFDVAKRZ", new string(bindings.Select(b => (char)b.Chord.VirtualKey).ToArray()));
        Assert.Equal(12, bindings.Select(b => b.Command).Distinct().Count());
        Assert.Equal(HotkeyCommand.ServicesAhead, bindings[^2].Command);
        Assert.Equal(HotkeyCommand.NearestRoad, bindings[^1].Command);
        Assert.All(bindings, b => Assert.Equal(14u, b.Chord.Modifiers));
        Assert.Equal(HotkeyCommand.Speed, bindings[2].Command);
        Assert.DoesNotContain(HotkeyConfiguration.Definitions, definition => definition.Id == "repeat");
        Assert.DoesNotContain(HotkeyConfiguration.Definitions, definition => definition.Id == "stopSpeech");
    }

    [Fact]
    public void Removed_repeat_command_cannot_be_reenabled_through_json()
    {
        var failure = Assert.Throws<HotkeyConfigurationException>(() => HotkeyConfiguration.Parse(
            """{"hotkeys":{"repeat":"Ctrl+Shift+Windows+R"}}"""));
        Assert.Equal("repeat", failure.CommandId);
        Assert.Equal("$.hotkeys.repeat", failure.JsonPath);
    }

    [Fact]
    public void Json_overrides_one_command_and_keeps_the_other_defaults()
    {
        var bindings = HotkeyConfiguration.Parse("""{"hotkeys":{"speed":"Alt+F8"}}""");

        Assert.Equal(new HotkeyChord(1, 0x77), bindings.Single(b => b.Command == HotkeyCommand.Speed).Chord);
        Assert.Equal(new HotkeyChord(14, 'F'), bindings.Single(b => b.Command == HotkeyCommand.Fuel).Chord);
    }

    [Fact]
    public void Stop_gesture_is_not_configurable_as_a_registered_hotkey()
    {
        var failure = Assert.Throws<HotkeyConfigurationException>(() => HotkeyConfiguration.Parse(
            """{"hotkeys":{"stopSpeech":"Ctrl+Shift+Windows+Q"}}"""));
        Assert.Equal("$.hotkeys.stopSpeech", failure.JsonPath);
    }

    [Theory]
    [InlineData("G")]
    [InlineData("Ctrl+G+H")]
    [InlineData("Ctrl+F12")]
    [InlineData("Ctrl+Ctrl+G")]
    [InlineData("Ctrl+Win")]
    [InlineData("Ctrl+Mouse1")]
    [InlineData("Ctrl++G")]
    public void Invalid_chord_names_the_command_and_combination(string chord)
    {
        var json = System.Text.Json.JsonSerializer.Serialize(new { hotkeys = new { speed = chord } });

        var failure = Assert.Throws<HotkeyConfigurationException>(() => HotkeyConfiguration.Parse(json));

        Assert.Equal("speed", failure.CommandId);
        Assert.Equal(chord, failure.Combination);
    }

    [Fact]
    public void Equivalent_localized_chords_are_detected_as_duplicates()
    {
        var failure = Assert.Throws<HotkeyConfigurationException>(() => HotkeyConfiguration.Parse(
            """{"hotkeys":{"speed":"windows + umschalt + strg + f"}}"""));

        Assert.Equal(HotkeyFailureKind.Duplicate, failure.Kind);
        Assert.Contains("speed", failure.Message);
        Assert.Contains("fuel", failure.Message);
    }

    [Theory]
    [InlineData("{\"hotkeys\":[]}")]
    [InlineData("{\"hotkeys\":{\"speeed\":\"Ctrl+G\"}}")]
    [InlineData("{\"hotkeys\":{\"speed\":null}}")]
    [InlineData("{\"hotkeys\":{\"speed\":\"Ctrl+G\",\"speed\":\"Alt+G\"}}")]
    [InlineData("{\"hotkeys\":{},\"hotkeys\":{}}")]
    [InlineData("[]")]
    [InlineData("{")]
    public void Malformed_configuration_is_never_silently_accepted(string json)
    {
        Assert.Throws<HotkeyConfigurationException>(() => HotkeyConfiguration.Parse(json));
    }

    [Theory]
    [InlineData("{\n\"unrelated\":{\"speed\":\"x\"},\n\"hotkeys\":{\n\"speed\":\"G\"}}", "$.hotkeys.speed", 4)]
    [InlineData("{\n\"hotkeys\":null}", "$.hotkeys", 2)]
    [InlineData("{\n\"hotkeys\":{\"speeed\":\"Ctrl+G\"}}", "$.hotkeys.speeed", 2)]
    [InlineData("{\n\"hotkeys\":{\n\"speed\":\"Ctrl+Shift+Win+F\"}}", "$.hotkeys.speed", 3)]
    [InlineData("{\n\"hotkeys\":{\"speed\":\"Ctrl+G\",\n\"speed\":\"Alt+G\"}}", "$.hotkeys.speed", 3)]
    [InlineData("{\n\"hotkeys\":{\"speed\":\"G\"", "$", 2)]
    public void Configuration_errors_keep_the_field_and_one_based_source_line(string json, string path, long line)
    {
        var failure = Assert.Throws<HotkeyConfigurationException>(() => HotkeyConfiguration.Parse(json));
        Assert.Equal(path, failure.JsonPath);
        Assert.Equal(line, failure.LineNumber);
    }
}
