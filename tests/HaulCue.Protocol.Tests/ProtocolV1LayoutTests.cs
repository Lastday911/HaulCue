using HaulCue.Telemetry.Protocol;

namespace HaulCue.Protocol.Tests;

public sealed class ProtocolV1LayoutTests
{
    [Fact]
    public void Version_1_1_keeps_the_byte_exact_top_level_layout_of_1_0()
    {
        Assert.Equal(@"Local\HaulCue.Telemetry.v1", TelemetryProtocolV1.MappingName);
        Assert.Equal(1, TelemetryProtocolV1.MajorVersion);
        Assert.Equal(1, TelemetryProtocolV1.MinorVersion);
        Assert.Equal(256, TelemetryProtocolV1.HeaderSize);
        Assert.Equal(256, TelemetryProtocolV1.SnapshotOffset);
        Assert.Equal(8_192, TelemetryProtocolV1.SnapshotSize);
        Assert.Equal(8_448, TelemetryProtocolV1.EventRingOffset);
        Assert.Equal(256, TelemetryProtocolV1.EventRecordSize);
        Assert.Equal(64, TelemetryProtocolV1.EventCapacity);
        Assert.Equal(24_832, TelemetryProtocolV1.FrameSize);
    }

    [Fact]
    public void Version_1_0_reserves_ten_fixed_size_trailer_records()
    {
        Assert.Equal(2_048, TelemetryProtocolV1.SnapshotTrailerArrayOffset);
        Assert.Equal(2_304, TelemetryProtocolV1.MappingTrailerArrayOffset);
        Assert.Equal(512, TelemetryProtocolV1.TrailerRecordSize);
        Assert.Equal(10, TelemetryProtocolV1.TrailerCapacity);
        Assert.Equal(7_168, TelemetryProtocolV1.SnapshotTrailerArrayEnd);
    }

    [Fact]
    public void Utf8_fields_carry_length_flags_and_fixed_payload()
    {
        Assert.Equal(0, TelemetryProtocolV1.Utf8LengthOffset);
        Assert.Equal(2, TelemetryProtocolV1.Utf8FlagsOffset);
        Assert.Equal(4, TelemetryProtocolV1.Utf8BytesOffset);
        Assert.Equal(128, TelemetryProtocolV1.Utf8LongCapacity);
        Assert.Equal(132, TelemetryProtocolV1.Utf8LongSize);
        Assert.Equal(64, TelemetryProtocolV1.Utf8ShortCapacity);
        Assert.Equal(68, TelemetryProtocolV1.Utf8ShortSize);
    }

