namespace HaulCue.Telemetry.Protocol;

/// <summary>
/// Byte offsets and fixed capacities for the HaulCue shared-memory protocol 1.1.
/// The normative field semantics are documented in docs/protocol/telemetry-v1.md.
/// </summary>
public static class TelemetryProtocolV1
{
    public const string MappingName = @"Local\HaulCue.Telemetry.v1";
    public const ulong MagicLittleEndian = 0x0045_5543_4C55_4148;
    public const ushort MajorVersion = 1;
    public const ushort MinorVersion = 1;

    public const int HeaderOffset = 0;
    public const int HeaderSize = 256;
    public const int HeaderMagicOffset = 0;
    public const int HeaderMajorOffset = 8;
    public const int HeaderMinorOffset = 10;
    public const int HeaderSizeOffset = 12;
    public const int HeaderFrameSizeOffset = 16;
    public const int HeaderSnapshotOffsetOffset = 20;
    public const int HeaderSnapshotSizeOffset = 24;
    public const int HeaderEventRingOffsetOffset = 28;
    public const int HeaderEventRecordSizeOffset = 32;
    public const int HeaderEventCapacityOffset = 36;
    public const int HeaderSequenceOffset = 40;
    public const int HeaderWriterSessionIdOffset = 48;
    public const int HeaderMonotonicTimestampOffset = 56;
    public const int HeaderNewestEventIdOffset = 64;
    public const int HeaderOldestEventIdOffset = 72;
    public const int HeaderPublishedEventCountOffset = 80;
    public const int HeaderEventOverflowCountOffset = 88;
    public const int HeaderWriterErrorCountOffset = 96;
    public const int HeaderSdkVersionMismatchCountOffset = 104;
    public const int HeaderUnsupportedGameCountOffset = 112;
    public const int HeaderDroppedCallbackCountOffset = 120;
    public const int HeaderWriterStateOffset = 128;
    public const int HeaderSnapshotValidityLowOffset = 136;
    public const int HeaderSnapshotValidityHighOffset = 144;
    public const int HeaderReservedOffset = 152;

    public const int SnapshotOffset = HeaderOffset + HeaderSize;
    public const int SnapshotSize = 8_192;
    public const int SnapshotPrefixOffset = 0;
    public const int SnapshotPrefixSize = 128;
    public const int SnapshotDrivingOffset = 128;
    public const int SnapshotDrivingSize = 128;
    public const int SnapshotFuelOffset = 256;
    public const int SnapshotFuelSize = 64;
    public const int SnapshotNavigationOffset = 320;
    public const int SnapshotNavigationSize = 64;
    public const int SnapshotJobOffset = 384;
    public const int SnapshotJobSize = 128;
    public const int SnapshotWearOffset = 512;
    public const int SnapshotWearSize = 64;
    public const int SnapshotVehicleIndicatorsOffset = 576;
    public const int SnapshotVehicleIndicatorsSize = 128;
    public const int SnapshotOdometerOffset = 704;
    public const int SnapshotOdometerSize = 64;
    public const int SnapshotTruckIdOffset = 768;
    public const int SnapshotTruckMakeOffset = 900;
    public const int SnapshotTruckModelOffset = 1_032;
    public const int SnapshotTruckLicensePlateOffset = 1_164;
    public const int SnapshotCargoNameOffset = 1_296;
    public const int SnapshotSourceCityOffset = 1_428;
    public const int SnapshotSourceCompanyOffset = 1_560;
    public const int SnapshotDestinationCityOffset = 1_692;
    public const int SnapshotDestinationCompanyOffset = 1_824;

    public const int SnapshotStructureSizeOffset = 0;
    public const int SnapshotGameIdOffset = 4;
    public const int SnapshotGameTelemetryMajorOffset = 6;
    public const int SnapshotGameTelemetryMinorOffset = 8;
    public const int SnapshotTrailerCountOffset = 12;
    public const int SnapshotGameTimeOffset = 16;
    public const int SnapshotSimulationTimeOffset = 24;
    public const int SnapshotReserved1Offset = 32;
    public const int SnapshotStateLowOffset = 48;
    public const int SnapshotStateHighOffset = 56;
    public const int SnapshotProfileSessionIdOffset = 64;

    public const int DrivingSpeedOffset = 0;
    public const int DrivingEngineRpmOffset = 8;
    public const int DrivingEngineRpmMaxOffset = 16;
    public const int DrivingCruiseSpeedOffset = 24;
    public const int DrivingSelectedGearOffset = 32;
    public const int DrivingDisplayedGearOffset = 36;
    public const int DrivingSteeringInputOffset = 40;
    public const int DrivingThrottleInputOffset = 48;
    public const int DrivingBrakeInputOffset = 56;
    public const int DrivingClutchInputOffset = 64;
    public const int DrivingLongitudinalAccelerationOffset = 72;

