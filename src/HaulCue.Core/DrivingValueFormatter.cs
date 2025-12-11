namespace HaulCue.Core;

public enum OutputLanguage
{
    German,
    English,
}

public static class DrivingValueFormatter
{
    public static string FormatSpeed(
        double metresPerSecond,
        OutputLanguage language,
        UnitSystem units = UnitSystem.Metric)
    {
        var value = new TelemetryValueFormatter(language, units).Speed(metresPerSecond);
        return value is null ? FormatUnavailableSpeed(language) : value + ".";
    }

    public static string FormatUnavailableSpeed(OutputLanguage language)
    {
        return language switch
        {
            OutputLanguage.German => "Geschwindigkeit nicht verfügbar.",
            OutputLanguage.English => "Speed unavailable.",
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported language."),
        };
    }

    public static string FormatTelemetryUnavailable(OutputLanguage language)
    {
        return language switch
        {
            OutputLanguage.German => "Telemetrie nicht verfügbar.",
            OutputLanguage.English => "Telemetry unavailable.",
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported language."),
        };
    }

    public static string PrefixPaused(string message, OutputLanguage language)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return language switch
        {
            OutputLanguage.German => $"Spiel pausiert. {message}",
            OutputLanguage.English => $"Game paused. {message}",
            _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Unsupported language."),
        };
    }
}
