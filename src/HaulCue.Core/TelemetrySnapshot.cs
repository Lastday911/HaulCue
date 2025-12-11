namespace HaulCue.Core;

public enum TelemetryStatus
{
    Live,
    Stale,
    Paused,
    Disconnected,
    Incompatible,
    Failed,
}

public sealed record TelemetrySnapshot(
    TelemetryStatus Status,
    long Revision,
    double? SpeedMetresPerSecond,
    double? TruckOdometerMetres = null,
    double SessionDistanceMetres = 0,
    long? GameTimeMinutes = null,
    DrivingTelemetry? Driving = null,
    FuelTelemetry? Fuel = null,
    NavigationTelemetry? Navigation = null,
    JobTelemetry? Job = null,
    TruckWearTelemetry? Wear = null,
    VehicleTelemetry? Vehicle = null,
    TruckIdentityTelemetry? TruckIdentity = null,
    IReadOnlyList<TrailerTelemetry>? Trailers = null,
    WorldPlacementTelemetry? World = null,
    int? MinutesUntilRest = null);