    public const int FuelAmountOffset = 0;
    public const int FuelCapacityOffset = 8;
    public const int FuelAverageConsumptionOffset = 16;
    public const int FuelEstimatedRangeOffset = 24;
    public const int FuelAdBlueAmountOffset = 32;
    public const int FuelAdBlueCapacityOffset = 40;

    public const int NavigationRemainingDistanceOffset = 0;
    public const int NavigationRemainingTimeOffset = 8;
    public const int NavigationSpeedLimitOffset = 16;
    public const int NavigationPlannedDistanceOffset = 24;

    public const int JobIncomeOffset = 0;
    public const int JobPlannedDistanceOffset = 8;
    public const int JobCargoMassOffset = 16;
    public const int JobCargoDamageOffset = 24;
    public const int JobReservedStartGameTimeOffset = 32;
    public const int JobDeliveryGameTimeOffset = 40;
    public const int JobRemainingDeliveryTimeOffset = 48;
    public const int JobReservedFlagsOffset = 56;

    public const int WearEngineOffset = 0;
    public const int WearTransmissionOffset = 8;
    public const int WearCabinOffset = 16;
    public const int WearChassisOffset = 24;
    public const int WearWheelsOffset = 32;

    public const int VehicleReservedFlags0Offset = 0;
    public const int VehicleReservedFlags1Offset = 8;
    public const int VehicleWiperLevelOffset = 16;
    public const int VehicleRetarderLevelOffset = 20;
    public const int VehicleBrakeAirPressurePascalsOffset = 24;
    public const int VehicleOilPressurePascalsOffset = 32;
    public const int VehicleOilTemperatureOffset = 40;
    public const int VehicleWaterTemperatureOffset = 48;
    public const int VehicleBatteryVoltageOffset = 56;
    public const int OdometerTruckMetresOffset = 0;

    // Added by minor version 1 in the formerly reserved snapshot tail.
    public const int SnapshotWorldOffset = 7_168;
    public const int SnapshotWorldSize = 64;
    public const int WorldPositionXOffset = 0;
    public const int WorldPositionYOffset = 8;
    public const int WorldPositionZOffset = 16;
    public const int WorldHeadingOffset = 24;
    public const int WorldPitchOffset = 28;
    public const int WorldRollOffset = 32;
    public const int WorldRestStopMinutesOffset = 36;
    public const int WorldReservedOffset = 40;

    public const int EventRingOffset = SnapshotOffset + SnapshotSize;
    public const int EventRecordSize = 256;
    public const int EventCapacity = 64;
    public const int FrameSize = EventRingOffset + (EventRecordSize * EventCapacity);
    public const int MaximumCompatibleFrameSize = 1_048_576;
    public const int MinimumIdentityPrefixSize = 40;
    public const int MinimumCompatibleHeaderSize = HeaderSize;
    public const int MinimumCompatibleSnapshotSize = SnapshotSize;
    public const int MinimumCompatibleEventRecordSize = EventRecordSize;

    public const int SequenceOffset = HeaderOffset + HeaderSequenceOffset;
    public const int SnapshotValidityLowOffset = HeaderOffset + HeaderSnapshotValidityLowOffset;
    public const int SnapshotValidityHighOffset = HeaderOffset + HeaderSnapshotValidityHighOffset;

    public const int SnapshotTrailerArrayOffset = 2_048;
    public const int MappingTrailerArrayOffset = SnapshotOffset + SnapshotTrailerArrayOffset;
    public const int TrailerRecordSize = 512;
    public const int TrailerCapacity = 10;
    public const int SnapshotTrailerArrayEnd = SnapshotTrailerArrayOffset + (TrailerRecordSize * TrailerCapacity);
    public const int TrailerStructureSizeOffset = 0;
    public const int TrailerIndexOffset = 4;
    public const int TrailerValidityOffset = 8;
    public const int TrailerStateOffset = 16;
    public const int TrailerReservedWheelCountOffset = 24;
    public const int TrailerBodyWearOffset = 32;
    public const int TrailerChassisWearOffset = 40;
    public const int TrailerWheelsWearOffset = 48;
    public const int TrailerCargoDamageOffset = 56;
    public const int TrailerIdOffset = 96;
    public const int TrailerBrandOffset = 164;
    public const int TrailerModelOffset = 232;
    public const int TrailerLicensePlateOffset = 300;
    public const int TrailerLicenseCountryOffset = 368;
    public const int TrailerCargoAccessoryIdOffset = 436;

    public const int EventStructureSizeOffset = 0;
    public const int EventTypeOffset = 4;
    public const int EventFlagsOffset = 6;
    public const int EventIdOffset = 8;
    public const int EventMonotonicTimestampOffset = 16;
    public const int EventGameTimeOffset = 24;
    public const int EventValidityOffset = 32;
    public const int EventInteger0Offset = 40;
    public const int EventInteger1Offset = 48;
    public const int EventReal0Offset = 56;
    public const int EventReal1Offset = 64;
    public const int EventTrailerIndexOffset = 72;
    public const int EventReasonCodeOffset = 76;
    public const int EventTextOffset = 80;

