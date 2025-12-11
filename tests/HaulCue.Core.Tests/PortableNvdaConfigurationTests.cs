namespace HaulCue.Core.Tests;

public sealed class PortableNvdaConfigurationTests
{
    [Fact]
    public void Existing_configs_and_generated_defaults_choose_the_side_by_side_portable_copy()
    {
        Assert.Equal("NVDA/nvda.exe", ConfigurationParser.Parse("{}").Settings.NvdaPortablePath);
        var defaults = ConfigurationParser.Parse(ConfigurationParser.DefaultJson);
        Assert.Empty(defaults.Errors);
        Assert.Equal("NVDA/nvda.exe", defaults.Settings.NvdaPortablePath);
    }

    [Fact]
    public void Explicit_portable_path_preserves_other_settings()
    {
        var config = ConfigurationParser.Parse("""{"language":"en","units":"imperial","nvdaPortablePath":"D:/My NVDA/nvda.exe"}""");
        Assert.Empty(config.Errors);
        Assert.Equal("D:/My NVDA/nvda.exe", config.Settings.NvdaPortablePath);
        Assert.Equal(ConfiguredLanguage.English, config.Settings.Language);
        Assert.Equal(UnitSystem.Imperial, config.Settings.Units);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("123")]
    [InlineData("\"\"")]
    [InlineData("\"   \"")]
    public void Invalid_portable_setting_is_fatal_not_a_silent_choice_of_another_copy(string value)
    {
        var config = ConfigurationParser.Parse("{\"nvdaPortablePath\":" + value + "}");
        Assert.True(config.IsFatal);
        Assert.Equal("$.nvdaPortablePath", Assert.Single(config.Errors).Field);
    }

    [Fact]
    public void Duplicate_portable_paths_are_fatal()
    {
        var config = ConfigurationParser.Parse("""{"nvdaPortablePath":"a/nvda.exe","nvdaPortablePath":"b/nvda.exe"}""");
        Assert.True(config.IsFatal);
    }
}
