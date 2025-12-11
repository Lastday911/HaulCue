using System.Globalization;
using System.Text;

namespace HaulCue.Core;

public static class OutputLanguageResolver
{
    public static OutputLanguage Resolve(ConfiguredLanguage language, CultureInfo? uiCulture = null) => language switch
    {
        ConfiguredLanguage.German => OutputLanguage.German,
        ConfiguredLanguage.English => OutputLanguage.English,
        ConfiguredLanguage.Auto => (uiCulture ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName == "en"
            ? OutputLanguage.English : OutputLanguage.German,
        _ => throw new ArgumentOutOfRangeException(nameof(language)),
    };
}

public sealed class TelemetryValueFormatter
{
    private readonly OutputLanguage language;
    private readonly UnitSystem units;
    private readonly CultureInfo culture;

    public TelemetryValueFormatter(OutputLanguage language, UnitSystem units)
    {
        if (!Enum.IsDefined(language)) throw new ArgumentOutOfRangeException(nameof(language));
        if (!Enum.IsDefined(units)) throw new ArgumentOutOfRangeException(nameof(units));
        this.language = language;
        this.units = units;
        culture = CultureInfo.GetCultureInfo(language == OutputLanguage.English ? "en-US" : "de-DE");
    }

    private string Word(string german, string english) => language == OutputLanguage.English ? english : german;
    private static double Round(double value, int digits = 0) => Math.Round(value, digits, MidpointRounding.AwayFromZero);
    private string Number(double value) => value.ToString("0.#", culture);
    private static bool Nonnegative(double? value) => value is >= 0 && double.IsFinite(value.Value);

    // 0.1 km/h: far above sensor noise at rest, far below any deliberate movement.
    private const double StandstillToleranceMetresPerSecond = 0.1 / 3.6;

    public string? Speed(double? metresPerSecond)
    {
        if (metresPerSecond is not double speed || !double.IsFinite(speed)) return null;
        var value = Round(Math.Abs(speed) * (units == UnitSystem.Metric ? 3.6 : 1 / 0.44704));
        if (!double.IsFinite(value)) return null;
        var label = units == UnitSystem.Metric
            ? Word("Kilometer pro Stunde", value == 1 ? "kilometer per hour" : "kilometers per hour")
            : Word(value == 1 ? "Meile pro Stunde" : "Meilen pro Stunde", value == 1 ? "mile per hour" : "miles per hour");
        // A standing truck may report a few millimetres per second below zero and
        // must not be announced as reversing. Real backward creep keeps the direction
        // even when the spoken number rounds to zero.
        return (speed <= -StandstillToleranceMetresPerSecond ? Word("Rückwärtsfahrt, ", "Reversing, ") : "")
            + Number(value) + " " + label;
    }

    public string? Gear(int? gear) => gear switch
    {
        null => null,
        < 0 => Word("Rückwärtsgang", "Reverse gear"),
        0 => Word("Leerlauf", "Neutral"),
        _ => Word("Gang ", "Gear ") + gear.Value.ToString(culture),
    };

    public string? Distance(double? metres)
    {
        if (!Nonnegative(metres)) return null;
        var distance = metres!.Value;
        if (units == UnitSystem.Metric)
        {
            if (distance < 1000)
            {
                var shortValue = Round(distance);
                return Number(shortValue) + " " + Word("Meter", shortValue == 1 ? "meter" : "meters");
            }
            var value = Round(distance / 1000, distance < 100000 ? 1 : 0);
            return Number(value) + " " + Word("Kilometer", value == 1 ? "kilometer" : "kilometers");
        }
        if (distance < 1609.344)
        {
            var feet = Round(distance / 0.3048);
            return Number(feet) + " " + Word("Fuß", feet == 1 ? "foot" : "feet");
        }
        var miles = Round(distance / 1609.344, distance < 160934.4 ? 1 : 0);
        return Number(miles) + " " + Word(miles == 1 ? "Meile" : "Meilen", miles == 1 ? "mile" : "miles");
    }

    public string? Volume(double? litres)
    {
        if (!Nonnegative(litres)) return null;
        var value = Round(litres!.Value / (units == UnitSystem.Metric ? 1 : 3.785411784), 1);
        var label = units == UnitSystem.Metric
            ? Word("Liter", value == 1 ? "liter" : "liters")
            : Word(value == 1 ? "US-Gallone" : "US-Gallonen", value == 1 ? "US gallon" : "US gallons");
        return Number(value) + " " + label;
    }

    public string? Mass(double? kilograms)
    {
        if (!Nonnegative(kilograms)) return null;
        var value = Round(kilograms!.Value / (units == UnitSystem.Metric ? 1 : 0.45359237));
        if (!double.IsFinite(value)) return null;
        return Number(value) + " " + (units == UnitSystem.Metric
            ? Word("Kilogramm", value == 1 ? "kilogram" : "kilograms")
            : Word("Pfund", value == 1 ? "pound" : "pounds"));
    }

    public string? Percent(double? ratio) => Nonnegative(ratio) && ratio <= 1
        ? Number(Round(ratio.Value * 100)) + Word(" Prozent", " percent") : null;

    public string? Duration(double? seconds)
    {
        if (!Nonnegative(seconds)) return null;
        var totalMinutes = Round(seconds!.Value / 60);
        var hours = Math.Floor(totalMinutes / 60);
        var minutes = totalMinutes % 60;
        var minuteText = Number(minutes) + " " + Word(minutes == 1 ? "Minute" : "Minuten", minutes == 1 ? "minute" : "minutes");
        if (hours == 0) return minuteText;
        var hourText = Number(hours) + " " + Word(hours == 1 ? "Stunde" : "Stunden", hours == 1 ? "hour" : "hours");
        return hourText + (minutes > 0 ? Word(" und ", " and ") + minuteText : "");
    }

    public string? Income(ulong? euros) => euros is null ? null
        : euros.Value.ToString(culture) + " " + Word("Euro", euros == 1 ? "euro" : "euros");

    public string? Text(TelemetryText? text)
    {
        if (text is null || string.IsNullOrWhiteSpace(text.Value)) return null;
        var result = new StringBuilder();
        var truncated = text.IsTruncated;
        var count = 0;
        var space = false;
        foreach (var rune in text.Value.EnumerateRunes())
        {
            if (rune == Rune.ReplacementChar) return null;
            if (Rune.IsControl(rune) || Rune.IsWhiteSpace(rune)) { space = result.Length > 0; continue; }
            if (++count > 128) { truncated = true; break; }
            if (space) result.Append(' ');
            space = false;
            result.Append(rune.ToString());
        }
        if (result.Length == 0) return null;
        return result.ToString() + (truncated ? Word(" (abgeschnitten)", " (truncated)") : "");
    }
}
