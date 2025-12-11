namespace HaulCue.Core;

public sealed class JobFormatter
{
    private readonly OutputLanguage language;
    private readonly TelemetryValueFormatter values;
    private readonly QueryText text;
    private readonly bool omitUnavailable;

    public JobFormatter(OutputLanguage language, UnitSystem units, bool omitUnavailable = false)
    {
        values = new TelemetryValueFormatter(language, units);
        this.language = language;
        this.omitUnavailable = omitUnavailable;
        text = new QueryText(language, omitUnavailable);
    }

    public string Format(JobTelemetry? job, long? gameTimeMinutes)
    {
        if (job?.IsActive is null) return omitUnavailable ? "" : Word("Auftragsdaten nicht verfügbar.", "Job data unavailable.");
        if (!job.IsActive.Value) return Word("Kein aktiver Auftrag.", "No active job.");
        return QueryText.Join(
            Word("Auftrag aktiv.", "Active job."),
            text.Field("Fracht", "Cargo", values.Text(job.CargoName)),
            text.Field("Frachtmasse", "Cargo mass", values.Mass(job.CargoMassKilograms)),
            text.Field("Ausgangsstadt", "Source city", values.Text(job.SourceCity)),
            text.Field("Ausgangsfirma", "Source company", values.Text(job.SourceCompany)),
            text.Field("Zielstadt", "Destination city", values.Text(job.DestinationCity)),
            text.Field("Zielfirma", "Destination company", values.Text(job.DestinationCompany)),
            text.Field("Erwartetes Entgelt", "Expected income", values.Income(job.Income)),
            FormatDeadline(job, gameTimeMinutes),
            text.Field("Geplante Auftragsstrecke", "Planned job distance", values.Distance(job.PlannedDistanceMetres)));
    }

    private string FormatDeadline(JobTelemetry job, long? gameTimeMinutes)
    {
        decimal? minutes = job.RemainingDeliveryTimeMinutes;
        if (minutes is null && job.DeliveryGameTimeMinutes is >= 0 && gameTimeMinutes is >= 0)
            minutes = (decimal)job.DeliveryGameTimeMinutes.Value - gameTimeMinutes.Value;
        if (minutes is null) return omitUnavailable ? "" : Word("Lieferfrist nicht verfügbar.", "Delivery deadline unavailable.");
        if (minutes == 0) return Word("Lieferfrist jetzt.", "Delivery deadline now.");
        var duration = values.Duration((double)Math.Abs(minutes.Value) * 60);
        return minutes > 0
            ? Word("Lieferfrist in ", "Delivery deadline in ") + duration + "."
            : Word("Lieferfrist seit ", "Delivery deadline overdue by ") + duration + Word(" überschritten.", ".");
    }

    private string Word(string german, string english) => language == OutputLanguage.English ? english : german;
}
