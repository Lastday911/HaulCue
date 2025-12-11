using System.Buffers.Binary;
using System.Text;
using HaulCue.Core;
using HaulCue.Telemetry.Protocol;

namespace HaulCue.Telemetry;

public enum ProtocolReadError
{
    FrameTooShort,
    InvalidFrame,
    Updating,
    UnsupportedMajor,
    UnsafeLayout,
}

public sealed record ProtocolFrameMetadata(
    ulong Sequence,
    ulong WriterSessionId,
    ulong MonotonicTimestampNanoseconds,
    ulong? ProfileSessionId,
    ulong OldestEventId,
    ulong NewestEventId,
    ulong EventOverflowCount,
    ulong DroppedCallbackCount);

public sealed record ProtocolReadResult(
    TelemetrySnapshot? Snapshot,
    ProtocolReadError? Error,
    ProtocolFrameMetadata? Metadata = null,
    TelemetryProtocolVersion? FoundVersion = null,
    TelemetryConnectionFailure? Failure = null)
{
    public IReadOnlyList<GameplayTelemetryEvent> Events { get; init; } = [];
    public bool EventGap { get; init; }
}

public static class ProtocolFrameReader
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static ProtocolReadResult Read(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < TelemetryProtocolV1.MinimumIdentityPrefixSize)
        {
            return Error(ProtocolReadError.FrameTooShort);
        }

        if (ReadU64(frame, TelemetryProtocolV1.HeaderMagicOffset) != TelemetryProtocolV1.MagicLittleEndian)
        {
            return Error(ProtocolReadError.InvalidFrame);
        }

        var foundVersion = new TelemetryProtocolVersion(
            ReadU16(frame, TelemetryProtocolV1.HeaderMajorOffset),
            ReadU16(frame, TelemetryProtocolV1.HeaderMinorOffset));
        if (foundVersion.Major != TelemetryProtocolV1.MajorVersion)
        {
            return Error(ProtocolReadError.UnsupportedMajor, foundVersion);
        }

        if (frame.Length < TelemetryProtocolV1.HeaderSequenceOffset + sizeof(ulong))
        {
            return Error(ProtocolReadError.FrameTooShort, foundVersion);
        }

        var sequence = ReadU64(frame, TelemetryProtocolV1.HeaderSequenceOffset);
        if ((sequence & 1) != 0)
        {
            return Error(ProtocolReadError.Updating, foundVersion);
        }

        if (frame.Length < TelemetryProtocolV1.HeaderWriterStateOffset + sizeof(ulong))
        {
            return Error(ProtocolReadError.FrameTooShort, foundVersion);
        }

        var writerState = (TelemetryWriterState)ReadU64(
            frame,
            TelemetryProtocolV1.HeaderWriterStateOffset);
        if ((writerState
                & (TelemetryWriterState.SdkVersionIncompatible
                    | TelemetryWriterState.UnsupportedGame)) != 0)
        {
            return UnsupportedEnvironment(foundVersion);
        }

        if (!TryValidateLayout(frame, out var snapshotOffset, out var eventGap))
        {
            var layoutError = foundVersion.Minor > TelemetryProtocolV1.MinorVersion
                ? ProtocolReadError.UnsafeLayout
                : ReadU32(frame, TelemetryProtocolV1.HeaderFrameSizeOffset) > frame.Length
                    ? ProtocolReadError.FrameTooShort
                    : ProtocolReadError.InvalidFrame;
            return Error(layoutError, foundVersion);
        }

        var writerSessionId = ReadU64(frame, TelemetryProtocolV1.HeaderWriterSessionIdOffset);
        if (writerSessionId == 0)
        {
            return Error(ProtocolReadError.InvalidFrame, foundVersion);
        }

        var validity = (SnapshotValidity)ReadU64(
            frame,
            TelemetryProtocolV1.HeaderSnapshotValidityLowOffset);
        if (foundVersion.Minor < 1)
        {
            // Minor 1 introduced these bits. Protocol 1.0 reserved them, so a 1.0
            // writer cannot vouch for the bytes they would describe.
            validity &= ~(SnapshotValidity.WorldPlacement | SnapshotValidity.RestStop);
        }

        var game = (TelemetryGameId)ReadU16(
            frame,
            snapshotOffset + TelemetryProtocolV1.SnapshotGameIdOffset);
        if ((validity & SnapshotValidity.GameIdentity) == 0)
        {
            return Error(ProtocolReadError.InvalidFrame, foundVersion);
        }

        if (game != TelemetryGameId.EuroTruckSimulator2)
        {
            return UnsupportedEnvironment(foundVersion);
        }

        var snapshotState = (SnapshotState)ReadU64(
            frame,
            snapshotOffset + TelemetryProtocolV1.SnapshotStateLowOffset);
        var status = GetStatus(writerState, validity, snapshotState);
        var speed = ReadSpeed(frame, snapshotOffset, validity);
        var odometer = ReadOdometer(frame, snapshotOffset, validity);
        var revision = checked((long)(sequence >> 1));
        var snapshot = new TelemetrySnapshot(
            status,
            revision,
            speed,
            odometer,
            GameTimeMinutes: ReadGameTime(frame, snapshotOffset, validity),
            Driving: ReadDriving(frame, snapshotOffset, validity),
            Fuel: ReadFuel(frame, snapshotOffset, validity),
            Navigation: ReadNavigation(frame, snapshotOffset, validity),
            Job: ReadJob(frame, snapshotOffset, validity, snapshotState),
            Wear: ReadWear(frame, snapshotOffset, validity),
            Vehicle: ReadVehicle(frame, snapshotOffset, validity, snapshotState),
            TruckIdentity: ReadTruckIdentity(frame, snapshotOffset, validity),
            Trailers: ReadTrailers(frame, snapshotOffset, validity),
            World: ReadWorld(frame, snapshotOffset, validity),
            MinutesUntilRest: OptionalI32(
                frame,
                snapshotOffset
                    + TelemetryProtocolV1.SnapshotWorldOffset
                    + TelemetryProtocolV1.WorldRestStopMinutesOffset,
                validity,
                SnapshotValidity.RestStop));
        ulong? profileSessionId = (validity & SnapshotValidity.ProfileSession) != 0
            ? ReadU64(
                frame,
                snapshotOffset + TelemetryProtocolV1.SnapshotProfileSessionIdOffset)
            : null;
        var metadata = new ProtocolFrameMetadata(
            sequence,
            writerSessionId,
            ReadU64(frame, TelemetryProtocolV1.HeaderMonotonicTimestampOffset),
            profileSessionId,
            ReadU64(frame, TelemetryProtocolV1.HeaderOldestEventIdOffset),
            ReadU64(frame, TelemetryProtocolV1.HeaderNewestEventIdOffset),
            ReadU64(frame, TelemetryProtocolV1.HeaderEventOverflowCountOffset),
            ReadU64(frame, TelemetryProtocolV1.HeaderDroppedCallbackCountOffset));
        return new ProtocolReadResult(snapshot, null, metadata, foundVersion)
        {
            EventGap = eventGap,
            Events = eventGap
                ? []
                : ReadEvents(
                    frame,
                    metadata,
                    checked((int)ReadU32(frame, TelemetryProtocolV1.HeaderEventRingOffsetOffset)),
                    checked((int)ReadU32(frame, TelemetryProtocolV1.HeaderEventRecordSizeOffset)),
                    ReadU32(frame, TelemetryProtocolV1.HeaderEventCapacityOffset)),
        };
    }

    private static ProtocolReadResult Error(
        ProtocolReadError error,
        TelemetryProtocolVersion? foundVersion = null)
    {
        return new ProtocolReadResult(null, error, FoundVersion: foundVersion);
    }

    private static ProtocolReadResult UnsupportedEnvironment(
        TelemetryProtocolVersion foundVersion)
    {
        return new ProtocolReadResult(
            null,
            null,
            FoundVersion: foundVersion,
            Failure: new TelemetryConnectionFailure(
                TelemetryConnectionFailureKind.UnsupportedEnvironment,
                TelemetryProtocolVersion.Supported,
                foundVersion));
    }

    private static TelemetryStatus GetStatus(
        TelemetryWriterState writerState,
        SnapshotValidity validity,
        SnapshotState snapshotState)
    {
        if ((writerState & TelemetryWriterState.ShuttingDown) != 0)
        {
            return TelemetryStatus.Disconnected;
        }

        if ((writerState & TelemetryWriterState.Paused) != 0
            || ((validity & SnapshotValidity.StateFlags) != 0
                && (snapshotState & SnapshotState.GamePaused) != 0))
        {
            return TelemetryStatus.Paused;
        }

        return (writerState & TelemetryWriterState.Live) != 0
            ? TelemetryStatus.Live
            : TelemetryStatus.Failed;
    }

    private static double? ReadSpeed(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        if ((validity & SnapshotValidity.Speed) == 0)
        {
            return null;
        }

        var speed = ReadF64(
            frame,
            snapshotOffset
                + TelemetryProtocolV1.SnapshotDrivingOffset
                + TelemetryProtocolV1.DrivingSpeedOffset);
        return double.IsFinite(speed) ? speed : null;
    }

    private static double? ReadOdometer(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        if ((validity & SnapshotValidity.TruckOdometer) == 0)
        {
            return null;
        }

        var odometer = ReadF64(
            frame,
            snapshotOffset
                + TelemetryProtocolV1.SnapshotOdometerOffset
                + TelemetryProtocolV1.OdometerTruckMetresOffset);
        return double.IsFinite(odometer) && odometer >= 0 ? odometer : null;
    }

    private static long? ReadGameTime(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        if ((validity & SnapshotValidity.GameTime) == 0)
        {
            return null;
        }

        var value = ReadU64(frame, snapshotOffset + TelemetryProtocolV1.SnapshotGameTimeOffset);
        return value <= long.MaxValue ? (long)value : null;
    }

    private static DrivingTelemetry ReadDriving(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        var offset = snapshotOffset + TelemetryProtocolV1.SnapshotDrivingOffset;
        var steering = OptionalFinite(
            frame,
            offset + TelemetryProtocolV1.DrivingSteeringInputOffset,
            validity,
            SnapshotValidity.DrivingInputs,
            signedRatio: true);
        var throttle = OptionalFinite(
            frame,
            offset + TelemetryProtocolV1.DrivingThrottleInputOffset,
            validity,
            SnapshotValidity.DrivingInputs,
            ratio: true);
        var brake = OptionalFinite(
            frame,
            offset + TelemetryProtocolV1.DrivingBrakeInputOffset,
            validity,
            SnapshotValidity.DrivingInputs,
            ratio: true);
        var clutch = OptionalFinite(
            frame,
            offset + TelemetryProtocolV1.DrivingClutchInputOffset,
            validity,
            SnapshotValidity.DrivingInputs,
            ratio: true);
        var inputsValid = steering is not null
            && throttle is not null
            && brake is not null
            && clutch is not null;
        return new DrivingTelemetry(
            OptionalFinite(frame, offset + TelemetryProtocolV1.DrivingEngineRpmOffset, validity, SnapshotValidity.EngineRpm, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.DrivingEngineRpmMaxOffset, validity, SnapshotValidity.EngineRpm, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.DrivingCruiseSpeedOffset, validity, SnapshotValidity.CruiseControl, nonnegative: true),
            OptionalI32(frame, offset + TelemetryProtocolV1.DrivingSelectedGearOffset, validity, SnapshotValidity.Gear),
            OptionalI32(frame, offset + TelemetryProtocolV1.DrivingDisplayedGearOffset, validity, SnapshotValidity.Gear),
            inputsValid ? steering : null,
            inputsValid ? throttle : null,
            inputsValid ? brake : null,
            inputsValid ? clutch : null,
            OptionalFinite(frame, offset + TelemetryProtocolV1.DrivingLongitudinalAccelerationOffset, validity, SnapshotValidity.Acceleration));
    }

    private static FuelTelemetry ReadFuel(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        var offset = snapshotOffset + TelemetryProtocolV1.SnapshotFuelOffset;
        return new FuelTelemetry(
            OptionalFinite(frame, offset + TelemetryProtocolV1.FuelAmountOffset, validity, SnapshotValidity.FuelAmount, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.FuelCapacityOffset, validity, SnapshotValidity.FuelCapacity, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.FuelAverageConsumptionOffset, validity, SnapshotValidity.FuelConsumption, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.FuelEstimatedRangeOffset, validity, SnapshotValidity.FuelRange, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.FuelAdBlueAmountOffset, validity, SnapshotValidity.AdBlue, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.FuelAdBlueCapacityOffset, validity, SnapshotValidity.AdBlue, nonnegative: true));
    }

    private static NavigationTelemetry ReadNavigation(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        var offset = snapshotOffset + TelemetryProtocolV1.SnapshotNavigationOffset;
        return new NavigationTelemetry(
            OptionalFinite(frame, offset + TelemetryProtocolV1.NavigationRemainingDistanceOffset, validity, SnapshotValidity.NavigationDistance, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.NavigationRemainingTimeOffset, validity, SnapshotValidity.NavigationTime, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.NavigationSpeedLimitOffset, validity, SnapshotValidity.NavigationSpeedLimit, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.NavigationPlannedDistanceOffset, validity, SnapshotValidity.JobSchedule, nonnegative: true));
    }

    private static WorldPlacementTelemetry? ReadWorld(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        if ((validity & SnapshotValidity.WorldPlacement) == 0)
        {
            return null;
        }

        var offset = snapshotOffset + TelemetryProtocolV1.SnapshotWorldOffset;
        var x = ReadF64(frame, offset + TelemetryProtocolV1.WorldPositionXOffset);
        var y = ReadF64(frame, offset + TelemetryProtocolV1.WorldPositionYOffset);
        var z = ReadF64(frame, offset + TelemetryProtocolV1.WorldPositionZOffset);
        double heading = ReadF32(frame, offset + TelemetryProtocolV1.WorldHeadingOffset);

        // A position that is only partly usable must not place the truck somewhere else.
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z)
            || !double.IsFinite(heading) || heading is < 0 or > 1)
        {
            return null;
        }

        return new WorldPlacementTelemetry(x, y, z, heading == 1 ? 0 : heading);
    }

    private static JobTelemetry ReadJob(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity,
        SnapshotState state)
    {
        var offset = snapshotOffset + TelemetryProtocolV1.SnapshotJobOffset;
        var hasIdentity = (validity & SnapshotValidity.JobIdentity) != 0;
        var hasCargo = (validity & SnapshotValidity.Cargo) != 0;
        return new JobTelemetry(
            hasIdentity ? (state & SnapshotState.JobActive) != 0 : null,
            (validity & SnapshotValidity.JobEconomics) != 0 ? ReadU64(frame, offset + TelemetryProtocolV1.JobIncomeOffset) : null,
            OptionalFinite(frame, offset + TelemetryProtocolV1.JobPlannedDistanceOffset, validity, SnapshotValidity.JobSchedule, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.JobCargoMassOffset, validity, SnapshotValidity.Cargo, nonnegative: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.JobCargoDamageOffset, validity, SnapshotValidity.Cargo, ratio: true),
            OptionalI64(frame, offset + TelemetryProtocolV1.JobDeliveryGameTimeOffset, validity, SnapshotValidity.JobSchedule),
            OptionalI64(frame, offset + TelemetryProtocolV1.JobRemainingDeliveryTimeOffset, validity, SnapshotValidity.JobSchedule),
            hasCargo ? ReadText(frame, snapshotOffset + TelemetryProtocolV1.SnapshotCargoNameOffset, TelemetryProtocolV1.Utf8LongCapacity) : null,
            hasIdentity ? ReadText(frame, snapshotOffset + TelemetryProtocolV1.SnapshotSourceCityOffset, TelemetryProtocolV1.Utf8LongCapacity) : null,
            hasIdentity ? ReadText(frame, snapshotOffset + TelemetryProtocolV1.SnapshotSourceCompanyOffset, TelemetryProtocolV1.Utf8LongCapacity) : null,
            hasIdentity ? ReadText(frame, snapshotOffset + TelemetryProtocolV1.SnapshotDestinationCityOffset, TelemetryProtocolV1.Utf8LongCapacity) : null,
            hasIdentity ? ReadText(frame, snapshotOffset + TelemetryProtocolV1.SnapshotDestinationCompanyOffset, TelemetryProtocolV1.Utf8LongCapacity) : null);
    }

    private static TruckWearTelemetry ReadWear(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        var offset = snapshotOffset + TelemetryProtocolV1.SnapshotWearOffset;
        return new TruckWearTelemetry(
            OptionalFinite(frame, offset + TelemetryProtocolV1.WearEngineOffset, validity, SnapshotValidity.WearEngine, ratio: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.WearTransmissionOffset, validity, SnapshotValidity.WearTransmission, ratio: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.WearCabinOffset, validity, SnapshotValidity.WearCabin, ratio: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.WearChassisOffset, validity, SnapshotValidity.WearChassis, ratio: true),
            OptionalFinite(frame, offset + TelemetryProtocolV1.WearWheelsOffset, validity, SnapshotValidity.WearWheels, ratio: true));
    }

    private static VehicleTelemetry ReadVehicle(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity,
        SnapshotState state)
    {
        var offset = snapshotOffset + TelemetryProtocolV1.SnapshotVehicleIndicatorsOffset;
        var indicators = (validity & SnapshotValidity.VehicleIndicators) != 0;
        return new VehicleTelemetry(
            (validity & SnapshotValidity.StateFlags) != 0 ? MapVehicleState(state) : null,
            indicators ? ReadI32(frame, offset + TelemetryProtocolV1.VehicleWiperLevelOffset) : null,
            indicators ? ReadI32(frame, offset + TelemetryProtocolV1.VehicleRetarderLevelOffset) : null,
            indicators ? Nonnegative(ReadF64(frame, offset + TelemetryProtocolV1.VehicleBrakeAirPressurePascalsOffset)) : null,
            indicators ? Nonnegative(ReadF64(frame, offset + TelemetryProtocolV1.VehicleOilPressurePascalsOffset)) : null,
            indicators ? Finite(ReadF64(frame, offset + TelemetryProtocolV1.VehicleOilTemperatureOffset)) : null,
            indicators ? Finite(ReadF64(frame, offset + TelemetryProtocolV1.VehicleWaterTemperatureOffset)) : null,
            indicators ? Finite(ReadF64(frame, offset + TelemetryProtocolV1.VehicleBatteryVoltageOffset)) : null);
    }

    private static TruckIdentityTelemetry ReadTruckIdentity(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        if ((validity & SnapshotValidity.TruckIdentity) == 0)
        {
            return new TruckIdentityTelemetry();
        }

        return new TruckIdentityTelemetry(
            ReadText(frame, snapshotOffset + TelemetryProtocolV1.SnapshotTruckIdOffset, TelemetryProtocolV1.Utf8LongCapacity),
            ReadText(frame, snapshotOffset + TelemetryProtocolV1.SnapshotTruckMakeOffset, TelemetryProtocolV1.Utf8LongCapacity),
            ReadText(frame, snapshotOffset + TelemetryProtocolV1.SnapshotTruckModelOffset, TelemetryProtocolV1.Utf8LongCapacity),
            ReadText(frame, snapshotOffset + TelemetryProtocolV1.SnapshotTruckLicensePlateOffset, TelemetryProtocolV1.Utf8LongCapacity));
    }

    private static IReadOnlyList<TrailerTelemetry>? ReadTrailers(
        ReadOnlySpan<byte> frame,
        int snapshotOffset,
        SnapshotValidity validity)
    {
        if ((validity & SnapshotValidity.TrailerList) == 0)
        {
            return null;
        }

        var count = checked((int)ReadU32(frame, snapshotOffset + TelemetryProtocolV1.SnapshotTrailerCountOffset));
        var trailers = new List<TrailerTelemetry>(count);
        for (var ordinal = 0; ordinal < count; ordinal++)
        {
            var offset = snapshotOffset + TelemetryProtocolV1.SnapshotTrailerArrayOffset + (ordinal * TelemetryProtocolV1.TrailerRecordSize);
            var trailerValidity = (TrailerValidity)ReadU64(frame, offset + TelemetryProtocolV1.TrailerValidityOffset);
            if ((trailerValidity & TrailerValidity.Present) == 0)
            {
                continue;
            }

            trailers.Add(new TrailerTelemetry(
                checked((int)ReadU32(frame, offset + TelemetryProtocolV1.TrailerIndexOffset)),
                Has(trailerValidity, TrailerValidity.AttachmentState)
                    ? ((TrailerState)ReadU64(frame, offset + TelemetryProtocolV1.TrailerStateOffset) & TrailerState.Attached) != 0
                    : null,
                TrailerRatio(frame, offset, trailerValidity, TrailerValidity.WearBody, TelemetryProtocolV1.TrailerBodyWearOffset),
                TrailerRatio(frame, offset, trailerValidity, TrailerValidity.WearChassis, TelemetryProtocolV1.TrailerChassisWearOffset),
                TrailerRatio(frame, offset, trailerValidity, TrailerValidity.WearWheels, TelemetryProtocolV1.TrailerWheelsWearOffset),
                TrailerRatio(frame, offset, trailerValidity, TrailerValidity.CargoDamage, TelemetryProtocolV1.TrailerCargoDamageOffset),
                TrailerText(frame, offset, trailerValidity, TrailerValidity.Identity, TelemetryProtocolV1.TrailerIdOffset),
                TrailerText(frame, offset, trailerValidity, TrailerValidity.Brand, TelemetryProtocolV1.TrailerBrandOffset),
                TrailerText(frame, offset, trailerValidity, TrailerValidity.Model, TelemetryProtocolV1.TrailerModelOffset),
                TrailerText(frame, offset, trailerValidity, TrailerValidity.LicensePlate, TelemetryProtocolV1.TrailerLicensePlateOffset),
                TrailerText(frame, offset, trailerValidity, TrailerValidity.LicenseCountry, TelemetryProtocolV1.TrailerLicenseCountryOffset),
                TrailerText(frame, offset, trailerValidity, TrailerValidity.CargoAccessory, TelemetryProtocolV1.TrailerCargoAccessoryIdOffset)));
        }

        return trailers.ToArray();
    }

    private static IReadOnlyList<GameplayTelemetryEvent> ReadEvents(
        ReadOnlySpan<byte> frame,
        ProtocolFrameMetadata metadata,
        int eventRingOffset,
        int eventRecordSize,
        uint eventCapacity)
    {
        if (metadata.NewestEventId == 0)
        {
            return [];
        }

        var events = new List<GameplayTelemetryEvent>();
        var eventId = metadata.OldestEventId;
        while (true)
        {
            var slot = (eventId - 1) % eventCapacity;
            var offset = checked(eventRingOffset + ((int)slot * eventRecordSize));
            var type = MapEventType((TelemetryEventType)ReadU16(frame, offset + TelemetryProtocolV1.EventTypeOffset));
            if (type is not null)
            {
                var eventValidity = (EventValidity)ReadU64(frame, offset + TelemetryProtocolV1.EventValidityOffset);
                events.Add(new GameplayTelemetryEvent(
                    eventId,
                    type.Value,
                    ReadU64(frame, offset + TelemetryProtocolV1.EventMonotonicTimestampOffset),
                    Has(eventValidity, EventValidity.GameTime) ? ReadI64(frame, offset + TelemetryProtocolV1.EventGameTimeOffset) : null,
                    Has(eventValidity, EventValidity.Integer0) ? ReadI64(frame, offset + TelemetryProtocolV1.EventInteger0Offset) : null,
                    Has(eventValidity, EventValidity.Integer1) ? ReadI64(frame, offset + TelemetryProtocolV1.EventInteger1Offset) : null,
                    Has(eventValidity, EventValidity.Real0) ? Finite(ReadF64(frame, offset + TelemetryProtocolV1.EventReal0Offset)) : null,
                    Has(eventValidity, EventValidity.Real1) ? Finite(ReadF64(frame, offset + TelemetryProtocolV1.EventReal1Offset)) : null,
                    Has(eventValidity, EventValidity.TrailerIndex) ? ReadI32(frame, offset + TelemetryProtocolV1.EventTrailerIndexOffset) : null,
                    Has(eventValidity, EventValidity.ReasonCode) ? ReadU32(frame, offset + TelemetryProtocolV1.EventReasonCodeOffset) : null,
                    Has(eventValidity, EventValidity.Text) ? ReadText(frame, offset + TelemetryProtocolV1.EventTextOffset, TelemetryProtocolV1.Utf8LongCapacity) : null));
            }

            if (eventId == metadata.NewestEventId)
            {
                break;
            }

            eventId++;
        }

        return events.ToArray();
    }

    private static GameplayEventType? MapEventType(TelemetryEventType type) => type switch
    {
        TelemetryEventType.JobStarted => GameplayEventType.JobStarted,
        TelemetryEventType.JobDelivered => GameplayEventType.JobDelivered,
        TelemetryEventType.JobCancelled => GameplayEventType.JobCancelled,
        TelemetryEventType.JobFailed => GameplayEventType.JobFailed,
        TelemetryEventType.TrailerConnected => GameplayEventType.TrailerConnected,
        TelemetryEventType.TrailerDisconnected => GameplayEventType.TrailerDisconnected,
        _ => null,
    };

    private static VehicleState MapVehicleState(SnapshotState state)
    {
        VehicleState result = 0;
        Add(SnapshotState.EngineEnabled, VehicleState.EngineEnabled);
        Add(SnapshotState.ElectricEnabled, VehicleState.ElectricEnabled);
        Add(SnapshotState.CruiseControlActive, VehicleState.CruiseControlActive);
        Add(SnapshotState.ParkingBrake, VehicleState.ParkingBrake);
        Add(SnapshotState.MotorBrake, VehicleState.MotorBrake);
        Add(SnapshotState.RetarderActive, VehicleState.RetarderActive);
        Add(SnapshotState.WipersActive, VehicleState.WipersActive);
        Add(SnapshotState.LightParking, VehicleState.ParkingLights);
        Add(SnapshotState.LightLowBeam, VehicleState.LowBeam);
        Add(SnapshotState.LightHighBeam, VehicleState.HighBeam);
        Add(SnapshotState.LightBeacon, VehicleState.Beacon);
        Add(SnapshotState.LightBrake, VehicleState.BrakeLights);
        Add(SnapshotState.LightReverse, VehicleState.ReverseLights);
        Add(SnapshotState.BlinkerLeft, VehicleState.LeftBlinker);
        Add(SnapshotState.BlinkerRight, VehicleState.RightBlinker);
        Add(SnapshotState.HazardWarning, VehicleState.HazardWarning);
        Add(SnapshotState.DifferentialLock, VehicleState.DifferentialLock);
        Add(SnapshotState.LiftAxle, VehicleState.LiftAxle);
        Add(SnapshotState.TrailerAttached, VehicleState.TrailerAttached);
        return result;

        void Add(SnapshotState source, VehicleState target)
        {
            if ((state & source) != 0)
            {
                result |= target;
            }
        }
    }

    private static double? OptionalFinite(
        ReadOnlySpan<byte> frame,
        int offset,
        SnapshotValidity validity,
        SnapshotValidity required,
        bool nonnegative = false,
        bool ratio = false,
        bool signedRatio = false)
    {
        if ((validity & required) == 0)
        {
            return null;
        }

        var value = ReadF64(frame, offset);
        return double.IsFinite(value)
            && (!nonnegative || value >= 0)
            && (!ratio || value is >= 0 and <= 1)
            && (!signedRatio || value is >= -1 and <= 1)
                ? value
                : null;
    }

    private static int? OptionalI32(ReadOnlySpan<byte> frame, int offset, SnapshotValidity validity, SnapshotValidity required)
        => (validity & required) != 0 ? ReadI32(frame, offset) : null;

    private static long? OptionalI64(ReadOnlySpan<byte> frame, int offset, SnapshotValidity validity, SnapshotValidity required)
        => (validity & required) != 0 ? ReadI64(frame, offset) : null;

    private static double? TrailerRatio(ReadOnlySpan<byte> frame, int offset, TrailerValidity validity, TrailerValidity required, int fieldOffset)
        => Has(validity, required) ? Ratio(ReadF64(frame, offset + fieldOffset)) : null;

    private static TelemetryText? TrailerText(ReadOnlySpan<byte> frame, int offset, TrailerValidity validity, TrailerValidity required, int fieldOffset)
        => Has(validity, required) ? ReadText(frame, offset + fieldOffset, TelemetryProtocolV1.Utf8ShortCapacity) : null;

    private static TelemetryText? ReadText(ReadOnlySpan<byte> frame, int offset, int capacity)
    {
        var length = ReadU16(frame, offset + TelemetryProtocolV1.Utf8LengthOffset);
        var flags = (Utf8FieldFlags)ReadU16(frame, offset + TelemetryProtocolV1.Utf8FlagsOffset);
        const Utf8FieldFlags known = Utf8FieldFlags.Valid | Utf8FieldFlags.Truncated;
        if (length > capacity
            || (flags & Utf8FieldFlags.Valid) == 0
            || (flags & ~known) != 0)
        {
            return null;
        }

        try
        {
            return new TelemetryText(
                StrictUtf8.GetString(frame.Slice(offset + TelemetryProtocolV1.Utf8BytesOffset, length)),
                (flags & Utf8FieldFlags.Truncated) != 0);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private static bool Has(TrailerValidity value, TrailerValidity required) => (value & required) != 0;
    private static bool Has(EventValidity value, EventValidity required) => (value & required) != 0;
    private static double? Finite(double value) => double.IsFinite(value) ? value : null;
    private static double? Nonnegative(double value) => double.IsFinite(value) && value >= 0 ? value : null;
    private static double? Ratio(double value) => double.IsFinite(value) && value is >= 0 and <= 1 ? value : null;

    private static bool TryValidateLayout(
        ReadOnlySpan<byte> frame,
        out int snapshotOffset,
        out bool eventGap)
    {
        snapshotOffset = 0;
        eventGap = false;
        var minor = ReadU16(frame, TelemetryProtocolV1.HeaderMinorOffset);
        var headerSize = ReadU32(frame, TelemetryProtocolV1.HeaderSizeOffset);
        var frameSize = ReadU32(frame, TelemetryProtocolV1.HeaderFrameSizeOffset);
        var announcedSnapshotOffset = ReadU32(frame, TelemetryProtocolV1.HeaderSnapshotOffsetOffset);
        var snapshotSize = ReadU32(frame, TelemetryProtocolV1.HeaderSnapshotSizeOffset);
        var eventOffset = ReadU32(frame, TelemetryProtocolV1.HeaderEventRingOffsetOffset);
        var eventSize = ReadU32(frame, TelemetryProtocolV1.HeaderEventRecordSizeOffset);
        var eventCapacity = ReadU32(frame, TelemetryProtocolV1.HeaderEventCapacityOffset);
        var snapshotEnd = (ulong)announcedSnapshotOffset + snapshotSize;
        var eventEnd = (ulong)eventOffset + ((ulong)eventSize * eventCapacity);

        if (frameSize > frame.Length
            || headerSize > frameSize
            || announcedSnapshotOffset < headerSize
            || eventOffset < announcedSnapshotOffset
            || headerSize < TelemetryProtocolV1.MinimumCompatibleHeaderSize
            || snapshotSize < TelemetryProtocolV1.MinimumCompatibleSnapshotSize
            || eventSize < TelemetryProtocolV1.MinimumCompatibleEventRecordSize
            || eventCapacity < TelemetryProtocolV1.EventCapacity
            || snapshotEnd > eventOffset
            || eventEnd > frameSize)
        {
            return false;
        }

        // Every minor this reader knows publishes the exact known layout.
        var knownMinor = minor <= TelemetryProtocolV1.MinorVersion;
        if (knownMinor
            && (headerSize != TelemetryProtocolV1.HeaderSize
                || frameSize != TelemetryProtocolV1.FrameSize
                || announcedSnapshotOffset != TelemetryProtocolV1.SnapshotOffset
                || snapshotSize != TelemetryProtocolV1.SnapshotSize
                || eventOffset != TelemetryProtocolV1.EventRingOffset
                || eventSize != TelemetryProtocolV1.EventRecordSize
                || eventCapacity != TelemetryProtocolV1.EventCapacity))
        {
            return false;
        }

        snapshotOffset = checked((int)announcedSnapshotOffset);
        var structureSize = ReadU32(
            frame,
            snapshotOffset + TelemetryProtocolV1.SnapshotStructureSizeOffset);
        if ((knownMinor && structureSize != TelemetryProtocolV1.SnapshotSize)
            || structureSize < TelemetryProtocolV1.SnapshotSize
            || structureSize > snapshotSize)
        {
            return false;
        }

        var trailerCount = ReadU32(
            frame,
            snapshotOffset + TelemetryProtocolV1.SnapshotTrailerCountOffset);
        if (trailerCount > TelemetryProtocolV1.TrailerCapacity)
        {
            return false;
        }

        for (var trailer = 0; trailer < trailerCount; trailer++)
        {
            var trailerOffset = checked(
                snapshotOffset
                    + TelemetryProtocolV1.SnapshotTrailerArrayOffset
                    + (trailer * TelemetryProtocolV1.TrailerRecordSize));
            if (ReadU32(frame, trailerOffset + TelemetryProtocolV1.TrailerStructureSizeOffset)
                    != TelemetryProtocolV1.TrailerRecordSize
                || ReadU32(frame, trailerOffset + TelemetryProtocolV1.TrailerIndexOffset)
                    != trailer)
            {
                return false;
            }
        }

        var eventValidation = ValidateEvents(frame, minor, eventOffset, eventSize, eventCapacity);
        eventGap = eventValidation == EventLayoutValidation.SlotMismatch;
        return eventValidation != EventLayoutValidation.Invalid;
    }

    private static EventLayoutValidation ValidateEvents(
        ReadOnlySpan<byte> frame,
        ushort minor,
        uint eventOffset,
        uint eventSize,
        uint eventCapacity)
    {
        var oldest = ReadU64(frame, TelemetryProtocolV1.HeaderOldestEventIdOffset);
        var newest = ReadU64(frame, TelemetryProtocolV1.HeaderNewestEventIdOffset);
        if (newest == 0)
        {
            return oldest == 0
                ? EventLayoutValidation.Valid
                : EventLayoutValidation.Invalid;
        }

        if (oldest == 0 || newest < oldest || newest - oldest >= eventCapacity)
        {
            return EventLayoutValidation.Invalid;
        }

        var expected = oldest;
        var slotMismatch = false;
        while (true)
        {
            var slot = (expected - 1) % eventCapacity;
            var recordOffset = checked((int)((ulong)eventOffset + (slot * eventSize)));
            var structureSize = ReadU32(
                frame,
                recordOffset + TelemetryProtocolV1.EventStructureSizeOffset);
            if ((minor <= TelemetryProtocolV1.MinorVersion && structureSize != TelemetryProtocolV1.EventRecordSize)
                || structureSize < TelemetryProtocolV1.EventRecordSize
                || structureSize > eventSize)
            {
                return EventLayoutValidation.Invalid;
            }

            slotMismatch |= ReadU64(
                frame,
                recordOffset + TelemetryProtocolV1.EventIdOffset) != expected;

            if (expected == newest)
            {
                return slotMismatch
                    ? EventLayoutValidation.SlotMismatch
                    : EventLayoutValidation.Valid;
            }

            expected++;
        }
    }

    private enum EventLayoutValidation
    {
        Valid,
        SlotMismatch,
        Invalid,
    }

    private static ushort ReadU16(ReadOnlySpan<byte> frame, int offset)
        => BinaryPrimitives.ReadUInt16LittleEndian(frame[offset..]);

    private static uint ReadU32(ReadOnlySpan<byte> frame, int offset)
        => BinaryPrimitives.ReadUInt32LittleEndian(frame[offset..]);

    private static int ReadI32(ReadOnlySpan<byte> frame, int offset)
        => BinaryPrimitives.ReadInt32LittleEndian(frame[offset..]);

    private static ulong ReadU64(ReadOnlySpan<byte> frame, int offset)
        => BinaryPrimitives.ReadUInt64LittleEndian(frame[offset..]);

    private static long ReadI64(ReadOnlySpan<byte> frame, int offset)
        => BinaryPrimitives.ReadInt64LittleEndian(frame[offset..]);

    private static float ReadF32(ReadOnlySpan<byte> frame, int offset)
        => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(frame[offset..]));

    private static double ReadF64(ReadOnlySpan<byte> frame, int offset)
        => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(frame[offset..]));
}
