namespace HaulCue.Core;

public sealed class DrivingNavigationFormatter
{
    private readonly OutputLanguage language;
    private readonly TelemetryValueFormatter values;
    private readonly QueryText text;

    public DrivingNavigationFormatter(OutputLanguage language, UnitSystem units, bool omitUnavailable = false)
    {
        values = new TelemetryValueFormatter(language, units);
        this.language = language;
        text = new QueryText(language, omitUnavailable);
    }

    public string FormatDriving(double? speedMetresPerSecond, DrivingTelemetry? driving)
    {
        return QueryText.Join(
            text.Value(values.Speed(speedMetresPerSecond), "Geschwindigkeit nicht verfügbar", "Speed unavailable"),
            text.Value(values.Gear(driving?.DisplayedGear ?? driving?.SelectedGear), "Gang nicht verfügbar", "Gear unavailable"),
            text.Value(FormatCruiseControl(driving?.CruiseSpeedMetresPerSecond), "Tempomat nicht verfügbar", "Cruise control unavailable"));
    }

    public string FormatNavigation(NavigationTelemetry? navigation)
    {
        var distance = text.Field("Reststrecke", "Remaining distance", values.Distance(navigation?.RemainingDistanceMetres));
        var time = text.Field("Restzeit", "Remaining time", values.Duration(navigation?.RemainingTimeSeconds));
        // Zero is not evidence of an unrestricted road; the SDK provides no such guarantee.
        var limit = text.Field("Tempolimit", "Speed limit", PositiveSpeed(navigation?.SpeedLimitMetresPerSecond));
        return QueryText.Join(distance, time, limit);
    }

    internal string? FormatCruiseControl(double? metresPerSecond)
    {
        // The SCS cruise-control channel uses zero to mean disabled.
        if (metresPerSecond == 0) return Word("Tempomat aus", "Cruise control off");
        var speed = PositiveSpeed(metresPerSecond);
        return speed is null
            ? null
            : Word("Tempomat aktiv, ", "Cruise control active, ") + speed;
    }

    private string? PositiveSpeed(double? metresPerSecond) => metresPerSecond is > 0
        ? values.Speed(metresPerSecond) : null;

    private string Word(string german, string english) => language == OutputLanguage.English ? english : german;
}
