using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Text;
using HaulCue.Core;
using HaulCue.Telemetry.Protocol;

namespace HaulCue.Telemetry.Tests;

public sealed class ProtocolTelemetryFeedTests
{
    [Fact]
    public void Protocol_reader_exposes_the_complete_valid_snapshot_and_all_ten_trailers()
    {
        var frame = LoadFixture("happy-path");
        var validity = SnapshotValidity.GameIdentity
            | SnapshotValidity.GameTime
            | SnapshotValidity.Speed
            | SnapshotValidity.EngineRpm
            | SnapshotValidity.Gear
            | SnapshotValidity.CruiseControl
            | SnapshotValidity.DrivingInputs
            | SnapshotValidity.Acceleration
            | SnapshotValidity.FuelAmount
            | SnapshotValidity.FuelCapacity
            | SnapshotValidity.FuelConsumption
            | SnapshotValidity.FuelRange
            | SnapshotValidity.AdBlue
            | SnapshotValidity.NavigationDistance
            | SnapshotValidity.NavigationTime
            | SnapshotValidity.NavigationSpeedLimit
            | SnapshotValidity.JobIdentity
            | SnapshotValidity.JobSchedule
            | SnapshotValidity.JobEconomics
            | SnapshotValidity.Cargo
            | SnapshotValidity.WearEngine
            | SnapshotValidity.WearTransmission
            | SnapshotValidity.WearCabin
            | SnapshotValidity.WearChassis
            | SnapshotValidity.WearWheels
            | SnapshotValidity.StateFlags
            | SnapshotValidity.VehicleIndicators
            | SnapshotValidity.TruckOdometer
            | SnapshotValidity.TruckIdentity
            | SnapshotValidity.ProfileSession
            | SnapshotValidity.TrailerList;
        WriteU64(frame, TelemetryProtocolV1.HeaderSnapshotValidityLowOffset, (ulong)validity);
        var snapshot = TelemetryProtocolV1.SnapshotOffset;
        WriteU64(frame, snapshot + TelemetryProtocolV1.SnapshotGameTimeOffset, 12_345);
        WriteU64(
            frame,
            snapshot + TelemetryProtocolV1.SnapshotStateLowOffset,
            (ulong)(SnapshotState.JobActive
                | SnapshotState.EngineEnabled
                | SnapshotState.CruiseControlActive
                | SnapshotState.LightLowBeam
                | SnapshotState.BlinkerLeft
                | SnapshotState.TrailerAttached));
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotDrivingOffset + TelemetryProtocolV1.DrivingEngineRpmOffset, 1_250);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotDrivingOffset + TelemetryProtocolV1.DrivingEngineRpmMaxOffset, 2_500);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotDrivingOffset + TelemetryProtocolV1.DrivingCruiseSpeedOffset, 25);
        WriteI32(frame, snapshot + TelemetryProtocolV1.SnapshotDrivingOffset + TelemetryProtocolV1.DrivingSelectedGearOffset, 8);
        WriteI32(frame, snapshot + TelemetryProtocolV1.SnapshotDrivingOffset + TelemetryProtocolV1.DrivingDisplayedGearOffset, 7);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotFuelOffset + TelemetryProtocolV1.FuelAmountOffset, 300);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotFuelOffset + TelemetryProtocolV1.FuelCapacityOffset, 600);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotFuelOffset + TelemetryProtocolV1.FuelEstimatedRangeOffset, 1_000_000);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotNavigationOffset + TelemetryProtocolV1.NavigationRemainingDistanceOffset, 50_000);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotNavigationOffset + TelemetryProtocolV1.NavigationRemainingTimeOffset, 3_600);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotJobOffset + TelemetryProtocolV1.JobCargoDamageOffset, 0.12);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotWearOffset + TelemetryProtocolV1.WearEngineOffset, 0.04);
        WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotOdometerOffset + TelemetryProtocolV1.OdometerTruckMetresOffset, 123_456);
        WriteUtf8(frame, snapshot + TelemetryProtocolV1.SnapshotTruckMakeOffset, TelemetryProtocolV1.Utf8LongCapacity, "Scania", false);
        WriteUtf8(frame, snapshot + TelemetryProtocolV1.SnapshotCargoNameOffset, TelemetryProtocolV1.Utf8LongCapacity, "Medikamente", false);
        WriteU32(frame, snapshot + TelemetryProtocolV1.SnapshotTrailerCountOffset, 10);
        for (var index = 0; index < 10; index++)
        {
            var trailer = snapshot + TelemetryProtocolV1.SnapshotTrailerArrayOffset + (index * TelemetryProtocolV1.TrailerRecordSize);
            WriteU32(frame, trailer + TelemetryProtocolV1.TrailerStructureSizeOffset, TelemetryProtocolV1.TrailerRecordSize);
            WriteU32(frame, trailer + TelemetryProtocolV1.TrailerIndexOffset, index);
            WriteU64(frame, trailer + TelemetryProtocolV1.TrailerValidityOffset, (ulong)(TrailerValidity.Present | TrailerValidity.AttachmentState | TrailerValidity.Identity));
            WriteU64(frame, trailer + TelemetryProtocolV1.TrailerStateOffset, (ulong)TrailerState.Attached);
            WriteUtf8(frame, trailer + TelemetryProtocolV1.TrailerIdOffset, TelemetryProtocolV1.Utf8ShortCapacity, $"trailer-{index}", index == 9);
        }

        var result = ProtocolFrameReader.Read(frame);

        var actual = Assert.IsType<TelemetrySnapshot>(result.Snapshot);
        Assert.Equal(12_345, actual.GameTimeMinutes);
        Assert.Equal(1_250, actual.Driving?.EngineRpm);
        Assert.Equal(8, actual.Driving?.SelectedGear);
        Assert.Equal(300, actual.Fuel?.AmountLitres);
        Assert.Equal(50_000, actual.Navigation?.RemainingDistanceMetres);
        Assert.True(actual.Job?.IsActive);
        Assert.Equal("Medikamente", actual.Job?.CargoName?.Value);
        Assert.Equal(0.04, actual.Wear?.EngineRatio);
        Assert.True(actual.Vehicle?.State?.HasFlag(VehicleState.LowBeam));
        Assert.True(actual.Vehicle?.State?.HasFlag(VehicleState.LeftBlinker));
        Assert.Equal("Scania", actual.TruckIdentity?.Make?.Value);
        Assert.Equal(10, actual.Trailers?.Count);
        Assert.Equal("trailer-9", actual.Trailers?[9].Id?.Value);
        Assert.True(actual.Trailers?[9].Id?.IsTruncated);
    }

    [Fact]
    public void Missing_game_identity_is_rejected_before_domain_data_is_exposed()
    {
        var frame = LoadFixture("happy-path");
        ClearValidity(frame, SnapshotValidity.GameIdentity);

        var result = ProtocolFrameReader.Read(frame);

        Assert.Equal(ProtocolReadError.InvalidFrame, result.Error);
        Assert.Null(result.Snapshot);
    }

    [Fact]
    public void Invalid_trailer_index_is_rejected_without_throwing()
    {
        var frame = LoadFixture("happy-path");
        var snapshot = TelemetryProtocolV1.SnapshotOffset;
        var trailer = snapshot + TelemetryProtocolV1.SnapshotTrailerArrayOffset;
        WriteU32(frame, snapshot + TelemetryProtocolV1.SnapshotTrailerCountOffset, 1);
        WriteU32(
            frame,
            trailer + TelemetryProtocolV1.TrailerStructureSizeOffset,
            TelemetryProtocolV1.TrailerRecordSize);
        BinaryPrimitives.WriteUInt32LittleEndian(
            frame.AsSpan(trailer + TelemetryProtocolV1.TrailerIndexOffset),
            uint.MaxValue);
        WriteU64(
            frame,
            trailer + TelemetryProtocolV1.TrailerValidityOffset,
            (ulong)TrailerValidity.Present);

        var result = ProtocolFrameReader.Read(frame);

        Assert.Equal(ProtocolReadError.InvalidFrame, result.Error);
        Assert.Null(result.Snapshot);
    }

    [Fact]
    public void Out_of_range_driving_inputs_invalidate_the_entire_input_group()
    {
        var frame = LoadFixture("happy-path");
        var driving = TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotDrivingOffset;
        SetValidity(frame, SnapshotValidity.DrivingInputs);
        WriteF64(frame, driving + TelemetryProtocolV1.DrivingSteeringInputOffset, 0.25);
        WriteF64(frame, driving + TelemetryProtocolV1.DrivingThrottleInputOffset, 1.5);
        WriteF64(frame, driving + TelemetryProtocolV1.DrivingBrakeInputOffset, 0.2);
        WriteF64(frame, driving + TelemetryProtocolV1.DrivingClutchInputOffset, 0);

        var result = ProtocolFrameReader.Read(frame);

        Assert.Null(result.Snapshot?.Driving?.SteeringInput);
        Assert.Null(result.Snapshot?.Driving?.ThrottleInput);
        Assert.Null(result.Snapshot?.Driving?.BrakeInput);
        Assert.Null(result.Snapshot?.Driving?.ClutchInput);
    }

    [Fact]
    public void Active_job_is_derived_only_from_valid_job_identity()
    {
        var result = ProtocolFrameReader.Read(LoadFixture("happy-path"));

        Assert.True(result.Snapshot?.Job?.IsActive);
    }

    [Theory]
    [InlineData(true, "Kein aktiver Auftrag.", "No active job.")]
    [InlineData(false, "Auftragsdaten nicht verfügbar.", "Job data unavailable.")]
    public void Job_query_preserves_the_protocol_distinction_between_absent_and_unknown(
        bool identityKnown, string german, string english)
    {
        var frame = LoadFixture("happy-path");
        var stateOffset = TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotStateLowOffset;
        var state = BinaryPrimitives.ReadUInt64LittleEndian(frame.AsSpan(stateOffset));
        WriteU64(frame, stateOffset, state & ~(ulong)SnapshotState.JobActive);
        if (identityKnown) SetValidity(frame, SnapshotValidity.JobIdentity);
        else ClearValidity(frame, SnapshotValidity.JobIdentity);
        var result = ProtocolFrameReader.Read(frame);
        var snapshot = Assert.IsType<TelemetrySnapshot>(result.Snapshot);
        Assert.Equal(german, CommandHandler.Execute(HotkeyCommand.Job, snapshot, OutputLanguage.German).Text);
        Assert.Equal(english, CommandHandler.Execute(HotkeyCommand.Job, snapshot, OutputLanguage.English).Text);
    }

    [Fact]
    public void Planned_navigation_distance_uses_job_schedule_validity()
    {
        var navigationOnly = LoadFixture("happy-path");
        var jobScheduleOnly = LoadFixture("happy-path");
        var plannedDistanceOffset = TelemetryProtocolV1.SnapshotOffset
            + TelemetryProtocolV1.SnapshotNavigationOffset
            + TelemetryProtocolV1.NavigationPlannedDistanceOffset;
        WriteF64(navigationOnly, plannedDistanceOffset, 1_200_000);
        WriteF64(jobScheduleOnly, plannedDistanceOffset, 1_200_000);
        SetValidity(navigationOnly, SnapshotValidity.NavigationDistance);
        ClearValidity(navigationOnly, SnapshotValidity.JobSchedule);
        SetValidity(jobScheduleOnly, SnapshotValidity.JobSchedule);
        ClearValidity(jobScheduleOnly, SnapshotValidity.NavigationDistance);

        var withoutSchedule = ProtocolFrameReader.Read(navigationOnly);
        var withSchedule = ProtocolFrameReader.Read(jobScheduleOnly);

        Assert.Null(withoutSchedule.Snapshot?.Navigation?.PlannedDistanceMetres);
        Assert.Equal(1_200_000, withSchedule.Snapshot?.Navigation?.PlannedDistanceMetres);
    }

    [Fact]
    public void Protocol_reader_returns_ordered_lossless_gameplay_events()
    {
        var frame = LoadFixture("happy-path");
        var delivered = TelemetryProtocolV1.EventRingOffset
            + (checked((int)((65UL - 1) % TelemetryProtocolV1.EventCapacity)) * TelemetryProtocolV1.EventRecordSize);
        var connected = TelemetryProtocolV1.EventRingOffset
            + (checked((int)((66UL - 1) % TelemetryProtocolV1.EventCapacity)) * TelemetryProtocolV1.EventRecordSize);
        WriteU64(frame, delivered + TelemetryProtocolV1.EventValidityOffset, (ulong)EventValidity.Text);
        WriteU64(
            frame,
            connected + TelemetryProtocolV1.EventValidityOffset,
            (ulong)(EventValidity.Text | EventValidity.TrailerIndex));

        var result = ProtocolFrameReader.Read(frame);

        Assert.Equal(64, result.Events.Count);
        Assert.Equal(Enumerable.Range(3, 64).Select(value => (ulong)value), result.Events.Select(value => value.Id));
        Assert.Equal(GameplayEventType.JobDelivered, result.Events[^2].Type);
        Assert.Equal("München → Köln", result.Events[^2].Text?.Value);
        Assert.Equal(GameplayEventType.TrailerConnected, result.Events[^1].Type);
        Assert.Equal(0, result.Events[^1].TrailerIndex);
    }

    [Fact]
    public void Newer_minor_reader_uses_the_announced_event_ring_layout()
    {
        var current = LoadFixture("happy-path");
        const int newerEventOffset = 8_704;
        const int newerEventRecordSize = 320;
        const int newerEventCapacity = 65;
        var frame = new byte[newerEventOffset + (newerEventRecordSize * newerEventCapacity)];
        current.AsSpan(0, TelemetryProtocolV1.EventRingOffset).CopyTo(frame);
        BinaryPrimitives.WriteUInt16LittleEndian(
            frame.AsSpan(TelemetryProtocolV1.HeaderMinorOffset),
            TelemetryProtocolV1.MinorVersion + 1);
        WriteU32(frame, TelemetryProtocolV1.HeaderFrameSizeOffset, frame.Length);
        WriteU32(frame, TelemetryProtocolV1.HeaderEventRingOffsetOffset, newerEventOffset);
        WriteU32(frame, TelemetryProtocolV1.HeaderEventRecordSizeOffset, newerEventRecordSize);
        WriteU32(frame, TelemetryProtocolV1.HeaderEventCapacityOffset, newerEventCapacity);

        for (ulong eventId = 3; eventId <= 66; eventId++)
        {
            var currentSlot = checked((int)((eventId - 1) % TelemetryProtocolV1.EventCapacity));
            var currentOffset = TelemetryProtocolV1.EventRingOffset
                + (currentSlot * TelemetryProtocolV1.EventRecordSize);
            var newerSlot = checked((int)((eventId - 1) % newerEventCapacity));
            var newerOffset = newerEventOffset + (newerSlot * newerEventRecordSize);
            current.AsSpan(currentOffset, TelemetryProtocolV1.EventRecordSize)
                .CopyTo(frame.AsSpan(newerOffset));
        }

        var result = ProtocolFrameReader.Read(frame);

        Assert.Null(result.Error);
        Assert.Equal(64, result.Events.Count);
        Assert.Equal(3UL, result.Events[0].Id);
        Assert.Equal(66UL, result.Events[^1].Id);
        Assert.Equal(GameplayEventType.JobDelivered, result.Events[^2].Type);
        Assert.Equal(GameplayEventType.TrailerConnected, result.Events[^1].Type);
    }

    [Fact]
    public void Invalid_utf8_is_contained_to_its_field_and_never_replaced()
    {
        var invalidCargo = ProtocolFrameReader.Read(LoadFixture("invalid-utf8"));
        var invalidTrailer = ProtocolFrameReader.Read(LoadFixture("invalid-short-utf8"));

        Assert.Null(invalidCargo.Snapshot?.Job?.CargoName);
        Assert.Null(invalidTrailer.Snapshot?.Trailers?[0].Id);
        Assert.NotNull(invalidCargo.Snapshot);
        Assert.NotNull(invalidTrailer.Snapshot);
    }

    [Fact]
    public async Task Writer_overflow_without_a_reader_gap_publishes_the_next_event()
    {
        var first = LoadFixture("happy-path");
        var second = NextFrame(first, 44, 23, null);
        WriteU64(second, TelemetryProtocolV1.HeaderOldestEventIdOffset, 4);
        WriteU64(second, TelemetryProtocolV1.HeaderNewestEventIdOffset, 67);
        WriteU64(second, TelemetryProtocolV1.HeaderPublishedEventCountOffset, 67);
        WriteU64(
            second,
            TelemetryProtocolV1.HeaderEventOverflowCountOffset,
            BinaryPrimitives.ReadUInt64LittleEndian(
                first.AsSpan(TelemetryProtocolV1.HeaderEventOverflowCountOffset)) + 1);
        var eventOffset = TelemetryProtocolV1.EventRingOffset
            + (checked((int)((67UL - 1) % TelemetryProtocolV1.EventCapacity)) * TelemetryProtocolV1.EventRecordSize);
        WriteU32(second, eventOffset + TelemetryProtocolV1.EventStructureSizeOffset, TelemetryProtocolV1.EventRecordSize);
        BinaryPrimitives.WriteUInt16LittleEndian(
            second.AsSpan(eventOffset + TelemetryProtocolV1.EventTypeOffset),
            (ushort)TelemetryEventType.JobCancelled);
        WriteU64(second, eventOffset + TelemetryProtocolV1.EventIdOffset, 67);
        WriteU64(second, eventOffset + TelemetryProtocolV1.EventMonotonicTimestampOffset, 67_000_000);
        WriteU64(second, eventOffset + TelemetryProtocolV1.EventValidityOffset, (ulong)EventValidity.Integer0);
        BinaryPrimitives.WriteInt64LittleEndian(
            second.AsSpan(eventOffset + TelemetryProtocolV1.EventInteger0Offset),
            -2_500);
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource([first, second]));

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        Assert.True(await updates.MoveNextAsync());
        Assert.Empty(updates.Current.Events);
        Assert.Equal(TelemetryUpdateKind.Baseline, updates.Current.Kind);
        Assert.True(await updates.MoveNextAsync());
        var gameplayEvent = Assert.Single(updates.Current.Events);
        Assert.Equal(TelemetryUpdateKind.Continuous, updates.Current.Kind);
        Assert.Equal(67UL, gameplayEvent.Id);
        Assert.Equal(GameplayEventType.JobCancelled, gameplayEvent.Type);
        Assert.Equal(-2_500, gameplayEvent.Integer0);
    }

    [Theory]
    [InlineData("happy-path", null)]
    [InlineData("safe-minor", null)]
    [InlineData("sequence-odd", ProtocolReadError.Updating)]
    [InlineData("unknown-major", ProtocolReadError.UnsupportedMajor)]
    [InlineData("corrupt-magic", ProtocolReadError.InvalidFrame)]
    [InlineData("unsafe-minor-size", ProtocolReadError.UnsafeLayout)]
    [InlineData("corrupt-snapshot-structure", ProtocolReadError.InvalidFrame)]
    [InlineData("corrupt-event-structure", ProtocolReadError.InvalidFrame)]
    [InlineData("event-slot-mismatch", null)]
    [InlineData("truncated-frame", ProtocolReadError.FrameTooShort)]
    public void Protocol_reader_accepts_only_safe_stable_frames(
        string fixture,
        ProtocolReadError? expectedError)
    {
        var result = ProtocolFrameReader.Read(LoadFixture(fixture));

        Assert.Equal(expectedError, result.Error);
        Assert.Equal(expectedError is null, result.Snapshot is not null);
        if (expectedError is null)
        {
            Assert.Equal(22.5, result.Snapshot!.SpeedMetresPerSecond);
            Assert.Equal(TelemetryStatus.Live, result.Snapshot.Status);
            Assert.NotNull(result.Metadata);
        }
    }

    [Fact]
    public void Protocol_reader_honors_pause_and_value_validity()
    {
        var paused = LoadFixture("happy-path");
        WriteU64(paused, TelemetryProtocolV1.HeaderWriterStateOffset, 5);
        WriteU64(
            paused,
            TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotStateLowOffset,
            (ulong)SnapshotState.GamePaused);

        var pausedResult = ProtocolFrameReader.Read(paused);
        var missingResult = ProtocolFrameReader.Read(LoadFixture("missing-value-validity"));

        Assert.Equal(TelemetryStatus.Paused, pausedResult.Snapshot!.Status);
        Assert.Null(missingResult.Snapshot!.SpeedMetresPerSecond);
    }

    [Theory]
    [InlineData("unknown-major", ProtocolReadError.UnsupportedMajor, 2, 0)]
    [InlineData("unsafe-minor-size", ProtocolReadError.UnsafeLayout, 1, 2)]
    public void Protocol_reader_reports_the_found_version_for_incompatible_frames(
        string fixture,
        ProtocolReadError expectedError,
        ushort expectedMajor,
        ushort expectedMinor)
    {
        var result = ProtocolFrameReader.Read(LoadFixture(fixture));

        Assert.Equal(expectedError, result.Error);
        Assert.Equal(
            new TelemetryProtocolVersion(expectedMajor, expectedMinor),
            result.FoundVersion);
        Assert.Null(result.Snapshot);
    }

    [Fact]
    public void Truncated_newer_minor_is_incompatible_instead_of_looking_like_a_missing_plugin()
    {
        var extended = LoadFixture("safe-minor");
        var currentReaderCapacity = extended[..TelemetryProtocolV1.FrameSize];

        var result = ProtocolFrameReader.Read(currentReaderCapacity);

        Assert.Equal(ProtocolReadError.UnsafeLayout, result.Error);
        Assert.Equal(new TelemetryProtocolVersion(1, 2), result.FoundVersion);
    }

    [Fact]
    public void Incompatible_writer_state_never_exposes_domain_values()
    {
        var frame = OdometerFrame(
            LoadFixture("happy-path"),
            sequence: 42,
            timestampNanoseconds: 1_000_000_000,
            odometerMetres: 123_456.5,
            profileSession: 7);
        WriteU64(
            frame,
            TelemetryProtocolV1.HeaderWriterStateOffset,
            (ulong)TelemetryWriterState.SdkVersionIncompatible);

        var result = ProtocolFrameReader.Read(frame);

        Assert.Null(result.Error);
        Assert.Null(result.Snapshot);
        Assert.Null(result.Metadata);
        Assert.Equal(
            TelemetryConnectionFailureKind.UnsupportedEnvironment,
            result.Failure?.Kind);
    }

    [Fact]
    public void Header_environment_incompatibility_short_circuits_before_snapshot_fields()
    {
        var frame = LoadFixture("happy-path");
        WriteU64(
            frame,
            TelemetryProtocolV1.HeaderWriterStateOffset,
            (ulong)TelemetryWriterState.UnsupportedGame);
        Array.Clear(
            frame,
            TelemetryProtocolV1.SnapshotOffset,
            frame.Length - TelemetryProtocolV1.SnapshotOffset);

        var result = ProtocolFrameReader.Read(frame);

        Assert.Null(result.Error);
        Assert.Null(result.Snapshot);
        Assert.Null(result.Metadata);
        Assert.Equal(
            TelemetryConnectionFailureKind.UnsupportedEnvironment,
            result.Failure?.Kind);
        Assert.Equal(TelemetryProtocolVersion.Supported, result.FoundVersion);
    }

    [Fact]
    public void Foreign_game_identity_short_circuits_before_remaining_snapshot_fields()
    {
        var frame = LoadFixture("happy-path");
        var validity = BinaryPrimitives.ReadUInt64LittleEndian(
            frame.AsSpan(TelemetryProtocolV1.HeaderSnapshotValidityLowOffset));
        WriteU64(
            frame,
            TelemetryProtocolV1.HeaderSnapshotValidityLowOffset,
            validity | (ulong)SnapshotValidity.GameIdentity);
        BinaryPrimitives.WriteUInt16LittleEndian(
            frame.AsSpan(
                TelemetryProtocolV1.SnapshotOffset
                    + TelemetryProtocolV1.SnapshotGameIdOffset),
            ushort.MaxValue);
        WriteU64(
            frame,
            TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotStateLowOffset,
            ulong.MaxValue);

        var result = ProtocolFrameReader.Read(frame);

        Assert.Null(result.Error);
        Assert.Null(result.Snapshot);
        Assert.Null(result.Metadata);
        Assert.Equal(
            TelemetryConnectionFailureKind.UnsupportedEnvironment,
            result.Failure?.Kind);
        Assert.Equal(TelemetryProtocolVersion.Supported, result.FoundVersion);
    }

    [Theory]
    [InlineData(123_456.5, 123_456.5)]
    [InlineData(-1, null)]
    [InlineData(double.NaN, null)]
    [InlineData(double.PositiveInfinity, null)]
    public void Protocol_reader_exposes_only_valid_nonnegative_odometer_values(
        double value,
        double? expected)
    {
        var frame = OdometerFrame(
            LoadFixture("happy-path"),
            sequence: 42,
            timestampNanoseconds: 5_000_000_000,
            odometerMetres: value,
            profileSession: 1001);

        var result = ProtocolFrameReader.Read(frame);

        Assert.Null(result.Error);
        Assert.Equal(expected, result.Snapshot!.TruckOdometerMetres);
    }

    [Theory]
    [InlineData("happy-path", true)]
    [InlineData("safe-minor", true)]
    [InlineData("invalid-utf8", true)]
    [InlineData("invalid-utf8-length", true)]
    [InlineData("invalid-utf8-flags", true)]
    [InlineData("invalid-utf8-truncated-without-valid", true)]
    [InlineData("invalid-short-utf8", true)]
    [InlineData("missing-value-validity", true)]
    [InlineData("missing-trailer-presence", true)]
    [InlineData("event-id-max", true)]
    [InlineData("sequence-odd", false)]
    [InlineData("unknown-major", false)]
    [InlineData("unsafe-minor-size", false)]
    [InlineData("unsafe-minor-zero-capacity", false)]
    [InlineData("corrupt-magic", false)]
    [InlineData("truncated-frame", false)]
    [InlineData("truncated-sequence", false)]
    [InlineData("truncated-snapshot", false)]
    [InlineData("truncated-event-ring", false)]
    [InlineData("corrupt-offset", false)]
    [InlineData("event-slot-mismatch", true)]
    [InlineData("corrupt-snapshot-structure", false)]
    [InlineData("corrupt-event-structure", false)]
    [InlineData("corrupt-trailer-count", false)]
    [InlineData("corrupt-trailer-structure", false)]
    public void Production_reader_matches_the_shared_fixture_safety_boundary(
        string fixture,
        bool accepted)
    {
        var result = ProtocolFrameReader.Read(LoadFixture(fixture));

        Assert.Equal(accepted, result.Error is null);
        Assert.Equal(accepted, result.Snapshot is not null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Script_and_replay_sources_share_the_public_feed_contract(bool replay)
    {
        var first = LoadFixture("happy-path");
        var second = NextFrame(first, 44, 10, null);
        var reconnected = NextFrame(first, 2, -2, 0x9988_7766_5544_3322);
        IProtocolFrameSource source = replay
            ? new ReplayFrameSource([first, second, reconnected])
            : new ScriptFrameSource([first, second, reconnected]);
        using var telemetry = new ProtocolTelemetryFeed(source);

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        var observed = new List<TelemetryUpdate>();
        for (var index = 0; index < 3; index++)
        {
            Assert.True(await updates.MoveNextAsync());
            observed.Add(updates.Current);
        }

        Assert.Equal(
            [TelemetryUpdateKind.Baseline, TelemetryUpdateKind.Continuous, TelemetryUpdateKind.Baseline],
            observed.Select(update => update.Kind));
        Assert.Equal([1L, 2L, 3L], observed.Select(update => update.Snapshot.Revision));
        Assert.Equal([22.5, 10, -2], observed.Select(update => update.Snapshot.SpeedMetresPerSecond));
        Assert.Equal(observed[^1].Snapshot, telemetry.Current);
    }

    [Fact]
    public void Invalid_or_updating_frames_never_replace_the_last_valid_current_state()
    {
        var valid = LoadFixture("happy-path");
        var invalid = LoadFixture("corrupt-magic");
        var updating = LoadFixture("sequence-odd");
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource([valid, invalid, updating]));

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        var accepted = telemetry.Current;
        Assert.Equal(TelemetryPollResult.InvalidFrame, telemetry.Poll().Result);
        Assert.Equal(accepted, telemetry.Current);
        Assert.Equal(TelemetryPollResult.Updating, telemetry.Poll().Result);
        Assert.Equal(accepted, telemetry.Current);
    }

    [Fact]
    public void Duplicate_or_regressed_sequences_from_the_same_writer_are_ignored()
    {
        var first = LoadFixture("happy-path");
        var duplicate = NextFrame(first, 42, 99, null);
        var regressed = NextFrame(first, 40, 88, null);
        using var telemetry = new ProtocolTelemetryFeed(
            new ScriptFrameSource([first, duplicate, regressed]));

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        var accepted = telemetry.Current;
        Assert.Equal(TelemetryPollResult.NoChange, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.NoChange, telemetry.Poll().Result);

        Assert.Equal(accepted, telemetry.Current);
        Assert.Equal(1, telemetry.Current.Revision);
        Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);
    }

    [Fact]
    public async Task Profile_change_is_published_as_a_new_baseline()
    {
        var first = NextFrame(LoadFixture("happy-path"), 42, 22.5, null);
        var unidentified = NextFrame(first, 44, 23, null);
        var second = NextFrame(unidentified, 46, 24, null);
        WriteU64(
            first,
            TelemetryProtocolV1.HeaderSnapshotValidityLowOffset,
            BinaryPrimitives.ReadUInt64LittleEndian(
                first.AsSpan(TelemetryProtocolV1.HeaderSnapshotValidityLowOffset))
                | (ulong)SnapshotValidity.ProfileSession);
        WriteU64(
            second,
            TelemetryProtocolV1.HeaderSnapshotValidityLowOffset,
            BinaryPrimitives.ReadUInt64LittleEndian(
                second.AsSpan(TelemetryProtocolV1.HeaderSnapshotValidityLowOffset))
                | (ulong)SnapshotValidity.ProfileSession);
        WriteU64(
            first,
            TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotProfileSessionIdOffset,
            1001);
        WriteU64(
            second,
            TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotProfileSessionIdOffset,
            1002);
        using var telemetry = new ProtocolTelemetryFeed(
            new ScriptFrameSource([first, unidentified, second]));

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(TelemetryUpdateKind.Baseline, updates.Current.Kind);
        Assert.Equal(TelemetryBaselineReason.Startup, updates.Current.BaselineReason);
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(TelemetryUpdateKind.Continuous, updates.Current.Kind);
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(TelemetryUpdateKind.Baseline, updates.Current.Kind);
        Assert.Equal(TelemetryBaselineReason.ProfileChanged, updates.Current.BaselineReason);
    }

    [Fact]
    public async Task Event_gap_is_published_as_a_new_baseline()
    {
        var first = NextFrame(LoadFixture("happy-path"), 42, 22.5, null);
        var second = NextFrame(first, 44, 24, null);
        const ulong oldestEventId = 68;
        const ulong newestEventId = 131;
        PopulateEventRing(second, oldestEventId, newestEventId);
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource([first, second]));

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(TelemetryUpdateKind.Baseline, updates.Current.Kind);
        Assert.Equal(TelemetryBaselineReason.Startup, updates.Current.BaselineReason);
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(TelemetryUpdateKind.Baseline, updates.Current.Kind);
        Assert.Equal(TelemetryBaselineReason.DataGap, updates.Current.BaselineReason);
        Assert.Empty(updates.Current.Events);
    }

    [Fact]
    public async Task First_observed_event_range_starting_after_one_is_a_data_gap()
    {
        var first = NextFrame(LoadFixture("happy-path"), 42, 22.5, null);
        WriteU64(first, TelemetryProtocolV1.HeaderOldestEventIdOffset, 0);
        WriteU64(first, TelemetryProtocolV1.HeaderNewestEventIdOffset, 0);
        WriteU64(first, TelemetryProtocolV1.HeaderPublishedEventCountOffset, 0);
        WriteU64(first, TelemetryProtocolV1.HeaderEventOverflowCountOffset, 0);
        var second = NextFrame(first, 44, 24, null);
        PopulateEventRing(second, 2, 65);
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource([first, second]));

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        Assert.True(await updates.MoveNextAsync());
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(TelemetryUpdateKind.Baseline, updates.Current.Kind);
        Assert.Equal(TelemetryBaselineReason.DataGap, updates.Current.BaselineReason);
        Assert.Empty(updates.Current.Events);
    }

    [Fact]
    public async Task Regressed_event_ids_are_a_data_gap_and_are_never_replayed()
    {
        var first = NextFrame(LoadFixture("happy-path"), 42, 22.5, null);
        var second = NextFrame(first, 44, 24, null);
        WriteU64(second, TelemetryProtocolV1.HeaderNewestEventIdOffset, 65);
        WriteU64(second, TelemetryProtocolV1.HeaderPublishedEventCountOffset, 65);
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource([first, second]));

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        Assert.True(await updates.MoveNextAsync());
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(TelemetryUpdateKind.Baseline, updates.Current.Kind);
        Assert.Equal(TelemetryBaselineReason.DataGap, updates.Current.BaselineReason);
        Assert.Empty(updates.Current.Events);
    }

    [Fact]
    public async Task Event_slot_mismatch_is_a_data_gap_instead_of_an_invalid_snapshot()
    {
        var first = NextFrame(LoadFixture("happy-path"), 42, 22.5, null);
        var second = NextFrame(LoadFixture("event-slot-mismatch"), 44, 24, null);
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource([first, second]));

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        Assert.True(await updates.MoveNextAsync());
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(TelemetryUpdateKind.Baseline, updates.Current.Kind);
        Assert.Equal(TelemetryBaselineReason.DataGap, updates.Current.BaselineReason);
        Assert.Empty(updates.Current.Events);
    }

    [Fact]
    public void New_profile_and_writer_sessions_start_at_zero_without_carrying_paused_values()
    {
        var template = LoadFixture("happy-path");
        var initial = OdometerFrame(template, 42, 1_000_000_000, 1_000, 1001);
        var moved = OdometerFrame(initial, 44, 1_100_000_000, 1_005, 1001);
        var newProfile = OdometerFrame(moved, 46, 1_200_000_000, 9_000, 1002);
        SetPaused(newProfile);
        ClearValidity(newProfile, SnapshotValidity.Speed);
        var profileMoved = OdometerFrame(newProfile, 48, 1_300_000_000, 9_005, 1002);
        SetLive(profileMoved);
        var newWriter = OdometerFrame(
            profileMoved,
            sequence: 2,
            timestampNanoseconds: 500_000_000,
            odometerMetres: 2_000,
            profileSession: 1002,
            writerSession: 0x9988_7766_5544_3322);
        using var telemetry = new ProtocolTelemetryFeed(
            new ScriptFrameSource([initial, moved, newProfile, profileMoved, newWriter]));

        var observed = PollSnapshots(telemetry, 5);

        Assert.Equal([0, 5, 0, 5, 0], observed.Select(value => value.SessionDistanceMetres));
        Assert.Null(observed[2].SpeedMetresPerSecond);
        Assert.Equal(9_000, observed[2].TruckOdometerMetres);
    }

    [Fact]
    public void Short_mapping_loss_and_pause_preserve_the_session_distance()
    {
        var template = LoadFixture("happy-path");
        var initial = OdometerFrame(template, 42, 1_000_000_000, 1_000, 1001);
        var resumed = OdometerFrame(initial, 44, 2_000_000_000, 1_050, 1001);
        var paused = OdometerFrame(resumed, 46, 2_100_000_000, 5_000, 1001);
        SetPaused(paused);
        var afterPause = OdometerFrame(paused, 48, 2_200_000_000, 1_055, 1001);
        SetLive(afterPause);
        using var telemetry = new ProtocolTelemetryFeed(
            new IntermittentFrameSource([initial, null, resumed, paused, afterPause]));

        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(0, telemetry.Current.SessionDistanceMetres);
        Assert.Equal(TelemetryPollResult.Unavailable, telemetry.Poll().Result);
        Assert.Equal(0, telemetry.Current.SessionDistanceMetres);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(50, telemetry.Current.SessionDistanceMetres);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(50, telemetry.Current.SessionDistanceMetres);
        Assert.Equal(1_050, telemetry.Current.TruckOdometerMetres);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(55, telemetry.Current.SessionDistanceMetres);
    }

    [Fact]
    public void Regressed_teleported_and_invalid_odometer_samples_are_rebased_without_distance()
    {
        var template = LoadFixture("happy-path");
        byte[][] frames =
        [
            OdometerFrame(template, 42, 1_000_000_000, 1_000, 1001),
            OdometerFrame(template, 44, 1_100_000_000, 1_010, 1001),
            OdometerFrame(template, 46, 1_200_000_000, 900, 1001),
            OdometerFrame(template, 48, 1_300_000_000, 905, 1001),
            OdometerFrame(template, 50, 1_400_000_000, 5_000, 1001),
            OdometerFrame(template, 52, 1_500_000_000, 5_005, 1001),
            OdometerFrame(template, 54, 1_600_000_000, double.NaN, 1001),
            OdometerFrame(template, 56, 1_700_000_000, 5_010, 1001),
        ];
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource(frames));

        var observed = PollSnapshots(telemetry, frames.Length);

        Assert.Equal([0, 10, 10, 15, 15, 20, 20, 25],
            observed.Select(value => value.SessionDistanceMetres));
        Assert.Null(observed[6].TruckOdometerMetres);
    }

    [Fact]
    public void Coarse_odometer_steps_of_a_high_mileage_truck_still_count_as_session_distance()
    {
        // SCS reports truck.odometer as a 32-bit float in kilometres. From 262,144 km
        // the next representable value is 31.25 m away, so a truck at motorway speed
        // shows no change for about a second and then one 31.25 m step within 100 ms.
        const float startKilometres = 300_000f;
        var stepKilometres = MathF.BitIncrement(startKilometres) - startKilometres;
        Assert.Equal(0.03125f, stepKilometres);
        double Metres(int steps) => (double)(startKilometres + (steps * stepKilometres)) * 1_000d;
        var template = LoadFixture("happy-path");
        byte[][] frames =
        [
            OdometerFrame(template, 42, 1_000_000_000, Metres(0), 1001),
            OdometerFrame(template, 44, 1_100_000_000, Metres(0), 1001),
            OdometerFrame(template, 46, 1_200_000_000, Metres(1), 1001),
            OdometerFrame(template, 48, 1_300_000_000, Metres(1), 1001),
            OdometerFrame(template, 50, 1_400_000_000, Metres(2), 1001),
            // Two quanta within one sample exceed any drivable distance plus one quantum.
            OdometerFrame(template, 52, 1_500_000_000, Metres(4), 1001),
        ];
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource(frames));

        var observed = PollSnapshots(telemetry, frames.Length);

        Assert.Equal([0, 0, 31.25, 31.25, 62.5, 62.5],
            observed.Select(value => value.SessionDistanceMetres));
    }

    [Fact]
    public void Replaying_the_same_sequence_produces_the_same_session_distance()
    {
        var template = LoadFixture("happy-path");
        byte[][] frames =
        [
            OdometerFrame(template, 42, 1_000_000_000, 1_000, 1001),
            OdometerFrame(template, 44, 1_100_000_000, 1_010, 1001),
            OdometerFrame(template, 46, 1_200_000_000, 1_015, 1001),
        ];
        using var scripted = new ProtocolTelemetryFeed(new ScriptFrameSource(frames));
        using var replayed = new ProtocolTelemetryFeed(new ReplayFrameSource(frames));

        var scriptedDistances = PollSnapshots(scripted, frames.Length)
            .Select(value => value.SessionDistanceMetres);
        var replayedDistances = PollSnapshots(replayed, frames.Length)
            .Select(value => value.SessionDistanceMetres);

        Assert.Equal([0, 10, 15], scriptedDistances);
        Assert.Equal(scriptedDistances, replayedDistances);
    }

    [Fact]
    public void Process_exit_clears_all_payload_from_an_already_disconnected_snapshot()
    {
        var template = LoadFixture("happy-path");
        var initial = OdometerFrame(template, 42, 1_000_000_000, 1_000, 1001);
        var shuttingDown = OdometerFrame(initial, 44, 1_100_000_000, 1_010, 1001);
        ClearValidity(shuttingDown, SnapshotValidity.Speed);
        WriteU64(
            shuttingDown,
            TelemetryProtocolV1.HeaderWriterStateOffset,
            (ulong)(TelemetryWriterState.Initialized | TelemetryWriterState.ShuttingDown));
        var process = new MutableProcessDetector { IsRunning = true };
        using var telemetry = new ProtocolTelemetryFeed(
            new ScriptFrameSource([initial, shuttingDown]));
        var controller = new TelemetryConnectionController(telemetry, process, TimeProvider.System);

        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        Assert.Equal(TelemetryStatus.Disconnected, controller.Tick().Status);
        Assert.Null(telemetry.Current.SpeedMetresPerSecond);
        Assert.Equal(1_010, telemetry.Current.TruckOdometerMetres);
        Assert.Equal(10, telemetry.Current.SessionDistanceMetres);

        process.IsRunning = false;
        var disconnected = controller.Tick();

        Assert.Equal(TelemetryStatus.Disconnected, disconnected.Status);
        Assert.Null(telemetry.Current.SpeedMetresPerSecond);
        Assert.Null(telemetry.Current.TruckOdometerMetres);
        Assert.Equal(0, telemetry.Current.SessionDistanceMetres);
    }

    [Fact]
    public async Task Status_updates_are_not_lost_while_the_consumer_is_backlogged()
    {
        const int snapshotCount = 256;
        using var telemetry = new ProtocolTelemetryFeed(
            new IncrementingFrameSource(LoadFixture("happy-path")));
        var process = new MutableProcessDetector { IsRunning = true };
        var controller = new TelemetryConnectionController(telemetry, process, TimeProvider.System);

        for (var index = 0; index < snapshotCount; index++)
        {
            Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        }

        process.IsRunning = false;
        Assert.Equal(TelemetryStatus.Disconnected, controller.Tick().Status);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        var observed = new List<TelemetryUpdate>();
        for (var index = 0; index < snapshotCount + 1; index++)
        {
            Assert.True(await updates.MoveNextAsync());
            observed.Add(updates.Current);
        }

        Assert.Equal(snapshotCount + 1, observed.Count);
        Assert.Equal(Enumerable.Range(1, snapshotCount + 1).Select(value => (long)value),
            observed.Select(update => update.Snapshot.Revision));
        Assert.Equal(TelemetryUpdateKind.Status, observed[^1].Kind);
        Assert.Equal(TelemetryStatus.Disconnected, observed[^1].Snapshot.Status);
    }

    [Fact]
    public void Reading_current_is_synchronous_and_never_touches_the_frame_source()
    {
        var source = new ScriptFrameSource([LoadFixture("happy-path")]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
        Assert.Equal(1, source.ReadCount);

        for (var index = 0; index < 100; index++)
        {
            Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);
        }

        Assert.Equal(1, source.ReadCount);
    }

    [Fact]
    public void Game_exit_during_incomplete_plugin_initialization_releases_the_mapping()
    {
        var name = $"Local\\HaulCue.Tests.{Guid.NewGuid():N}";
        using var source = new SharedMemoryProtocolFrameSource(name);
        using var feed = new ProtocolTelemetryFeed(source);
        var process = new MutableProcessDetector { IsRunning = true };
        var controller = new TelemetryConnectionController(feed, process, TimeProvider.System);
        using (var mapping = MemoryMappedFile.CreateNew(name, TelemetryProtocolV1.FrameSize))
        using (var writer = mapping.CreateViewAccessor())
        {
            writer.Write(TelemetryProtocolV1.SequenceOffset, 1L);
            Assert.False(controller.Tick().ShouldExit);
        }

        process.IsRunning = false;
        Assert.Equal(TelemetryStatus.Disconnected, controller.Tick().Status);
        // No reader handle may keep a dead, half-initialized plugin alive.
        using var replacement = MemoryMappedFile.CreateNew(name, TelemetryProtocolV1.FrameSize);
        using var newWriter = replacement.CreateViewAccessor();
        var frame = LoadFixture("happy-path");
        newWriter.WriteArray(0, frame, 0, frame.Length);
        process.IsRunning = true;
        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        Assert.Equal(22.5, feed.Current.SpeedMetresPerSecond);
    }

    [Fact]
    public async Task Shared_memory_startup_restart_stress_delivers_only_coherent_frames_and_new_baselines()
    {
        var name = $"Local\\HaulCue.Tests.{Guid.NewGuid():N}";
        using var source = new SharedMemoryProtocolFrameSource(name);
        using var feed = new ProtocolTelemetryFeed(source);
        var process = new MutableProcessDetector();
        var controller = new TelemetryConnectionController(feed, process, TimeProvider.System);
        await using var updates = feed.Updates.GetAsyncEnumerator();
        for (var session = 1; session <= 100; session++)
        {
            using (var mapping = MemoryMappedFile.CreateNew(name, TelemetryProtocolV1.FrameSize))
            using (var writer = mapping.CreateViewAccessor())
            {
                process.IsRunning = true;
                var frame = LoadFixture("happy-path");
                WriteU64(frame, TelemetryProtocolV1.HeaderWriterSessionIdOffset, (ulong)session);
                for (var tick = 0; tick < 50; tick++)
                {
                    writer.Write(TelemetryProtocolV1.SequenceOffset, (long)(tick * 2 + 1));
                    Assert.False(controller.Tick().ShouldExit);
                    WriteU64(frame, TelemetryProtocolV1.HeaderSequenceOffset, (ulong)(tick * 2 + 2));
                    writer.WriteArray(0, frame, 0, frame.Length);
                    Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
                    Assert.True(await updates.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)));
                    Assert.Equal(22.5, updates.Current.Snapshot.SpeedMetresPerSecond);
                    Assert.Equal(tick == 0 ? TelemetryUpdateKind.Baseline : TelemetryUpdateKind.Continuous, updates.Current.Kind);
                }
            }
            process.IsRunning = false;
            Assert.Equal(TelemetryStatus.Disconnected, controller.Tick().Status);
            Assert.True(await updates.MoveNextAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.Null(updates.Current.Snapshot.SpeedMetresPerSecond);
        }
    }

    [Fact]
    public void Shared_memory_source_copies_only_an_even_stable_sequence()
    {
        var mappingName = $"Local\\HaulCue.Tests.{Guid.NewGuid():N}";
        var frame = LoadFixture("happy-path");
        using var mapping = MemoryMappedFile.CreateNew(mappingName, TelemetryProtocolV1.FrameSize);
        using var writer = mapping.CreateViewAccessor();
        writer.WriteArray(0, frame, 0, frame.Length);
        using var source = new SharedMemoryProtocolFrameSource(mappingName);
        var copy = new byte[TelemetryProtocolV1.FrameSize];

        Assert.Equal(ProtocolFrameSourceResult.Success, source.TryCopyFrame(copy));
        Assert.Equal(frame, copy);

        writer.Write(TelemetryProtocolV1.SequenceOffset, 43L);
        Assert.Equal(ProtocolFrameSourceResult.Updating, source.TryCopyFrame(copy));
    }

    [Fact]
    public void Windows_mapping_open_failure_retains_its_error_code_through_the_connection_boundary()
    {
        var name = $"Local\\HaulCue.Tests.{Guid.NewGuid():N}";
        using var collision = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        using var source = new SharedMemoryProtocolFrameSource(name);
        using var feed = new ProtocolTelemetryFeed(source);
        var controller = new TelemetryConnectionController(feed,
            new MutableProcessDetector { IsRunning = true }, TimeProvider.System);

        var result = controller.Tick();

        Assert.True(result.ShouldExit);
        Assert.Equal(TelemetryStatus.Failed, result.Status);
        Assert.NotNull(result.Failure);
        Assert.Equal(TelemetryConnectionFailureKind.BackendAccess, result.Failure.Kind);
        Assert.NotNull(result.Failure.ErrorCode);
        Assert.NotEqual(0, result.Failure.ErrorCode);
    }

    [Fact]
    public void Shared_memory_source_and_feed_accept_a_safe_larger_minor_frame()
    {
        var mappingName = $"Local\\HaulCue.Tests.{Guid.NewGuid():N}";
        var frame = LoadFixture("safe-minor");
        using var mapping = MemoryMappedFile.CreateNew(mappingName, frame.Length);
        using var writer = mapping.CreateViewAccessor();
        writer.WriteArray(0, frame, 0, frame.Length);
        using var source = new SharedMemoryProtocolFrameSource(mappingName);
        using var telemetry = new ProtocolTelemetryFeed(source);

        var result = telemetry.Poll();

        Assert.Equal(TelemetryPollResult.Published, result.Result);
        Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);
    }

    [Fact]
    public void Shared_memory_source_rejects_an_unbounded_announced_frame_size()
    {
        var mappingName = $"Local\\HaulCue.Tests.{Guid.NewGuid():N}";
        var frame = LoadFixture("happy-path");
        BinaryPrimitives.WriteUInt32LittleEndian(
            frame.AsSpan(TelemetryProtocolV1.HeaderFrameSizeOffset),
            uint.MaxValue);
        using var mapping = MemoryMappedFile.CreateNew(mappingName, frame.Length);
        using var writer = mapping.CreateViewAccessor();
        writer.WriteArray(0, frame, 0, frame.Length);
        using var source = new SharedMemoryProtocolFrameSource(mappingName);

        var result = source.TryCopyFrame(
            new byte[TelemetryProtocolV1.MaximumCompatibleFrameSize]);

        Assert.Equal(ProtocolFrameSourceResult.IncompatibleSize, result);
    }

    [Fact]
    public void Undersized_mapping_preserves_a_readable_protocol_identity_for_diagnostics()
    {
        var mappingName = $"Local\\HaulCue.Tests.{Guid.NewGuid():N}";
        using var mapping = MemoryMappedFile.CreateNew(
            mappingName,
            TelemetryProtocolV1.MinimumIdentityPrefixSize);
        using var writer = mapping.CreateViewAccessor();
        writer.Write(TelemetryProtocolV1.HeaderMagicOffset, TelemetryProtocolV1.MagicLittleEndian);
        writer.Write(TelemetryProtocolV1.HeaderMajorOffset, (ushort)2);
        writer.Write(TelemetryProtocolV1.HeaderMinorOffset, (ushort)7);
        using var source = new SharedMemoryProtocolFrameSource(mappingName);
        var destination = new byte[TelemetryProtocolV1.FrameSize];

        var result = source.TryCopyFrame(destination);

        Assert.Equal(ProtocolFrameSourceResult.IncompatibleSize, result);
        Assert.Equal(
            new TelemetryProtocolVersion(2, 7),
            Assert.IsAssignableFrom<IProtocolFrameSourceDiagnostics>(source).FoundVersion);
    }

    [Fact]
    public void Protocol_1_1_frame_exposes_world_placement_and_time_until_rest()
    {
        var result = ProtocolFrameReader.Read(LoadFixture("happy-path"));

        Assert.Null(result.Error);
        Assert.Equal(new TelemetryProtocolVersion(1, 1), result.FoundVersion);
        var world = result.Snapshot!.World;
        Assert.NotNull(world);
        Assert.Equal(-12_345.5, world.X);
        Assert.Equal(87.25, world.Y);
        Assert.Equal(6_789.125, world.Z);
        Assert.Equal(0.25, world.HeadingTurns);
        Assert.Equal(437, result.Snapshot.MinutesUntilRest);
    }

    [Fact]
    public void Frame_from_a_1_0_plugin_stays_compatible_and_has_no_world_placement()
    {
        var result = ProtocolFrameReader.Read(LoadFixture("legacy-minor-0"));

        Assert.Null(result.Error);
        Assert.Equal(new TelemetryProtocolVersion(1, 0), result.FoundVersion);
        Assert.Equal(22.5, result.Snapshot!.SpeedMetresPerSecond);
        Assert.Null(result.Snapshot.World);
        Assert.Null(result.Snapshot.MinutesUntilRest);
    }

    [Fact]
    public void A_1_0_frame_cannot_expose_world_data_through_formerly_reserved_bits()
    {
        var frame = LoadFixture("happy-path");
        BinaryPrimitives.WriteUInt16LittleEndian(
            frame.AsSpan(TelemetryProtocolV1.HeaderMinorOffset),
            0);

        var result = ProtocolFrameReader.Read(frame);

        Assert.Null(result.Error);
        Assert.Null(result.Snapshot!.World);
        Assert.Null(result.Snapshot.MinutesUntilRest);
    }

    [Theory]
    [InlineData(TelemetryProtocolV1.WorldPositionXOffset, double.NaN)]
    [InlineData(TelemetryProtocolV1.WorldPositionYOffset, double.PositiveInfinity)]
    [InlineData(TelemetryProtocolV1.WorldPositionZOffset, double.NegativeInfinity)]
    public void Non_finite_position_is_unavailable_instead_of_a_wrong_place(int fieldOffset, double value)
    {
        var frame = LoadFixture("happy-path");
        WriteF64(
            frame,
            TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotWorldOffset + fieldOffset,
            value);

        var result = ProtocolFrameReader.Read(frame);

        Assert.Null(result.Error);
        Assert.Null(result.Snapshot!.World);
        Assert.Equal(437, result.Snapshot.MinutesUntilRest);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(-0.01f)]
    [InlineData(1.5f)]
    public void Heading_outside_one_turn_makes_the_placement_unavailable(float heading)
    {
        var frame = LoadFixture("happy-path");
        WriteF32(
            frame,
            TelemetryProtocolV1.SnapshotOffset
                + TelemetryProtocolV1.SnapshotWorldOffset
                + TelemetryProtocolV1.WorldHeadingOffset,
            heading);

        Assert.Null(ProtocolFrameReader.Read(frame).Snapshot!.World);
    }

    [Fact]
    public void A_full_turn_heading_is_reported_as_north()
    {
        var frame = LoadFixture("happy-path");
        WriteF32(
            frame,
            TelemetryProtocolV1.SnapshotOffset
                + TelemetryProtocolV1.SnapshotWorldOffset
                + TelemetryProtocolV1.WorldHeadingOffset,
            1f);

        Assert.Equal(0, ProtocolFrameReader.Read(frame).Snapshot!.World!.HeadingTurns);
    }

    [Fact]
    public void World_placement_and_rest_time_need_their_own_validity_bits()
    {
        var withoutPlacement = LoadFixture("happy-path");
        ClearValidity(withoutPlacement, SnapshotValidity.WorldPlacement);
        var withoutRest = LoadFixture("happy-path");
        ClearValidity(withoutRest, SnapshotValidity.RestStop);

        var placementResult = ProtocolFrameReader.Read(withoutPlacement).Snapshot!;
        var restResult = ProtocolFrameReader.Read(withoutRest).Snapshot!;

        Assert.Null(placementResult.World);
        Assert.Equal(437, placementResult.MinutesUntilRest);
        Assert.NotNull(restResult.World);
        Assert.Null(restResult.MinutesUntilRest);
    }

    [Fact]
    public void Pause_keeps_the_last_live_world_placement_for_manual_queries()
    {
        var live = LoadFixture("happy-path");
        SetLive(live);
        var paused = NextFrame(live, 44, 0, null);
        SetPaused(paused);
        ClearValidity(paused, SnapshotValidity.WorldPlacement | SnapshotValidity.RestStop);
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource([live, paused]));

        var observed = PollSnapshots(telemetry, 2);

        Assert.Equal(TelemetryStatus.Live, observed[0].Status);
        Assert.Equal(TelemetryStatus.Paused, observed[1].Status);
        Assert.Equal(observed[0].World, observed[1].World);
        Assert.Equal(-12_345.5, observed[1].World!.X);
        Assert.Equal(437, observed[1].MinutesUntilRest);
    }

    private static byte[] LoadFixture(string name)
    {
        return File.ReadAllBytes(Path.Combine(
            AppContext.BaseDirectory,
            "fixtures",
            "protocol",
            name + ".bin"));
    }

    private static byte[] NextFrame(byte[] source, ulong sequence, double speed, ulong? writerSession)
    {
        var frame = (byte[])source.Clone();
        WriteU64(frame, TelemetryProtocolV1.HeaderSequenceOffset, sequence);
        if (writerSession is not null)
        {
            WriteU64(frame, TelemetryProtocolV1.HeaderWriterSessionIdOffset, writerSession.Value);
        }

        BinaryPrimitives.WriteInt64LittleEndian(
            frame.AsSpan(
                TelemetryProtocolV1.SnapshotOffset
                    + TelemetryProtocolV1.SnapshotDrivingOffset
                    + TelemetryProtocolV1.DrivingSpeedOffset,
                sizeof(long)),
            BitConverter.DoubleToInt64Bits(speed));
        return frame;
    }

    private static byte[] OdometerFrame(
        byte[] source,
        ulong sequence,
        ulong timestampNanoseconds,
        double odometerMetres,
        ulong profileSession,
        ulong? writerSession = null)
    {
        var frame = NextFrame(source, sequence, 22.5, writerSession);
        var validity = BinaryPrimitives.ReadUInt64LittleEndian(
            frame.AsSpan(TelemetryProtocolV1.HeaderSnapshotValidityLowOffset));
        WriteU64(
            frame,
            TelemetryProtocolV1.HeaderSnapshotValidityLowOffset,
            validity | (ulong)(SnapshotValidity.TruckOdometer | SnapshotValidity.ProfileSession));
        WriteU64(frame, TelemetryProtocolV1.HeaderMonotonicTimestampOffset, timestampNanoseconds);
        WriteU64(
            frame,
            TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotProfileSessionIdOffset,
            profileSession);
        WriteF64(
            frame,
            TelemetryProtocolV1.SnapshotOffset
                + TelemetryProtocolV1.SnapshotOdometerOffset
                + TelemetryProtocolV1.OdometerTruckMetresOffset,
            odometerMetres);
        return frame;
    }

    private static void SetPaused(byte[] frame)
    {
        WriteU64(
            frame,
            TelemetryProtocolV1.HeaderWriterStateOffset,
            (ulong)(TelemetryWriterState.Initialized | TelemetryWriterState.Paused));
        WriteU64(
            frame,
            TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotStateLowOffset,
            (ulong)SnapshotState.GamePaused);
    }

    private static void SetLive(byte[] frame)
    {
        WriteU64(
            frame,
            TelemetryProtocolV1.HeaderWriterStateOffset,
            (ulong)(TelemetryWriterState.Initialized | TelemetryWriterState.Live));
        WriteU64(
            frame,
            TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotStateLowOffset,
            0);
    }

    private static void ClearValidity(byte[] frame, SnapshotValidity validity)
    {
        var current = BinaryPrimitives.ReadUInt64LittleEndian(
            frame.AsSpan(TelemetryProtocolV1.HeaderSnapshotValidityLowOffset));
        WriteU64(
            frame,
            TelemetryProtocolV1.HeaderSnapshotValidityLowOffset,
            current & ~(ulong)validity);
    }

    private static void SetValidity(byte[] frame, SnapshotValidity validity)
    {
        var current = BinaryPrimitives.ReadUInt64LittleEndian(
            frame.AsSpan(TelemetryProtocolV1.HeaderSnapshotValidityLowOffset));
        WriteU64(
            frame,
            TelemetryProtocolV1.HeaderSnapshotValidityLowOffset,
            current | (ulong)validity);
    }

    [Fact]
    public async Task Six_event_types_survive_a_burst_once_but_not_reconnect_or_ring_gap()
    {
        var first = LoadFixture("happy-path");
        var burst = NextFrame(first, 44, 23, null);
        PopulateEventRing(burst, 9, 72);
        var types = new[] { TelemetryEventType.JobStarted, TelemetryEventType.JobDelivered,
            TelemetryEventType.JobCancelled, TelemetryEventType.JobFailed,
            TelemetryEventType.TrailerConnected, TelemetryEventType.TrailerDisconnected };
        for (var i = 0; i < types.Length; i++)
        {
            var offset = TelemetryProtocolV1.EventRingOffset + ((66 + i) % TelemetryProtocolV1.EventCapacity) * TelemetryProtocolV1.EventRecordSize;
            BinaryPrimitives.WriteUInt16LittleEndian(burst.AsSpan(offset + TelemetryProtocolV1.EventTypeOffset), (ushort)types[i]);
        }
        var duplicateEvents = NextFrame(burst, 46, 24, null);
        var reconnect = NextFrame(burst, 48, 25, 999);
        var gap = NextFrame(reconnect, 50, 26, 999);
        PopulateEventRing(gap, 80, 143);
        using var telemetry = new ProtocolTelemetryFeed(new ScriptFrameSource([first, burst, duplicateEvents, reconnect, gap]));
        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        for (var index = 0; index < 5; index++)
        {
            Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
            Assert.True(await updates.MoveNextAsync());
            if (index == 1)
            {
                Assert.Equal(Enumerable.Range(67, 6).Select(x => (ulong)x), updates.Current.Events.Select(x => x.Id));
                Assert.Equal(Enum.GetValues<GameplayEventType>(), updates.Current.Events.Select(x => x.Type));
            }
            else Assert.Empty(updates.Current.Events);
        }
        Assert.Equal(TelemetryBaselineReason.DataGap, updates.Current.BaselineReason);
    }

    private static void PopulateEventRing(byte[] frame, ulong oldestEventId, ulong newestEventId)
    {
        WriteU64(frame, TelemetryProtocolV1.HeaderOldestEventIdOffset, oldestEventId);
        WriteU64(frame, TelemetryProtocolV1.HeaderNewestEventIdOffset, newestEventId);
        WriteU64(frame, TelemetryProtocolV1.HeaderPublishedEventCountOffset, newestEventId);
        WriteU64(
            frame,
            TelemetryProtocolV1.HeaderEventOverflowCountOffset,
            newestEventId > TelemetryProtocolV1.EventCapacity
                ? newestEventId - TelemetryProtocolV1.EventCapacity
                : 0);
        for (var eventId = oldestEventId; eventId <= newestEventId; eventId++)
        {
            var eventOffset = TelemetryProtocolV1.EventRingOffset
                + (checked((int)((eventId - 1) % TelemetryProtocolV1.EventCapacity))
                    * TelemetryProtocolV1.EventRecordSize);
            frame.AsSpan(eventOffset, TelemetryProtocolV1.EventRecordSize).Clear();
            WriteU32(
                frame,
                eventOffset + TelemetryProtocolV1.EventStructureSizeOffset,
                TelemetryProtocolV1.EventRecordSize);
            WriteU64(frame, eventOffset + TelemetryProtocolV1.EventIdOffset, eventId);
        }
    }

    private static IReadOnlyList<TelemetrySnapshot> PollSnapshots(
        ProtocolTelemetryFeed telemetry,
        int count)
    {
        var observed = new List<TelemetrySnapshot>(count);
        for (var index = 0; index < count; index++)
        {
            Assert.Equal(TelemetryPollResult.Published, telemetry.Poll().Result);
            observed.Add(telemetry.Current);
        }

        return observed;
    }

    private static void WriteF64(byte[] frame, int offset, double value)
    {
        BinaryPrimitives.WriteInt64LittleEndian(
            frame.AsSpan(offset, sizeof(long)),
            BitConverter.DoubleToInt64Bits(value));
    }

    private static void WriteF32(byte[] frame, int offset, float value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(
            frame.AsSpan(offset, sizeof(int)),
            BitConverter.SingleToInt32Bits(value));
    }

    private static void WriteI32(byte[] frame, int offset, int value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(offset, sizeof(int)), value);
    }

    private static void WriteU32(byte[] frame, int offset, int value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(frame.AsSpan(offset, sizeof(uint)), checked((uint)value));
    }

    private static void WriteUtf8(byte[] frame, int offset, int capacity, string value, bool truncated)
    {
        var encoded = Encoding.UTF8.GetBytes(value);
        Assert.True(encoded.Length <= capacity);
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(offset), checked((ushort)encoded.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(
            frame.AsSpan(offset + TelemetryProtocolV1.Utf8FlagsOffset),
            (ushort)(Utf8FieldFlags.Valid | (truncated ? Utf8FieldFlags.Truncated : 0)));
        encoded.CopyTo(frame, offset + TelemetryProtocolV1.Utf8BytesOffset);
    }

    private static void WriteU64(byte[] frame, int offset, ulong value)
    {
        BinaryPrimitives.WriteUInt64LittleEndian(frame.AsSpan(offset, sizeof(ulong)), value);
    }

    private sealed class ScriptFrameSource(IEnumerable<byte[]> frames) : IProtocolFrameSource
    {
        private readonly Queue<byte[]> frames = new(frames.Select(frame => (byte[])frame.Clone()));

        public int ReadCount { get; private set; }

        public ProtocolFrameSourceResult TryCopyFrame(byte[] destination)
        {
            ReadCount++;
            if (!frames.TryDequeue(out var frame))
            {
                return ProtocolFrameSourceResult.Unavailable;
            }

            frame.CopyTo(destination, 0);
            return ProtocolFrameSourceResult.Success;
        }

        public void Dispose()
        {
        }
    }

    private sealed class ReplayFrameSource(IReadOnlyList<byte[]> frames) : IProtocolFrameSource
    {
        private int index;

        public ProtocolFrameSourceResult TryCopyFrame(byte[] destination)
        {
            if (index >= frames.Count)
            {
                return ProtocolFrameSourceResult.Unavailable;
            }

            frames[index++].CopyTo(destination, 0);
            return ProtocolFrameSourceResult.Success;
        }

        public void Dispose()
        {
        }
    }

    private sealed class IntermittentFrameSource(IEnumerable<byte[]?> frames) : IProtocolFrameSource
    {
        private readonly Queue<byte[]?> frames = new(
            frames.Select(frame => frame is null ? null : (byte[])frame.Clone()));

        public ProtocolFrameSourceResult TryCopyFrame(byte[] destination)
        {
            if (!frames.TryDequeue(out var frame) || frame is null)
            {
                return ProtocolFrameSourceResult.Unavailable;
            }

            frame.CopyTo(destination, 0);
            return ProtocolFrameSourceResult.Success;
        }

        public void Dispose()
        {
        }
    }

    private sealed class IncrementingFrameSource(byte[] template) : IProtocolFrameSource
    {
        private readonly byte[] frame = (byte[])template.Clone();
        private ulong sequence = BinaryPrimitives.ReadUInt64LittleEndian(
            template.AsSpan(TelemetryProtocolV1.HeaderSequenceOffset));

        public ProtocolFrameSourceResult TryCopyFrame(byte[] destination)
        {
            WriteU64(frame, TelemetryProtocolV1.HeaderSequenceOffset, sequence);
            sequence += 2;
            frame.CopyTo(destination, 0);
            return ProtocolFrameSourceResult.Success;
        }

        public void Dispose()
        {
        }
    }

    private sealed class MutableProcessDetector : IEts2ProcessDetector
    {
        public bool IsRunning { get; set; }
    }
}
