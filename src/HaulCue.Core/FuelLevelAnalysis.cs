namespace HaulCue.Core;

public static class FuelLevelAnalysis
{
    public static double? Capacity(FuelTelemetry? fuel) => fuel?.CapacityLitres is > 0
        && double.IsFinite(fuel.CapacityLitres.Value) ? fuel.CapacityLitres : null;

    public static double? Ratio(FuelTelemetry? fuel)
    {
        var capacity = Capacity(fuel);
        return capacity is > 0 && fuel?.AmountLitres is >= 0 && fuel.AmountLitres <= capacity
            ? fuel.AmountLitres / capacity : null;
    }
}
