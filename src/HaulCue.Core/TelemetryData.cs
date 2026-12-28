namespace HaulCue.Core;

public sealed record TelemetryText(string Value, bool IsTruncated = false);

public sealed record DrivingTelemetry(
    double? EngineRpm = null,
    double? EngineRpmMaximum = null,
    double? CruiseSpeedMetresPerSecond = null,
    int? SelectedGear = null,
    int? DisplayedGear = null,
    double? SteeringInput = null,
    double? ThrottleInput = null,
    double? BrakeInput = null,
    double? ClutchInput = null,
    double? LongitudinalAccelerationMetresPerSecondSquared = null);

public sealed record FuelTelemetry(
    double? AmountLitres = null,
    double? CapacityLitres = null,
    double? AverageConsumptionLitresPerMetre = null,
    double? EstimatedRangeMetres = null,
    double? AdBlueAmountLitres = null,
    double? AdBlueCapacityLitres = null);

/// <summary>
/// Truck position in SCS world coordinates: X points east, Y up and Z south, in
/// map metres. Heading is in turns, counter-clockwise seen from above: 0 is
/// north, 0.25 west, 0.5 south and 0.75 east.
/// </summary>
public sealed record WorldPlacementTelemetry(double X, double Y, double Z, double HeadingTurns);

public sealed record NavigationTelemetry(
    double? RemainingDistanceMetres = null,
    double? RemainingTimeSeconds = null,
    double? SpeedLimitMetresPerSecond = null,
    double? PlannedDistanceMetres = null);

public sealed record JobTelemetry(
    bool? IsActive,
    ulong? Income = null,
    double? PlannedDistanceMetres = null,
    double? CargoMassKilograms = null,
    double? CargoDamageRatio = null,
    long? DeliveryGameTimeMinutes = null,
    long? RemainingDeliveryTimeMinutes = null,
    TelemetryText? CargoName = null,
    TelemetryText? SourceCity = null,
    TelemetryText? SourceCompany = null,
    TelemetryText? DestinationCity = null,
    TelemetryText? DestinationCompany = null);

public sealed record TruckWearTelemetry(
    double? EngineRatio = null,
    double? TransmissionRatio = null,
    double? CabinRatio = null,
    double? ChassisRatio = null,
    double? WheelsRatio = null);

[Flags]
public enum VehicleState : ulong
{
    None = 0,
    EngineEnabled = 1UL << 0,
    ElectricEnabled = 1UL << 1,
    CruiseControlActive = 1UL << 2,
    ParkingBrake = 1UL << 3,
    MotorBrake = 1UL << 4,
    RetarderActive = 1UL << 5,
    WipersActive = 1UL << 6,
    ParkingLights = 1UL << 7,
    LowBeam = 1UL << 8,
    HighBeam = 1UL << 9,
    Beacon = 1UL << 10,
    BrakeLights = 1UL << 11,
    ReverseLights = 1UL << 12,
    LeftBlinker = 1UL << 13,
    RightBlinker = 1UL << 14,
    HazardWarning = 1UL << 15,
    DifferentialLock = 1UL << 16,
    LiftAxle = 1UL << 17,
    TrailerAttached = 1UL << 18,
}

public sealed record VehicleTelemetry(
    VehicleState? State = null,
    int? WiperLevel = null,
    int? RetarderLevel = null,
    double? BrakeAirPressurePascals = null,
    double? OilPressurePascals = null,
    double? OilTemperatureCelsius = null,
    double? WaterTemperatureCelsius = null,
    double? BatteryVoltage = null);

public sealed record TruckIdentityTelemetry(
    TelemetryText? Id = null,
    TelemetryText? Make = null,
    TelemetryText? Model = null,
    TelemetryText? LicensePlate = null);

public sealed record TrailerTelemetry(
    int Index,
    bool? IsAttached = null,
    double? BodyWearRatio = null,
    double? ChassisWearRatio = null,
    double? WheelsWearRatio = null,
    double? CargoDamageRatio = null,
    TelemetryText? Id = null,
    TelemetryText? Brand = null,
    TelemetryText? Model = null,
    TelemetryText? LicensePlate = null,
    TelemetryText? LicenseCountry = null,
    TelemetryText? CargoAccessoryId = null);

public enum GameplayEventType
{
    JobStarted,
    JobDelivered,
    JobCancelled,
    JobFailed,
    TrailerConnected,
    TrailerDisconnected,
}

public sealed record GameplayTelemetryEvent(
    ulong Id,
    GameplayEventType Type,
    ulong MonotonicTimestampNanoseconds,
    long? GameTimeMinutes = null,
    long? Integer0 = null,
    long? Integer1 = null,
    double? Real0 = null,
    double? Real1 = null,
    int? TrailerIndex = null,
    uint? ReasonCode = null,
    TelemetryText? Text = null);
