using System.Globalization;

namespace HaulCue.Core;

public sealed class FuelWarningRule : ITelemetryRule
{
    private readonly OutputLanguage language;

    public FuelWarningRule(OutputLanguage language)
    {
        if (!Enum.IsDefined(language)) throw new ArgumentOutOfRangeException(nameof(language));
        this.language = language;
    }

    public IReadOnlyList<RuleSignal> Evaluate(TelemetrySnapshot snapshot)
    {
        var ratio = FuelLevelAnalysis.Ratio(snapshot.Fuel);
        var identity = WarningIdentity.Truck(snapshot.TruckIdentity)
            + FuelLevelAnalysis.Capacity(snapshot.Fuel)?.ToString("R", CultureInfo.InvariantCulture) + "/";
        return WarningThresholds.FuelPercent.Select(threshold => new RuleSignal(
            identity + threshold.ToString(CultureInfo.InvariantCulture),
            ratio is { } valid ? valid <= threshold / 100d : null,
            ratio >= (threshold + 3) / 100d,
            Message(threshold))).ToArray();
    }

    private Announcement Message(int threshold)
    {
        var prefix = language == OutputLanguage.English
            ? threshold == 5 ? "Critical fuel: at or below " : "Fuel warning: at or below "
            : threshold == 5 ? "Kritischer Kraftstoff: höchstens " : "Kraftstoffwarnung: höchstens ";
        return new(threshold == 5 ? MessagePriority.Critical : MessagePriority.Automatic,
            prefix + threshold.ToString(CultureInfo.InvariantCulture)
            + (language == OutputLanguage.English ? " percent." : " Prozent."));
    }
}
