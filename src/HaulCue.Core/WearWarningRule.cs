using System.Globalization;

namespace HaulCue.Core;

public sealed class WearWarningRule : ITelemetryRule
{
    private readonly OutputLanguage language;

    public WearWarningRule(OutputLanguage language)
    {
        if (!Enum.IsDefined(language)) throw new ArgumentOutOfRangeException(nameof(language));
        this.language = language;
    }

    public IReadOnlyList<RuleSignal> Evaluate(TelemetrySnapshot snapshot)
    {
        List<RuleSignal> signals = [];
        var truckKey = "truck/" + WarningIdentity.Truck(snapshot.TruckIdentity);
        foreach (var (component, ratio) in TruckWearAnalysis.Components(snapshot.Wear))
            Add(signals, truckKey + component, Word("LKW-Verschleiß, ", "Truck wear, ")
                + WearTrailerFormatter.ComponentName(component, language), ratio);

        foreach (var group in (snapshot.Trailers ?? []).GroupBy(trailer => trailer.Index).OrderBy(group => group.Key))
        {
            // An ambiguous index is not safe evidence for any named trailer.
            if (group.Key is < 0 or >= 10 || group.Count() != 1) continue;
            var trailer = group.Single();
            var key = "trailer/" + trailer.Index.ToString(CultureInfo.InvariantCulture) + "/"
                + WarningIdentity.Text(trailer.Id) + WarningIdentity.Text(trailer.LicensePlate);
            var label = Word("Anhänger ", "Trailer ") + (trailer.Index + 1).ToString(CultureInfo.InvariantCulture) + ", ";
            Add(signals, key + "body", label + Word("Aufbauverschleiß", "Body wear"), trailer.BodyWearRatio);
            Add(signals, key + "chassis", label + Word("Fahrgestellverschleiß", "Chassis wear"), trailer.ChassisWearRatio);
            Add(signals, key + "wheels", label + Word("Radverschleiß", "Wheel wear"), trailer.WheelsWearRatio);
            Add(signals, key + "cargo/" + WarningIdentity.Job(snapshot.Job) + WarningIdentity.Text(trailer.CargoAccessoryId),
                label + Word("Frachtschaden", "Cargo damage"), trailer.CargoDamageRatio);
        }

        if (snapshot.Job is { IsActive: true } job)
        {
            Add(signals, "job/" + WarningIdentity.Job(job), Word("Frachtschaden des Auftrags", "Job cargo damage"), job.CargoDamageRatio);
        }
        return signals;
    }

    private void Add(List<RuleSignal> signals, string key, string label, double? ratio)
    {
        var valid = ratio is >= 0 and <= 1;
        foreach (var threshold in WarningThresholds.WearPercent)
        {
            var number = threshold.ToString(CultureInfo.InvariantCulture);
            var prefix = threshold == 50 ? Word("Kritisch: ", "Critical: ") : Word("Warnung: ", "Warning: ");
            var text = prefix + label + Word(", Schwelle ", ", ") + number
                + Word(" Prozent erreicht.", " percent threshold reached.");
            signals.Add(new(key + "/" + number, valid ? ratio >= threshold / 100d : null,
                valid && ratio <= (threshold - 1) / 100d,
                new(threshold == 50 ? MessagePriority.Critical : MessagePriority.Automatic, text)));
        }
    }

    private string Word(string german, string english) => language == OutputLanguage.English ? english : german;
}

internal static class WarningIdentity
{
    internal static string Truck(TruckIdentityTelemetry? truck) => Text(truck?.Id) + Text(truck?.LicensePlate);
    internal static string Job(JobTelemetry? job) => (job?.IsActive switch { true => "active/", false => "inactive/", null => "unknown/" })
        + Text(job?.CargoName) + Text(job?.SourceCity) + Text(job?.SourceCompany)
        + Text(job?.DestinationCity) + Text(job?.DestinationCompany)
        + Text(job?.DeliveryGameTimeMinutes is { } deadline ? new(deadline.ToString(CultureInfo.InvariantCulture)) : null);
    // Length prefixes avoid collisions when game text itself contains separators.
    // Changed/unknown identities establish new signal keys, never inferred events.
    internal static string Text(TelemetryText? value) => value is null || value.IsTruncated ? "-:"
        : value.Value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value.Value;
}
