using System.Globalization;

namespace HaulCue.Core.Tests;

public sealed class TelemetryValueFormatterTests
{
    [Theory]
    [InlineData(OutputLanguage.German, "0 Kilometer pro Stunde")]
    [InlineData(OutputLanguage.English, "0 kilometers per hour")]
    public void A_standing_truck_with_sensor_noise_below_zero_is_not_announced_as_reversing(
        OutputLanguage language, string expected)
    {
        var format = new TelemetryValueFormatter(language, UnitSystem.Metric);

        Assert.Equal(expected, format.Speed(-0.01));
        Assert.Equal(expected, format.Speed(-0.0));
        Assert.StartsWith(language == OutputLanguage.German ? "Rückwärtsfahrt, 1 " : "Reversing, 1 ", format.Speed(-0.2));
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Rückwärtsfahrt, 0 Kilometer pro Stunde")]
    [InlineData(OutputLanguage.English, "Reversing, 0 kilometers per hour")]
    public void A_truck_creeping_backwards_below_the_rounding_limit_still_announces_the_direction(
        OutputLanguage language, string expected)
    {
        var format = new TelemetryValueFormatter(language, UnitSystem.Metric);

        // 0.36 km/h rounds to 0, but the truck is rolling backwards 6 m per minute.
        Assert.Equal(expected, format.Speed(-0.1));
        Assert.Equal(expected, format.Speed(-0.1 / 3.6));
    }

    [Theory]
    [InlineData("auto", "metric", "en-GB", "1 kilometer per hour")]
    [InlineData("auto", "imperial", "ar-EG", "1 Meile pro Stunde")]
    [InlineData("de", "metric", "en-US", "1 Kilometer pro Stunde")]
    [InlineData("de", "imperial", "en-US", "1 Meile pro Stunde")]
    [InlineData("en", "metric", "de-DE", "1 kilometer per hour")]
    [InlineData("en", "imperial", "de-DE", "1 mile per hour")]
    public void Json_language_and_units_reach_the_formatter_independently(
        string language, string units, string culture, string expected)
    {
        var parsed = ConfigurationParser.Parse($$"""{"language":"{{language}}","units":"{{units}}"}""");
        Assert.Empty(parsed.Errors);
        var outputLanguage = OutputLanguageResolver.Resolve(parsed.Settings.Language, CultureInfo.GetCultureInfo(culture));
        var format = new TelemetryValueFormatter(outputLanguage, parsed.Settings.Units);
        Assert.Equal(expected, format.Speed(units == "metric" ? 1 / 3.6 : 0.44704));
    }

    [Theory]
    [InlineData("en-US", OutputLanguage.English)]
    [InlineData("en-GB", OutputLanguage.English)]
    [InlineData("de-AT", OutputLanguage.German)]
    [InlineData("ar-EG", OutputLanguage.German)]
    public void Automatic_language_uses_the_ui_language_with_a_german_fallback(string culture, OutputLanguage expected)
    {
        Assert.Equal(expected, OutputLanguageResolver.Resolve(ConfiguredLanguage.Auto, CultureInfo.GetCultureInfo(culture)));
        Assert.Equal(OutputLanguage.English, OutputLanguageResolver.Resolve(ConfiguredLanguage.English, CultureInfo.GetCultureInfo(culture)));
        Assert.Equal(OutputLanguage.German, OutputLanguageResolver.Resolve(ConfiguredLanguage.German, CultureInfo.GetCultureInfo(culture)));
    }

    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric, "1 Kilometer pro Stunde", "1 Meter", "1,5 Kilometer", "1 Liter")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric, "1 kilometer per hour", "1 meter", "1.5 kilometers", "1 liter")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial, "1 Meile pro Stunde", "3 Fuß", "1,2 Meilen", "1 US-Gallone")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial, "1 mile per hour", "3 feet", "1.2 miles", "1 US gallon")]
    public void Units_and_singulars_are_independent_of_language(OutputLanguage language, UnitSystem units,
        string speed, string shortDistance, string longDistance, string volume)
    {
        var format = new TelemetryValueFormatter(language, units);
        Assert.Equal(speed, format.Speed(units == UnitSystem.Metric ? 1 / 3.6 : 0.44704));
        Assert.Equal(shortDistance, format.Distance(1));
        Assert.Equal(longDistance, format.Distance(units == UnitSystem.Metric ? 1500 : 2000));
        Assert.Equal(volume, format.Volume(units == UnitSystem.Metric ? 1 : 3.785411784));
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Rückwärtsfahrt, 8 Kilometer pro Stunde", "Rückwärtsgang", "Leerlauf", "Gang 3", "1 Stunde und 1 Minute", "2 Stunden", "0 Minuten", "5 Prozent")]
    [InlineData(OutputLanguage.English, "Reversing, 8 kilometers per hour", "Reverse gear", "Neutral", "Gear 3", "1 hour and 1 minute", "2 hours", "0 minutes", "5 percent")]
    public void Driving_percent_and_duration_have_exact_texts(OutputLanguage language,
        string speed, string reverse, string neutral, string gear, string duration, string hours, string zero, string percent)
    {
        var format = new TelemetryValueFormatter(language, UnitSystem.Metric);
        Assert.Equal(speed, format.Speed(-8 / 3.6));
        Assert.Equal(reverse, format.Gear(-1));
        Assert.Equal(neutral, format.Gear(0));
        Assert.Equal(gear, format.Gear(3));
        Assert.Equal(duration, format.Duration(3660));
        Assert.Equal(hours, format.Duration(7200));
        Assert.Equal(zero, format.Duration(0));
        Assert.Equal(percent, format.Percent(0.045));
        Assert.Null(format.Gear(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1d)]
    public void Unavailable_and_invalid_measurements_do_not_become_zero(double? value)
    {
        var format = new TelemetryValueFormatter(OutputLanguage.German, UnitSystem.Metric);
        Assert.Null(format.Distance(value));
        Assert.Null(format.Volume(value));
        Assert.Null(format.Mass(value));
        Assert.Null(format.Duration(value));
        Assert.Null(format.Percent(value));
    }

    [Fact]
    public void Game_names_remain_in_the_supplied_language_and_truncation_is_explicit()
    {
        var english = new TelemetryValueFormatter(OutputLanguage.English, UnitSystem.Metric);
        Assert.Equal("München", english.Text(new TelemetryText("München")));
        Assert.Equal("Nord Süd (truncated)", english.Text(new TelemetryText(" Nord\nSüd ", true)));
        Assert.Null(english.Text(new TelemetryText("\t\r\n")));
        Assert.Null(english.Text(new TelemetryText("\uD800")));
        Assert.EndsWith(" (truncated)", english.Text(new TelemetryText(new string('a', 300))));
        Assert.Equal("1 pound", new TelemetryValueFormatter(OutputLanguage.English, UnitSystem.Imperial).Mass(0.45359237));
        Assert.Equal("10 euros", english.Income(10));
        Assert.Null(english.Percent(1.1));
    }

    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric, "2 Kilometer pro Stunde", "1 Meter", "2 Kilometer", "101 Kilometer", "2 Liter", "2 Kilogramm")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric, "2 kilometers per hour", "1 meter", "2 kilometers", "101 kilometers", "2 liters", "2 kilograms")]
    [InlineData(OutputLanguage.German, UnitSystem.Imperial, "2 Meilen pro Stunde", "1 Fuß", "2 Meilen", "101 Meilen", "2 US-Gallonen", "2 Pfund")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial, "2 miles per hour", "1 foot", "2 miles", "101 miles", "2 US gallons", "2 pounds")]
    public void Plurals_and_long_distance_rounding_have_exact_texts(OutputLanguage language, UnitSystem units,
        string speed, string shortDistance, string distance, string longDistance, string volume, string mass)
    {
        var format = new TelemetryValueFormatter(language, units);
        var metric = units == UnitSystem.Metric;
        Assert.Equal(speed, format.Speed(metric ? 1.5 / 3.6 : 1.5 * 0.44704));
        Assert.Equal(shortDistance, format.Distance(metric ? 1 : 0.3048));
        Assert.Equal(distance, format.Distance(metric ? 2000 : 3218.688));
        Assert.Equal(longDistance, format.Distance(metric ? 100500 : 100.5 * 1609.344));
        Assert.Equal(volume, format.Volume(metric ? 2 : 2 * 3.785411784));
        Assert.Equal(mass, format.Mass(metric ? 2 : 2 * 0.45359237));
    }

    [Theory]
    [InlineData(OutputLanguage.German, "1 Stunde", "1 Minute", "0 Kilometer pro Stunde.", "Rückwärtsfahrt, 8 Kilometer pro Stunde.", "Geschwindigkeit nicht verfügbar.")]
    [InlineData(OutputLanguage.English, "1 hour", "1 minute", "0 kilometers per hour.", "Reversing, 8 kilometers per hour.", "Speed unavailable.")]
    public void Rounded_time_and_existing_speed_query_use_the_common_value_rules(
        OutputLanguage language, string hour, string minute, string zero, string reverse, string missing)
    {
        var format = new TelemetryValueFormatter(language, UnitSystem.Metric);
        Assert.Equal(hour, format.Duration(3599));
        Assert.Equal(minute, format.Duration(30));
        Assert.Equal(zero, DrivingValueFormatter.FormatSpeed(0, language));
        Assert.Equal(reverse, DrivingValueFormatter.FormatSpeed(-8 / 3.6, language));
        Assert.Equal(missing, DrivingValueFormatter.FormatSpeed(double.NaN, language));
        Assert.Null(format.Speed(double.MaxValue));
        Assert.Null(format.Speed(null));
        Assert.Null(format.Text(null));
    }
}
