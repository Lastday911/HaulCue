using HaulCue.Core;

namespace HaulCue.Core.Tests;

public sealed class ConfigurationSmokeTests
{
    [Fact]
    public void Json_produces_effective_settings_and_understandable_errors()
    {
        const string json = """
            {
              "language": "en",
              "units": "nautical"
            }
            """;

        var result = ConfigurationParser.Parse(json);

        Assert.Equal(ConfiguredLanguage.English, result.Settings.Language);
        Assert.Equal(UnitSystem.Metric, result.Settings.Units);
        var error = Assert.Single(result.Errors);
        Assert.Equal("$.units", error.Field);
        Assert.Equal("Expected 'metric' or 'imperial'.", error.Reason);
    }
}