    public const int Utf8LengthOffset = 0;
    public const int Utf8FlagsOffset = 2;
    public const int Utf8BytesOffset = 4;
    public const int Utf8LongCapacity = 128;
    public const int Utf8LongSize = Utf8BytesOffset + Utf8LongCapacity;
    public const int Utf8ShortCapacity = 64;
    public const int Utf8ShortSize = Utf8BytesOffset + Utf8ShortCapacity;
}

[Flags]
public enum Utf8FieldFlags : ushort
{
    None = 0,
    Valid = 1 << 0,
    Truncated = 1 << 1,
}

public enum TelemetryGameId : ushort
{
    Unknown = 0,
    EuroTruckSimulator2 = 1,
}

[Flags]
public enum TelemetryWriterState : ulong
{
    None = 0,
    Initialized = 1UL << 0,
    Live = 1UL << 1,
    Paused = 1UL << 2,
    ShuttingDown = 1UL << 3,
    SdkVersionIncompatible = 1UL << 4,
    UnsupportedGame = 1UL << 5,
}

public enum TelemetryEventType : ushort
{
    None = 0,
    JobStarted = 1,
    JobDelivered = 2,
    JobCancelled = 3,
    JobFailed = 4,
    TrailerConnected = 5,
    TrailerDisconnected = 6,
}

[Flags]
public enum SnapshotValidity : ulong
{
    None = 0,
    GameIdentity = 1UL << 0,
    GameTime = 1UL << 1,
    Speed = 1UL << 2,
    EngineRpm = 1UL << 3,
    Gear = 1UL << 4,
    CruiseControl = 1UL << 5,
    DrivingInputs = 1UL << 6,
    Acceleration = 1UL << 7,
    FuelAmount = 1UL << 8,
    FuelCapacity = 1UL << 9,
    FuelConsumption = 1UL << 10,
    FuelRange = 1UL << 11,
    AdBlue = 1UL << 12,
    NavigationDistance = 1UL << 13,
    NavigationTime = 1UL << 14,
    NavigationSpeedLimit = 1UL << 15,
    JobIdentity = 1UL << 16,
    JobSchedule = 1UL << 17,
    JobEconomics = 1UL << 18,
    Cargo = 1UL << 19,
    WearEngine = 1UL << 20,
    WearTransmission = 1UL << 21,
    WearCabin = 1UL << 22,
    WearChassis = 1UL << 23,
    WearWheels = 1UL << 24,
    StateFlags = 1UL << 25,
    VehicleIndicators = 1UL << 26,
    TruckOdometer = 1UL << 27,
    TruckIdentity = 1UL << 28,
    ProfileSession = 1UL << 29,
    TrailerList = 1UL << 30,
    WorldPlacement = 1UL << 31,
    RestStop = 1UL << 32,
}

[Flags]
public enum SnapshotState : ulong
{
    None = 0,
    GamePaused = 1UL << 0,
    JobActive = 1UL << 1,
    EngineEnabled = 1UL << 2,
    ElectricEnabled = 1UL << 3,
    CruiseControlActive = 1UL << 4,
    ParkingBrake = 1UL << 5,
    MotorBrake = 1UL << 6,
    RetarderActive = 1UL << 7,
    WipersActive = 1UL << 8,
    LightParking = 1UL << 9,
    LightLowBeam = 1UL << 10,
    LightHighBeam = 1UL << 11,
    LightBeacon = 1UL << 12,
    LightBrake = 1UL << 13,
    LightReverse = 1UL << 14,
    BlinkerLeft = 1UL << 15,
    BlinkerRight = 1UL << 16,
    HazardWarning = 1UL << 17,
    DifferentialLock = 1UL << 18,
    LiftAxle = 1UL << 19,
    TrailerAttached = 1UL << 20,
}

[Flags]
public enum TrailerValidity : ulong
{
    None = 0,
    Present = 1UL << 0,
    AttachmentState = 1UL << 1,
    WearBody = 1UL << 2,
    WearChassis = 1UL << 3,
    WearWheels = 1UL << 4,
    CargoDamage = 1UL << 5,
    Identity = 1UL << 6,
    Brand = 1UL << 7,
    Model = 1UL << 8,
    LicensePlate = 1UL << 9,
    LicenseCountry = 1UL << 10,
    CargoAccessory = 1UL << 11,
}

[Flags]
public enum TrailerState : ulong
{
    None = 0,
    Attached = 1UL << 0,
}

[Flags]
public enum EventValidity : ulong
{
    None = 0,
    GameTime = 1UL << 0,
    Integer0 = 1UL << 1,
    Integer1 = 1UL << 2,
    Real0 = 1UL << 3,
    Real1 = 1UL << 4,
    TrailerIndex = 1UL << 5,
    ReasonCode = 1UL << 6,
    Text = 1UL << 7,
}
