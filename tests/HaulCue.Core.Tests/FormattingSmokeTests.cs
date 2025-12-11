using HaulCue.Core;

namespace HaulCue.Core.Tests;

public sealed class FormattingSmokeTests
{
    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric, "80 Kilometer pro Stunde.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric, "80 kilometers per hour.")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial, "50 Meilen pro Stunde.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial, "50 miles per hour.")]
    public void Speed_value_has_exact_localized_text(
        OutputLanguage language,
        UnitSystem units,
        string expected)
    {
        Assert.Equal(expected, DrivingValueFormatter.FormatSpeed(80d / 3.6d, language, units));
    }
}
