using System.Globalization;

namespace HaulCue.Core;

public sealed class WearTrailerFormatter
{
    private readonly OutputLanguage language;
    private readonly TelemetryValueFormatter values;
    private readonly bool omitUnavailable;

    public WearTrailerFormatter(OutputLanguage language, UnitSystem units, bool omitUnavailable = false)
    {
        values = new TelemetryValueFormatter(language, units);
        this.language = language;
        this.omitUnavailable = omitUnavailable;
    }

    public string FormatTruck(TruckWearTelemetry? wear) => QueryText.Section(Word("LKW-Verschleiß.", "Truck wear."),
        QueryText.Join(TruckWearAnalysis.Components(wear).Select(reading =>
            Field(ComponentName(reading.Component, language), values.Percent(reading.Ratio))).ToArray()));

    internal string FormatHighestCriticalTruck(TruckWearTelemetry? wear) => TruckWearAnalysis.GetHighest(wear) is { Ratio: >= .5 } highest
        ? Word("Höchster LKW-Verschleiß: ", "Highest truck wear: ") + ComponentName(highest.Component, language)
            + ", " + values.Percent(highest.Ratio) + "." : "";

    public string FormatTrailers(IReadOnlyList<TrailerTelemetry>? trailers, JobTelemetry? job) =>
        FormatTrailers(trailers, job, criticalOnly: false);

    internal string FormatCriticalTrailers(IReadOnlyList<TrailerTelemetry>? trailers, JobTelemetry? job) =>
        FormatTrailers(trailers, job, criticalOnly: true);

    private string FormatTrailers(IReadOnlyList<TrailerTelemetry>? trailers, JobTelemetry? job, bool criticalOnly)
    {
        var trailerText = trailers switch
        {
            null => omitUnavailable || criticalOnly ? "" : Word("Anhängerdaten nicht verfügbar.", "Trailer data unavailable."),
            { Count: 0 } => criticalOnly ? "" : Word("Keine Anhänger gemeldet.", "No trailers reported."),
            _ => QueryText.Join(trailers.OrderBy(trailer => trailer.Index).Select(trailer => FormatTrailer(trailer, criticalOnly)).ToArray()),
        };
        var jobDamage = job?.IsActive == true ? job.CargoDamageRatio : null;
        return QueryText.Join(trailerText, Field(Word("Frachtschaden des Auftrags", "Job cargo damage"),
            values.Percent(jobDamage), criticalOnly && jobDamage is not (>= .5 and <= 1)));
    }

    private string FormatTrailer(TrailerTelemetry trailer, bool criticalOnly)
    {
        string WearField(string german, string english, double? ratio) => Field(Word(german, english),
            values.Percent(ratio), criticalOnly && ratio is not (>= .5 and <= 1));
        var content = QueryText.Join(
        criticalOnly ? "" : trailer.IsAttached switch
        {
            true => Word("Verbunden.", "Attached."),
            false => Word("Nicht verbunden.", "Not attached."),
            null => omitUnavailable ? "" : Word("Verbindung nicht verfügbar.", "Attachment unavailable."),
        },
        WearField("Aufbauverschleiß", "Body wear", trailer.BodyWearRatio),
        WearField("Fahrgestellverschleiß", "Chassis wear", trailer.ChassisWearRatio),
        WearField("Radverschleiß", "Wheel wear", trailer.WheelsWearRatio),
        WearField("Frachtschaden", "Cargo damage", trailer.CargoDamageRatio));
        return QueryText.Section(Word("Anhänger ", "Trailer ") + (trailer.Index + 1).ToString(CultureInfo.InvariantCulture) + ".", content);
    }

    internal static string ComponentName(TruckWearComponent component, OutputLanguage language)
    {
        string Word(string german, string english) => language == OutputLanguage.English ? english : german;
        return component switch
        {
            TruckWearComponent.Engine => Word("Motor", "Engine"),
            TruckWearComponent.Transmission => Word("Getriebe", "Transmission"),
            TruckWearComponent.Cabin => Word("Kabine", "Cabin"),
            TruckWearComponent.Chassis => Word("Fahrgestell", "Chassis"),
            TruckWearComponent.Wheels => Word("Räder", "Wheels"),
            _ => throw new ArgumentOutOfRangeException(nameof(component)),
        };
    }

    private string Field(string label, string? value, bool skip = false) => skip || (value is null && omitUnavailable)
        ? "" : label + " " + (value ?? Word("nicht verfügbar", "unavailable")) + ".";
    private string Word(string german, string english) => language == OutputLanguage.English ? english : german;
}
