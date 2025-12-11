namespace HaulCue.Core;

public sealed class FuelDistanceFormatter
{
    private readonly QueryText text;
    private readonly TelemetryValueFormatter values;

    public FuelDistanceFormatter(OutputLanguage language, UnitSystem units, bool omitUnavailable = false)
    {
        values = new TelemetryValueFormatter(language, units);
        text = new QueryText(language, omitUnavailable);
    }

    public string FormatFuel(FuelTelemetry? fuel)
    {
        return QueryText.Join(
            text.Field("Kraftstoff", "Fuel", values.Percent(FuelLevelAnalysis.Ratio(fuel))),
            text.Field("Vorhandene Menge", "Amount remaining", values.Volume(fuel?.AmountLitres)),
            text.Field("Tankkapazität", "Tank capacity", values.Volume(FuelLevelAnalysis.Capacity(fuel))),
            text.Field("Geschätzte Reichweite", "Estimated range", values.Distance(fuel?.EstimatedRangeMetres)));
    }

    public string FormatDistance(double? truckOdometerMetres, double sessionDistanceMetres) => QueryText.Join(
        text.Field("LKW-Kilometerstand", "Truck odometer", values.Distance(truckOdometerMetres)),
        text.Field("Strecke dieser Sitzung", "Distance this session", values.Distance(sessionDistanceMetres)));
}
