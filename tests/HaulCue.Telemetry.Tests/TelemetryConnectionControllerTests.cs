using System.Buffers.Binary;
using HaulCue.Core;
using HaulCue.Telemetry.Protocol;

namespace HaulCue.Telemetry.Tests;

public sealed class TelemetryConnectionControllerTests
{
    [Fact]
    public void Missing_ETS2_waits_indefinitely_without_touching_the_mapping()
    {
        var process = new MutableProcessDetector { IsRunning = false };
        var source = new ScriptFrameSource([], ProtocolFrameSourceResult.Unavailable);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        for (var hour = 0; hour < 24; hour++)
        {
            var result = controller.Tick();

            Assert.Equal(TelemetryStatus.Disconnected, result.Status);
            Assert.Equal(TimeSpan.FromSeconds(1), result.NextPollDelay);
            Assert.False(result.ShouldExit);
            clock.Advance(TimeSpan.FromHours(1));
        }

        Assert.Equal(0, source.ReadCount);
        Assert.Equal(0, telemetry.Current.Revision);
    }

    [Fact]
    public void Running_ETS2_without_a_mapping_waits_for_profile_and_plugin_initialization()
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([], ProtocolFrameSourceResult.Unavailable);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        for (var second = 0; second <= 300; second++)
        {
            var waiting = controller.Tick();

            Assert.Equal(TelemetryStatus.Disconnected, waiting.Status);
            Assert.Equal(TimeSpan.FromSeconds(1), waiting.NextPollDelay);
            Assert.False(waiting.ShouldExit);
            Assert.Null(waiting.Failure);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(301, source.ReadCount);
        Assert.Equal(0, telemetry.Current.Revision);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Late_plugin_connects_automatically_after_initial_start_or_game_restart(bool restarting)
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        if (restarting)
        {
            source.Enqueue(Frame("happy-path"));
            Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
            process.IsRunning = false;
            Assert.Equal(TelemetryStatus.Disconnected, controller.Tick().Status);
            process.IsRunning = true;
        }

        for (var second = 0; second < 35; second++)
        {
            Assert.False(controller.Tick().ShouldExit);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        source.Enqueue(Frame("happy-path"));
        var connected = controller.Tick();

        Assert.Equal(TelemetryStatus.Live, connected.Status);
        Assert.Equal(TimeSpan.FromMilliseconds(100), connected.NextPollDelay);
        Assert.False(connected.ShouldExit);
        Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var updates = telemetry.Updates.GetAsyncEnumerator(timeout.Token);
        for (var index = 0; index < (restarting ? 3 : 1); index++)
        {
            Assert.True(await updates.MoveNextAsync());
        }

        Assert.Equal(TelemetryUpdateKind.Baseline, updates.Current.Kind);
        Assert.Equal(
            restarting ? TelemetryBaselineReason.WriterChanged : TelemetryBaselineReason.Startup,
            updates.Current.BaselineReason);
    }

    [Fact]
    public void Late_incompatible_plugin_is_still_rejected_immediately()
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        Assert.False(controller.Tick().ShouldExit);
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.False(controller.Tick().ShouldExit);
        source.Enqueue(Frame("unknown-major"));

        var result = controller.Tick();

        Assert.True(result.ShouldExit);
        Assert.Equal(TelemetryStatus.Incompatible, result.Status);
        Assert.Equal(TelemetryConnectionFailureKind.IncompatibleProtocol, result.Failure?.Kind);
    }

    [Fact]
    public void Permanently_updating_mapping_uses_startup_polling_and_fails_after_ten_seconds()
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([], ProtocolFrameSourceResult.Updating);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        var started = controller.Tick();
        clock.Advance(TimeSpan.FromSeconds(10));
        var failed = controller.Tick();

