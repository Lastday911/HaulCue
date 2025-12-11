namespace HaulCue.Core;

public sealed class StatusFormatter
{
    private readonly OutputLanguage language;
    private readonly UnitSystem units;
    private readonly TelemetryValueFormatter values;
    private readonly QueryText text;
    private readonly DrivingNavigationFormatter driving;
    private readonly WearTrailerFormatter wear;

    public StatusFormatter(OutputLanguage language, UnitSystem units)
    {
        this.language = language;
        this.units = units;
        values = new TelemetryValueFormatter(language, units);
        text = new QueryText(language, omitUnavailable: true);
        driving = new DrivingNavigationFormatter(language, units, omitUnavailable: true);
        wear = new WearTrailerFormatter(language, units, omitUnavailable: true);
    }

    public string FormatShort(TelemetrySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var cruise = snapshot.Driving?.CruiseSpeedMetresPerSecond is > 0
            ? driving.FormatCruiseControl(snapshot.Driving.CruiseSpeedMetresPerSecond) : null;
        var result = QueryText.Join(
            QueryText.Sentence(values.Speed(snapshot.SpeedMetresPerSecond)),
            QueryText.Sentence(values.Gear(snapshot.Driving?.DisplayedGear ?? snapshot.Driving?.SelectedGear)),
            QueryText.Sentence(cruise),
            text.Field("Kraftstoff", "Fuel", values.Percent(FuelLevelAnalysis.Ratio(snapshot.Fuel))),
            text.Field("Reststrecke", "Remaining distance", values.Distance(snapshot.Navigation?.RemainingDistanceMetres)),
            text.Field("Restzeit", "Remaining time", values.Duration(snapshot.Navigation?.RemainingTimeSeconds)),
            wear.FormatHighestCriticalTruck(snapshot.Wear),
            wear.FormatCriticalTrailers(snapshot.Trailers, snapshot.Job));
        return result.Length > 0 ? result : text.Word("Keine Statuswerte verfügbar.", "No status values available.");
    }

    public string FormatFull(TelemetrySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var fuelDistance = new FuelDistanceFormatter(language, units, omitUnavailable: true);
        // Connection/pause, driving, fuel, odometers, navigation, job, truck wear,
        // trailers/cargo, vehicle states. CommandHandler owns the single pause prefix.
        return QueryText.Join(
            text.Word("Telemetrie verbunden.", "Telemetry connected."),
            driving.FormatDriving(snapshot.SpeedMetresPerSecond, snapshot.Driving),
            fuelDistance.FormatFuel(snapshot.Fuel),
            fuelDistance.FormatDistance(snapshot.TruckOdometerMetres, snapshot.SessionDistanceMetres),
            driving.FormatNavigation(snapshot.Navigation),
            new JobFormatter(language, units, omitUnavailable: true).Format(snapshot.Job, snapshot.GameTimeMinutes),
            wear.FormatTruck(snapshot.Wear),
            wear.FormatTrailers(snapshot.Trailers, snapshot.Job),
            new VehicleStateFormatter(language, omitUnavailable: true).Format(snapshot.Vehicle));
    }
}