    [Fact]
    public void Header_diagnostics_and_sequence_have_fixed_offsets()
    {
        int[] expected = [0, 8, 10, 12, 16, 20, 24, 28, 32, 36, 40, 48, 56, 64, 72, 80, 88, 96, 104, 112, 120, 128, 136, 144, 152];
        int[] actual =
        [
            TelemetryProtocolV1.HeaderMagicOffset,
            TelemetryProtocolV1.HeaderMajorOffset,
            TelemetryProtocolV1.HeaderMinorOffset,
            TelemetryProtocolV1.HeaderSizeOffset,
            TelemetryProtocolV1.HeaderFrameSizeOffset,
            TelemetryProtocolV1.HeaderSnapshotOffsetOffset,
            TelemetryProtocolV1.HeaderSnapshotSizeOffset,
            TelemetryProtocolV1.HeaderEventRingOffsetOffset,
            TelemetryProtocolV1.HeaderEventRecordSizeOffset,
            TelemetryProtocolV1.HeaderEventCapacityOffset,
            TelemetryProtocolV1.HeaderSequenceOffset,
            TelemetryProtocolV1.HeaderWriterSessionIdOffset,
            TelemetryProtocolV1.HeaderMonotonicTimestampOffset,
            TelemetryProtocolV1.HeaderNewestEventIdOffset,
            TelemetryProtocolV1.HeaderOldestEventIdOffset,
            TelemetryProtocolV1.HeaderPublishedEventCountOffset,
            TelemetryProtocolV1.HeaderEventOverflowCountOffset,
            TelemetryProtocolV1.HeaderWriterErrorCountOffset,
            TelemetryProtocolV1.HeaderSdkVersionMismatchCountOffset,
            TelemetryProtocolV1.HeaderUnsupportedGameCountOffset,
            TelemetryProtocolV1.HeaderDroppedCallbackCountOffset,
            TelemetryProtocolV1.HeaderWriterStateOffset,
            TelemetryProtocolV1.HeaderSnapshotValidityLowOffset,
            TelemetryProtocolV1.HeaderSnapshotValidityHighOffset,
            TelemetryProtocolV1.HeaderReservedOffset,
        ];

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Snapshot_groups_and_event_payload_have_fixed_offsets()
    {
        Assert.Equal(128, TelemetryProtocolV1.SnapshotDrivingOffset);
        Assert.Equal(256, TelemetryProtocolV1.SnapshotFuelOffset);
        Assert.Equal(320, TelemetryProtocolV1.SnapshotNavigationOffset);
        Assert.Equal(384, TelemetryProtocolV1.SnapshotJobOffset);
        Assert.Equal(512, TelemetryProtocolV1.SnapshotWearOffset);
        Assert.Equal(576, TelemetryProtocolV1.SnapshotVehicleIndicatorsOffset);
        Assert.Equal(704, TelemetryProtocolV1.SnapshotOdometerOffset);
        Assert.Equal(768, TelemetryProtocolV1.SnapshotTruckIdOffset);
        Assert.Equal(80, TelemetryProtocolV1.EventTextOffset);
        Assert.Equal(96, TelemetryProtocolV1.TrailerIdOffset);
        Assert.Equal(436, TelemetryProtocolV1.TrailerCargoAccessoryIdOffset);
    }

    [Fact]
    public void Event_type_values_include_unambiguous_job_and_trailer_events()
    {
        Assert.Equal(1, (int)TelemetryEventType.JobStarted);
        Assert.Equal(4, (int)TelemetryEventType.JobFailed);
        Assert.Equal(5, (int)TelemetryEventType.TrailerConnected);
        Assert.Equal(6, (int)TelemetryEventType.TrailerDisconnected);
    }

    [Fact]
    public void Snapshot_prefix_and_text_anchors_are_byte_exact()
    {
        int[] expectedPrefix = [0, 4, 6, 8, 12, 16, 24, 32, 48, 56, 64];
        int[] actualPrefix =
        [
            TelemetryProtocolV1.SnapshotStructureSizeOffset,
            TelemetryProtocolV1.SnapshotGameIdOffset,
            TelemetryProtocolV1.SnapshotGameTelemetryMajorOffset,
            TelemetryProtocolV1.SnapshotGameTelemetryMinorOffset,
            TelemetryProtocolV1.SnapshotTrailerCountOffset,
            TelemetryProtocolV1.SnapshotGameTimeOffset,
            TelemetryProtocolV1.SnapshotSimulationTimeOffset,
            TelemetryProtocolV1.SnapshotReserved1Offset,
            TelemetryProtocolV1.SnapshotStateLowOffset,
            TelemetryProtocolV1.SnapshotStateHighOffset,
            TelemetryProtocolV1.SnapshotProfileSessionIdOffset,
        ];
        int[] expectedTexts = [768, 900, 1_032, 1_164, 1_296, 1_428, 1_560, 1_692, 1_824];
        int[] actualTexts =
        [
            TelemetryProtocolV1.SnapshotTruckIdOffset,
            TelemetryProtocolV1.SnapshotTruckMakeOffset,
            TelemetryProtocolV1.SnapshotTruckModelOffset,
            TelemetryProtocolV1.SnapshotTruckLicensePlateOffset,
            TelemetryProtocolV1.SnapshotCargoNameOffset,
            TelemetryProtocolV1.SnapshotSourceCityOffset,
            TelemetryProtocolV1.SnapshotSourceCompanyOffset,
            TelemetryProtocolV1.SnapshotDestinationCityOffset,
            TelemetryProtocolV1.SnapshotDestinationCompanyOffset,
        ];

        Assert.Equal(expectedPrefix, actualPrefix);
        Assert.Equal(expectedTexts, actualTexts);
    }

    [Fact]
    public void Trailer_and_event_records_expose_every_field_anchor()
    {
        int[] expectedTrailer = [0, 4, 8, 16, 24, 32, 40, 48, 56, 96, 164, 232, 300, 368, 436];
        int[] actualTrailer =
        [
            TelemetryProtocolV1.TrailerStructureSizeOffset,
            TelemetryProtocolV1.TrailerIndexOffset,
            TelemetryProtocolV1.TrailerValidityOffset,
            TelemetryProtocolV1.TrailerStateOffset,
            TelemetryProtocolV1.TrailerReservedWheelCountOffset,
            TelemetryProtocolV1.TrailerBodyWearOffset,
            TelemetryProtocolV1.TrailerChassisWearOffset,
            TelemetryProtocolV1.TrailerWheelsWearOffset,
            TelemetryProtocolV1.TrailerCargoDamageOffset,
            TelemetryProtocolV1.TrailerIdOffset,
            TelemetryProtocolV1.TrailerBrandOffset,
            TelemetryProtocolV1.TrailerModelOffset,
            TelemetryProtocolV1.TrailerLicensePlateOffset,
            TelemetryProtocolV1.TrailerLicenseCountryOffset,
            TelemetryProtocolV1.TrailerCargoAccessoryIdOffset,
        ];
        int[] expectedEvent = [0, 4, 6, 8, 16, 24, 32, 40, 48, 56, 64, 72, 76, 80];
        int[] actualEvent =
        [
            TelemetryProtocolV1.EventStructureSizeOffset,
            TelemetryProtocolV1.EventTypeOffset,
            TelemetryProtocolV1.EventFlagsOffset,
            TelemetryProtocolV1.EventIdOffset,
            TelemetryProtocolV1.EventMonotonicTimestampOffset,
            TelemetryProtocolV1.EventGameTimeOffset,
            TelemetryProtocolV1.EventValidityOffset,
            TelemetryProtocolV1.EventInteger0Offset,
            TelemetryProtocolV1.EventInteger1Offset,
            TelemetryProtocolV1.EventReal0Offset,
            TelemetryProtocolV1.EventReal1Offset,
            TelemetryProtocolV1.EventTrailerIndexOffset,
            TelemetryProtocolV1.EventReasonCodeOffset,
            TelemetryProtocolV1.EventTextOffset,
        ];

        Assert.Equal(expectedTrailer, actualTrailer);
        Assert.Equal(expectedEvent, actualEvent);
    }

    [Fact]
    public void Every_domain_block_field_anchor_is_byte_exact()
    {
        int[] expected =
        [
            0, 8, 16, 24, 32, 36, 40, 48, 56, 64, 72,
            0, 8, 16, 24, 32, 40,
            0, 8, 16, 24,
            0, 8, 16, 24, 32, 40, 48, 56,
            0, 8, 16, 24, 32,
            0, 8, 16, 20, 24, 32, 40, 48, 56,
            0,
        ];
        int[] actual =
        [
            TelemetryProtocolV1.DrivingSpeedOffset,
            TelemetryProtocolV1.DrivingEngineRpmOffset,
            TelemetryProtocolV1.DrivingEngineRpmMaxOffset,
            TelemetryProtocolV1.DrivingCruiseSpeedOffset,
            TelemetryProtocolV1.DrivingSelectedGearOffset,
            TelemetryProtocolV1.DrivingDisplayedGearOffset,
            TelemetryProtocolV1.DrivingSteeringInputOffset,
            TelemetryProtocolV1.DrivingThrottleInputOffset,
            TelemetryProtocolV1.DrivingBrakeInputOffset,
            TelemetryProtocolV1.DrivingClutchInputOffset,
            TelemetryProtocolV1.DrivingLongitudinalAccelerationOffset,
            TelemetryProtocolV1.FuelAmountOffset,
            TelemetryProtocolV1.FuelCapacityOffset,
            TelemetryProtocolV1.FuelAverageConsumptionOffset,
            TelemetryProtocolV1.FuelEstimatedRangeOffset,
            TelemetryProtocolV1.FuelAdBlueAmountOffset,
            TelemetryProtocolV1.FuelAdBlueCapacityOffset,
            TelemetryProtocolV1.NavigationRemainingDistanceOffset,
            TelemetryProtocolV1.NavigationRemainingTimeOffset,
            TelemetryProtocolV1.NavigationSpeedLimitOffset,
            TelemetryProtocolV1.NavigationPlannedDistanceOffset,
            TelemetryProtocolV1.JobIncomeOffset,
            TelemetryProtocolV1.JobPlannedDistanceOffset,
            TelemetryProtocolV1.JobCargoMassOffset,
            TelemetryProtocolV1.JobCargoDamageOffset,
            TelemetryProtocolV1.JobReservedStartGameTimeOffset,
            TelemetryProtocolV1.JobDeliveryGameTimeOffset,
            TelemetryProtocolV1.JobRemainingDeliveryTimeOffset,
            TelemetryProtocolV1.JobReservedFlagsOffset,
            TelemetryProtocolV1.WearEngineOffset,
            TelemetryProtocolV1.WearTransmissionOffset,
            TelemetryProtocolV1.WearCabinOffset,
            TelemetryProtocolV1.WearChassisOffset,
            TelemetryProtocolV1.WearWheelsOffset,
            TelemetryProtocolV1.VehicleReservedFlags0Offset,
            TelemetryProtocolV1.VehicleReservedFlags1Offset,
            TelemetryProtocolV1.VehicleWiperLevelOffset,
            TelemetryProtocolV1.VehicleRetarderLevelOffset,
            TelemetryProtocolV1.VehicleBrakeAirPressurePascalsOffset,
            TelemetryProtocolV1.VehicleOilPressurePascalsOffset,
            TelemetryProtocolV1.VehicleOilTemperatureOffset,
            TelemetryProtocolV1.VehicleWaterTemperatureOffset,
            TelemetryProtocolV1.VehicleBatteryVoltageOffset,
            TelemetryProtocolV1.OdometerTruckMetresOffset,
        ];

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Minor_1_places_the_world_block_in_the_formerly_reserved_tail()
    {
        Assert.Equal(TelemetryProtocolV1.SnapshotTrailerArrayEnd, TelemetryProtocolV1.SnapshotWorldOffset);
        Assert.Equal(7_168, TelemetryProtocolV1.SnapshotWorldOffset);
        Assert.Equal(64, TelemetryProtocolV1.SnapshotWorldSize);
        Assert.True(
            TelemetryProtocolV1.SnapshotWorldOffset + TelemetryProtocolV1.SnapshotWorldSize
                <= TelemetryProtocolV1.MinimumCompatibleSnapshotSize);
        Assert.Equal(
            [0, 8, 16, 24, 28, 32, 36, 40],
            new[]
            {
                TelemetryProtocolV1.WorldPositionXOffset,
                TelemetryProtocolV1.WorldPositionYOffset,
                TelemetryProtocolV1.WorldPositionZOffset,
                TelemetryProtocolV1.WorldHeadingOffset,
                TelemetryProtocolV1.WorldPitchOffset,
                TelemetryProtocolV1.WorldRollOffset,
                TelemetryProtocolV1.WorldRestStopMinutesOffset,
                TelemetryProtocolV1.WorldReservedOffset,
            });
        Assert.Equal(1UL << 31, (ulong)SnapshotValidity.WorldPlacement);
        Assert.Equal(1UL << 32, (ulong)SnapshotValidity.RestStop);
    }

    [Fact]
    public void Compatibility_minimums_are_explicit()
    {
        Assert.Equal(0x0045_5543_4C55_4148UL, TelemetryProtocolV1.MagicLittleEndian);
        Assert.Equal(40, TelemetryProtocolV1.MinimumIdentityPrefixSize);
        Assert.Equal(256, TelemetryProtocolV1.MinimumCompatibleHeaderSize);
        Assert.Equal(8_192, TelemetryProtocolV1.MinimumCompatibleSnapshotSize);
        Assert.Equal(256, TelemetryProtocolV1.MinimumCompatibleEventRecordSize);
    }

    [Fact]
    public void Availability_and_state_masks_use_distinct_stable_bits()
    {
        ulong[] snapshotValidity = Enum.GetValues<SnapshotValidity>().Skip(1).Select(value => (ulong)value).ToArray();
        ulong[] snapshotState = Enum.GetValues<SnapshotState>().Skip(1).Select(value => (ulong)value).ToArray();
        ulong[] trailerValidity = Enum.GetValues<TrailerValidity>().Skip(1).Select(value => (ulong)value).ToArray();
        ulong[] trailerState = Enum.GetValues<TrailerState>().Skip(1).Select(value => (ulong)value).ToArray();
        ulong[] eventValidity = Enum.GetValues<EventValidity>().Skip(1).Select(value => (ulong)value).ToArray();

        Assert.Equal(Enumerable.Range(0, 33).Select(bit => 1UL << bit), snapshotValidity);
        Assert.Equal(Enumerable.Range(0, 21).Select(bit => 1UL << bit), snapshotState);
        Assert.Equal(Enumerable.Range(0, 12).Select(bit => 1UL << bit), trailerValidity);
        Assert.Equal([1UL], trailerState);
        Assert.Equal(Enumerable.Range(0, 8).Select(bit => 1UL << bit), eventValidity);
    }
}
