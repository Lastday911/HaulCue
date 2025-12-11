namespace HaulCue.Core;

public enum TruckWearComponent
{
    Engine,
    Transmission,
    Cabin,
    Chassis,
    Wheels,
}

public sealed record TruckWearReading(TruckWearComponent Component, double Ratio);

public static class TruckWearAnalysis
{
    public static TruckWearReading? GetHighest(TruckWearTelemetry? wear)
    {
        TruckWearReading? highest = null;
        // Strictly greater preserves the documented component order on ties.
        foreach (var (component, ratio) in Components(wear))
        {
            if (ratio is >= 0 and <= 1 && (highest is null || ratio > highest.Ratio))
                highest = new TruckWearReading(component, ratio.Value);
        }
        return highest;
    }

    internal static (TruckWearComponent Component, double? Ratio)[] Components(TruckWearTelemetry? wear) =>
    [
        (TruckWearComponent.Engine, wear?.EngineRatio),
        (TruckWearComponent.Transmission, wear?.TransmissionRatio),
        (TruckWearComponent.Cabin, wear?.CabinRatio),
        (TruckWearComponent.Chassis, wear?.ChassisRatio),
        (TruckWearComponent.Wheels, wear?.WheelsRatio),
    ];
}