        Assert.Equal(TelemetryStatus.Disconnected, started.Status);
        Assert.Equal(TimeSpan.FromSeconds(1), started.NextPollDelay);
        Assert.False(started.ShouldExit);
        Assert.Equal(TelemetryStatus.Failed, failed.Status);
        Assert.True(failed.ShouldExit);
        Assert.Equal(2, source.ReadCount);
    }

    [Fact]
    public void Updating_mapping_after_a_live_snapshot_keeps_live_polling()
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource(
            [Frame("happy-path")],
            ProtocolFrameSourceResult.Updating);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var controller = new TelemetryConnectionController(
            telemetry,
            process,
            new ManualTimeProvider());

        var live = controller.Tick();
        var updating = controller.Tick();

        Assert.Equal(TelemetryStatus.Live, live.Status);
        Assert.Equal(TelemetryStatus.Live, updating.Status);
        Assert.Equal(TimeSpan.FromMilliseconds(100), updating.NextPollDelay);
        Assert.False(updating.ShouldExit);
    }

    [Fact]
    public void Compatible_mapping_enters_live_state_and_uses_ten_hertz()
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([Frame("happy-path")]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var controller = new TelemetryConnectionController(
            telemetry,
            process,
            new ManualTimeProvider());

        var result = controller.Tick();

        Assert.Equal(TelemetryStatus.Live, result.Status);
        Assert.Equal(TimeSpan.FromMilliseconds(100), result.NextPollDelay);
        Assert.False(result.ShouldExit);
        Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);
    }

    [Fact]
    public async Task Live_data_becomes_stale_after_two_seconds_and_resume_is_a_baseline()
    {
        var first = Frame("happy-path");
        var resumed = (byte[])first.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(
            resumed.AsSpan(TelemetryProtocolV1.HeaderSequenceOffset),
            BinaryPrimitives.ReadUInt64LittleEndian(
                first.AsSpan(TelemetryProtocolV1.HeaderSequenceOffset)) + 2);
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([first, first, first, resumed]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        clock.Advance(TimeSpan.FromMilliseconds(1999));
        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(TelemetryStatus.Stale, controller.Tick().Status);
        Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);
        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        var observed = new List<TelemetryUpdate>();
        for (var index = 0; index < 3; index++)
        {
            Assert.True(await updates.MoveNextAsync());
            observed.Add(updates.Current);
        }

        Assert.Equal(
            [TelemetryStatus.Live, TelemetryStatus.Stale, TelemetryStatus.Live],
            observed.Select(update => update.Snapshot.Status));
        Assert.Equal(
            [TelemetryUpdateKind.Baseline, TelemetryUpdateKind.Status, TelemetryUpdateKind.Baseline],
            observed.Select(update => update.Kind));
        Assert.Equal(TelemetryBaselineReason.DataGap, observed[^1].BaselineReason);
    }

    [Fact]
    public void Paused_data_preserves_the_last_live_snapshot_and_never_becomes_stale()
    {
        var live = Frame("happy-path");
        var paused = PausedFrame(live);
        BinaryPrimitives.WriteInt64LittleEndian(
            paused.AsSpan(
                TelemetryProtocolV1.SnapshotOffset
                    + TelemetryProtocolV1.SnapshotDrivingOffset
                    + TelemetryProtocolV1.DrivingSpeedOffset),
            BitConverter.DoubleToInt64Bits(99));
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([live, paused, paused]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        Assert.Equal(TelemetryStatus.Paused, controller.Tick().Status);
        Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);
        clock.Advance(TimeSpan.FromMinutes(10));
        var stillPaused = controller.Tick();

        Assert.Equal(TelemetryStatus.Paused, stillPaused.Status);
        Assert.Equal(TimeSpan.FromMilliseconds(100), stillPaused.NextPollDelay);
        Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);
    }

    [Theory]
    [InlineData(ProtocolFrameSourceResult.Unavailable)]
    [InlineData(ProtocolFrameSourceResult.Updating)]
    public void Failed_read_after_paused_data_becomes_stale_after_two_seconds(
        ProtocolFrameSourceResult failedRead)
    {
        var live = Frame("happy-path");
        var paused = PausedFrame(live);
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([live, paused], failedRead);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        Assert.Equal(TelemetryStatus.Paused, controller.Tick().Status);
        clock.Advance(TimeSpan.FromSeconds(2));

        var stale = controller.Tick();

        Assert.Equal(TelemetryStatus.Stale, stale.Status);
        Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);
    }

    [Fact]
    public void Invalid_frame_after_paused_data_becomes_stale_after_two_seconds()
    {
        var live = Frame("happy-path");
        var paused = PausedFrame(live);
        var invalid = (byte[])paused.Clone();
        invalid[TelemetryProtocolV1.HeaderMagicOffset] ^= byte.MaxValue;
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([live, paused, invalid]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        Assert.Equal(TelemetryStatus.Paused, controller.Tick().Status);
        clock.Advance(TimeSpan.FromSeconds(2));

        var stale = controller.Tick();

        Assert.Equal(TelemetryStatus.Stale, stale.Status);
        Assert.Equal(22.5, telemetry.Current.SpeedMetresPerSecond);
    }

    [Fact]
    public void Missing_mapping_after_live_becomes_stale_before_the_terminal_timeout()
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource(
            [Frame("happy-path")],
            ProtocolFrameSourceResult.Unavailable);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var clock = new ManualTimeProvider();
        var controller = new TelemetryConnectionController(telemetry, process, clock);

        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        clock.Advance(TimeSpan.FromSeconds(2));
        var stale = controller.Tick();
        clock.Advance(TimeSpan.FromSeconds(9));
        var waiting = controller.Tick();
        clock.Advance(TimeSpan.FromSeconds(1));
        var failed = controller.Tick();

        Assert.Equal(TelemetryStatus.Stale, stale.Status);
        Assert.False(stale.ShouldExit);
        Assert.Equal(TelemetryStatus.Stale, waiting.Status);
        Assert.False(waiting.ShouldExit);
        Assert.Equal(TelemetryStatus.Failed, failed.Status);
        Assert.True(failed.ShouldExit);
    }

    [Fact]
    public void Incompatible_mapping_enters_terminal_incompatible_state_once()
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([Frame("unknown-major")]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var controller = new TelemetryConnectionController(
            telemetry,
            process,
            new ManualTimeProvider());

        var first = controller.Tick();
        var second = controller.Tick();

        Assert.Equal(TelemetryStatus.Incompatible, first.Status);
        Assert.True(first.ShouldExit);
        Assert.Equal(
            new TelemetryConnectionFailure(
                TelemetryConnectionFailureKind.IncompatibleProtocol,
                TelemetryProtocolVersion.Supported,
                new TelemetryProtocolVersion(2, 0)),
            first.Failure);
        Assert.Equal(first, second);
        Assert.Equal(1, telemetry.Current.Revision);
        Assert.Equal(1, source.ReadCount);
    }

    [Fact]
    public void Unsafe_newer_minor_reports_expected_and_found_protocol_versions()
    {
        var unsafeMinor = Frame("happy-path");
        BinaryPrimitives.WriteUInt16LittleEndian(
            unsafeMinor.AsSpan(TelemetryProtocolV1.HeaderMinorOffset),
            TelemetryProtocolV1.MinorVersion + 1);
        BinaryPrimitives.WriteUInt32LittleEndian(
            unsafeMinor.AsSpan(TelemetryProtocolV1.HeaderSnapshotSizeOffset),
            uint.MaxValue);
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([unsafeMinor]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var controller = new TelemetryConnectionController(
            telemetry,
            process,
            new ManualTimeProvider());

        var result = controller.Tick();

        Assert.Equal(TelemetryStatus.Incompatible, result.Status);
        Assert.True(result.ShouldExit);
        Assert.Equal(
            new TelemetryConnectionFailure(
                TelemetryConnectionFailureKind.IncompatibleProtocol,
                TelemetryProtocolVersion.Supported,
                new TelemetryProtocolVersion(1, TelemetryProtocolV1.MinorVersion + 1)),
            result.Failure);
        Assert.Null(telemetry.Current.SpeedMetresPerSecond);
        Assert.Null(telemetry.Current.TruckOdometerMetres);
        Assert.Equal(0, telemetry.Current.SessionDistanceMetres);
    }

    [Fact]
    public void Compatible_protocol_frame_with_incompatible_writer_state_exits_once()
    {
        var incompatibleFrame = Frame("happy-path");
        BinaryPrimitives.WriteUInt32LittleEndian(
            incompatibleFrame.AsSpan(TelemetryProtocolV1.HeaderWriterStateOffset),
            (uint)TelemetryWriterState.SdkVersionIncompatible);
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([incompatibleFrame]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var controller = new TelemetryConnectionController(
            telemetry,
            process,
            new ManualTimeProvider());

        var first = controller.Tick();
        var second = controller.Tick();

        Assert.Equal(TelemetryStatus.Incompatible, first.Status);
        Assert.True(first.ShouldExit);
        Assert.Equal(
            TelemetryConnectionFailureKind.UnsupportedEnvironment,
            first.Failure?.Kind);
        Assert.Equal(TelemetryProtocolVersion.Supported, first.Failure?.Expected);
        Assert.Equal(TelemetryProtocolVersion.Supported, first.Failure?.Found);
        Assert.Null(telemetry.Current.SpeedMetresPerSecond);
        Assert.Null(telemetry.Current.TruckOdometerMetres);
        Assert.Equal(first, second);
        Assert.Equal(1, source.ReadCount);
    }

    [Fact]
    public void Polling_failure_enters_terminal_failed_state()
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([], ProtocolFrameSourceResult.Failed);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var controller = new TelemetryConnectionController(
            telemetry,
            process,
            new ManualTimeProvider());

        var result = controller.Tick();

        Assert.Equal(TelemetryStatus.Failed, result.Status);
        Assert.True(result.ShouldExit);
        Assert.Equal(1, telemetry.Current.Revision);
        Assert.NotNull(result.Failure);
    }

    [Fact]
    public void Process_detection_failure_enters_terminal_failed_state()
    {
        using var telemetry = new ProtocolTelemetryFeed(
            new ScriptFrameSource([], ProtocolFrameSourceResult.Unavailable));
        var controller = new TelemetryConnectionController(
            telemetry,
            new ThrowingProcessDetector(),
            new ManualTimeProvider());

        var result = controller.Tick();

        Assert.Equal(TelemetryStatus.Failed, result.Status);
        Assert.True(result.ShouldExit);
    }

    [Fact]
    public void Access_denied_read_is_reported_as_a_terminal_failure_not_an_unhandled_exception()
    {
        using var telemetry = new ProtocolTelemetryFeed(new DeniedFrameSource());
        var controller = new TelemetryConnectionController(
            telemetry, new MutableProcessDetector { IsRunning = true }, new ManualTimeProvider());

        var result = controller.Tick();

        Assert.Equal(TelemetryStatus.Failed, result.Status);
        Assert.True(result.ShouldExit);
        Assert.NotNull(result.Failure);
        Assert.Equal(result, controller.Tick());
        Assert.Equal(TelemetryConnectionFailureKind.BackendAccess, result.Failure.Kind);
        Assert.Equal(new UnauthorizedAccessException().HResult, result.Failure.ErrorCode);
        Assert.Null(telemetry.Current.SpeedMetresPerSecond);
    }

    private sealed class DeniedFrameSource : IProtocolFrameSource
    {
        public ProtocolFrameSourceResult TryCopyFrame(byte[] destination) =>
            throw new UnauthorizedAccessException("Private text must never reach the log.");
        public void Dispose() { }
    }

    [Fact]
    public async Task Successful_session_disconnects_and_reconnects_as_a_new_baseline()
    {
        var process = new MutableProcessDetector { IsRunning = true };
        var source = new ScriptFrameSource([Frame("happy-path"), Frame("happy-path")]);
        using var telemetry = new ProtocolTelemetryFeed(source);
        var controller = new TelemetryConnectionController(
            telemetry,
            process,
            new ManualTimeProvider());

        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);
        process.IsRunning = false;
        Assert.Equal(TelemetryStatus.Disconnected, controller.Tick().Status);
        Assert.Equal(1, source.ResetCount);
        process.IsRunning = true;
        Assert.Equal(TelemetryStatus.Live, controller.Tick().Status);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        var observed = new List<TelemetryUpdate>();
        for (var index = 0; index < 3; index++)
        {
            Assert.True(await updates.MoveNextAsync());
            observed.Add(updates.Current);
        }

        Assert.Equal(
            [TelemetryStatus.Live, TelemetryStatus.Disconnected, TelemetryStatus.Live],
            observed.Select(update => update.Snapshot.Status));
        Assert.Equal(
            [TelemetryUpdateKind.Baseline, TelemetryUpdateKind.Status, TelemetryUpdateKind.Baseline],
            observed.Select(update => update.Kind));
        Assert.Equal(TelemetryBaselineReason.Startup, observed[0].BaselineReason);
        Assert.Equal(TelemetryBaselineReason.WriterChanged, observed[^1].BaselineReason);
        Assert.Equal([1L, 2L, 3L], observed.Select(update => update.Snapshot.Revision));
    }

    private static byte[] Frame(string name)
    {
        return File.ReadAllBytes(Path.Combine(
            AppContext.BaseDirectory,
            "fixtures",
            "protocol",
            name + ".bin"));
    }

    private static byte[] PausedFrame(byte[] live)
    {
        var paused = (byte[])live.Clone();
        BinaryPrimitives.WriteUInt64LittleEndian(
            paused.AsSpan(TelemetryProtocolV1.HeaderSequenceOffset),
            BinaryPrimitives.ReadUInt64LittleEndian(
                live.AsSpan(TelemetryProtocolV1.HeaderSequenceOffset)) + 2);
        BinaryPrimitives.WriteUInt64LittleEndian(
            paused.AsSpan(TelemetryProtocolV1.HeaderWriterStateOffset),
            (ulong)(TelemetryWriterState.Initialized | TelemetryWriterState.Paused));
        return paused;
    }

    private sealed class MutableProcessDetector : IEts2ProcessDetector
    {
        public bool IsRunning { get; set; }
    }

    private sealed class ThrowingProcessDetector : IEts2ProcessDetector
    {
        public bool IsRunning => throw new InvalidOperationException("Process enumeration failed.");
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long timestamp;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => timestamp;

        public void Advance(TimeSpan elapsed)
        {
            timestamp += elapsed.Ticks;
        }
    }

    private sealed class ScriptFrameSource(
        IEnumerable<byte[]> frames,
        ProtocolFrameSourceResult fallback = ProtocolFrameSourceResult.Unavailable)
        : IProtocolFrameSource, IResettableProtocolFrameSource
    {
        private readonly Queue<byte[]> frames = new(frames.Select(frame => (byte[])frame.Clone()));

        public int ReadCount { get; private set; }

        public int ResetCount { get; private set; }

        public void Enqueue(byte[] frame)
        {
            frames.Enqueue((byte[])frame.Clone());
        }

        public ProtocolFrameSourceResult TryCopyFrame(byte[] destination)
        {
            ReadCount++;
            if (!frames.TryDequeue(out var frame))
            {
                return fallback;
            }

            frame.CopyTo(destination, 0);
            return ProtocolFrameSourceResult.Success;
        }

        public void Reset()
        {
            ResetCount++;
        }

        public void Dispose()
        {
        }
    }
}
