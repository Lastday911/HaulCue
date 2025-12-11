namespace HaulCue.App.Tests;

public sealed class ApplicationPackagingContractTests
{
    [Fact]
    public void Shipped_example_matches_the_complete_runtime_defaults()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "config.example.json"));
        var parsed = HaulCue.Core.ConfigurationParser.Parse(text);
        Assert.Empty(parsed.Errors);
        var defaults = HaulCue.Core.ConfigurationParser.Parse(HaulCue.Core.ConfigurationParser.DefaultJson).Settings;
        Assert.Equal(defaults.Hotkeys, parsed.Settings.Hotkeys);
        Assert.Equal(defaults.NvdaPortablePath, parsed.Settings.NvdaPortablePath);
        Assert.False(parsed.Settings.Diagnostics.IncludeNames);
    }
    [Fact]
    public void Product_assembly_uses_the_documented_executable_name()
    {
        Assert.Equal("HaulCue", typeof(GlobalHotkeyWindow).Assembly.GetName().Name);
    }
}
