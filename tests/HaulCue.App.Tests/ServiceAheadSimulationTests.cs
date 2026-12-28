using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using HaulCue.Core;
using HaulCue.Telemetry;
using HaulCue.Telemetry.Protocol;

namespace HaulCue.App.Tests;

// Drives a truck through the real components without the game: protocol frames
// -> ProtocolTelemetryFeed -> ApplicationLifecycle -> TelemetryRuleEngine with
// ServiceAheadRule over a map file loaded by ServiceMapStore -> output.
public sealed class ServiceAheadSimulationTests : IDisposable
{
    private const double East = 0.75;
    private const double West = 0.25;
    private readonly string directory = Path.Combine(Path.GetTempPath(), "HaulCue-service-sim-" + Guid.NewGuid());

    [Fact]
    public async Task A_drive_along_the_motorway_announces_the_station_once_and_only_on_its_own_carriageway()
    {
        var map = await LoadMapAsync();
        var frames = new FrameScript();
        using var protocol = new ProtocolTelemetryFeed(frames);
        var feed = new ObservedFeed(protocol);
        var output = new RecordingOutput();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var settings = new EffectiveSettings(ConfiguredLanguage.English, UnitSystem.Metric);
        var app = new ApplicationLifecycle(feed, output, settings,
            ruleEngine: new TelemetryRuleEngine([], [new ServiceAheadRule(map, settings.ServiceAnnouncements, OutputLanguage.English, UnitSystem.Metric)]),
            serviceMap: map);
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        try
        {
            // Eastbound past the station.
            for (var x = 0d; x <= 1990; x += 10) await feed.DriveAsync(frames.Next(x, 2, East, speed: 25));
            Assert.Equal(["Fuel station ahead, entry on the right in about 500 meters."], output.Automatic);

            // The manual query answers from the current position without repeating the announcement.
            await feed.DriveAsync(frames.Next(1000, 2, East, speed: 25));
            commands.Writer.TryWrite(HotkeyCommand.ServicesAhead);
            Assert.Equal(
                "Fuel station on the right in about 800 meters. No rest stop nearby ahead. Rest due in 7 hours and 17 minutes.",
                await output.NextManualAsync());

            // Pause next to the station, resume and continue: a baseline stays quiet.
            await feed.DriveAsync(frames.Next(1400, 2, East, speed: 0, paused: true));
            for (var x = 1400d; x <= 1990; x += 10) await feed.DriveAsync(frames.Next(x, 2, East, speed: 25));

            // Westbound on the opposite carriageway, past the same station.
            for (var x = 1990d; x >= 0; x -= 10) await feed.DriveAsync(frames.Next(x, -22, West, speed: 25));
            commands.Writer.TryWrite(HotkeyCommand.ServicesAhead);
            Assert.Equal(
                "No fuel station and no rest stop nearby ahead. Rest due in 7 hours and 17 minutes.",
                await output.NextManualAsync());

            Assert.Equal(["Fuel station ahead, entry on the right in about 500 meters."], output.Automatic);
        }
        finally
        {
            commands.Writer.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public async Task The_announcement_is_spoken_through_the_real_queue_as_protected_guidance()
    {
        var map = await LoadMapAsync();
        var frames = new FrameScript();
        using var protocol = new ProtocolTelemetryFeed(frames);
        var feed = new ObservedFeed(protocol);
        var speech = new RecordingSpeech();
        await using var queue = new AnnouncementQueue(speech, new AllowOutput());
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var settings = new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric);
        var app = new ApplicationLifecycle(feed, queue, settings,
            ruleEngine: new TelemetryRuleEngine([], [new ServiceAheadRule(map, settings.ServiceAnnouncements, OutputLanguage.German, UnitSystem.Metric)]),
            serviceMap: map);
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        try
        {
            for (var x = 0d; x <= 1500; x += 10) await feed.DriveAsync(frames.Next(x, 2, East, speed: 25));

            var spoken = await speech.Spoken.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(("Tankstelle voraus, Einfahrt rechts in etwa 500 Metern.", MessagePriority.Guidance), spoken);
        }
        finally
        {
            commands.Writer.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public async Task A_plugin_of_protocol_1_0_keeps_everything_silent_and_the_query_names_the_reason()
    {
        var map = await LoadMapAsync();
        var frames = new FrameScript();
        using var protocol = new ProtocolTelemetryFeed(frames);
        var feed = new ObservedFeed(protocol);
        var output = new RecordingOutput();
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var settings = new EffectiveSettings(ConfiguredLanguage.English, UnitSystem.Metric);
        var app = new ApplicationLifecycle(feed, output, settings,
            ruleEngine: new TelemetryRuleEngine([], [new ServiceAheadRule(map, settings.ServiceAnnouncements, OutputLanguage.English, UnitSystem.Metric)]),
            serviceMap: map);
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        try
        {
            for (var x = 0d; x <= 1990; x += 10) await feed.DriveAsync(frames.Next(x, 2, East, speed: 25, legacyPlugin: true));
            commands.Writer.TryWrite(HotkeyCommand.ServicesAhead);

            Assert.Equal("Position unavailable. The installed plugin does not transfer it yet.", await output.NextManualAsync());
            Assert.Empty(output.Automatic);
        }
        finally
        {
            commands.Writer.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    private async Task<ServiceMapStore> LoadMapAsync()
    {
        Directory.CreateDirectory(Path.Combine(directory, ServiceMapStore.FolderName));
        var file = Path.Combine(directory, ServiceMapStore.FolderName, ServiceMapStore.FileName);
        File.WriteAllText(file, ServiceMapStoreTests.MotorwayIndex);
        var store = new ServiceMapStore(ServiceMapStore.DefaultFiles(directory, Path.Combine(directory, "none")), () => "1.62.3.3");
        await store.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(ServiceMapState.Ready, store.State);
        return store;
    }

    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }

    // Builds protocol 1.1 frames from the shared fixture and hands them to the feed one at a time.
    private sealed class FrameScript : IProtocolFrameSource
    {
        private readonly byte[] template = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "protocol", "happy-path.bin"));
        private byte[]? current;
        private ulong sequence = 42;

        public byte[] Next(double x, double z, double heading, double speed, bool paused = false, bool legacyPlugin = false)
        {
            var frame = (byte[])template.Clone();
            sequence += 2;
            BinaryPrimitives.WriteUInt64LittleEndian(frame.AsSpan(TelemetryProtocolV1.HeaderSequenceOffset), sequence);
            BinaryPrimitives.WriteUInt64LittleEndian(frame.AsSpan(TelemetryProtocolV1.HeaderWriterStateOffset),
                (ulong)(TelemetryWriterState.Initialized | (paused ? TelemetryWriterState.Paused : TelemetryWriterState.Live)));
            BinaryPrimitives.WriteUInt64LittleEndian(
                frame.AsSpan(TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotStateLowOffset),
                paused ? (ulong)SnapshotState.GamePaused : 0);
            var snapshot = TelemetryProtocolV1.SnapshotOffset;
            WriteF64(frame, snapshot + TelemetryProtocolV1.SnapshotDrivingOffset + TelemetryProtocolV1.DrivingSpeedOffset, speed);
            var world = snapshot + TelemetryProtocolV1.SnapshotWorldOffset;
            WriteF64(frame, world + TelemetryProtocolV1.WorldPositionXOffset, x);
            WriteF64(frame, world + TelemetryProtocolV1.WorldPositionYOffset, 0);
            WriteF64(frame, world + TelemetryProtocolV1.WorldPositionZOffset, z);
            BinaryPrimitives.WriteInt32LittleEndian(
                frame.AsSpan(world + TelemetryProtocolV1.WorldHeadingOffset), BitConverter.SingleToInt32Bits((float)heading));
            if (legacyPlugin)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(TelemetryProtocolV1.HeaderMinorOffset), 0);
                var validity = BinaryPrimitives.ReadUInt64LittleEndian(frame.AsSpan(TelemetryProtocolV1.HeaderSnapshotValidityLowOffset));
                BinaryPrimitives.WriteUInt64LittleEndian(frame.AsSpan(TelemetryProtocolV1.HeaderSnapshotValidityLowOffset),
                    validity & ~(ulong)(SnapshotValidity.WorldPlacement | SnapshotValidity.RestStop));
                frame.AsSpan(world, TelemetryProtocolV1.SnapshotWorldSize).Clear();
            }

            return current = frame;
        }

        public ProtocolFrameSourceResult TryCopyFrame(byte[] destination)
        {
            if (current is null) return ProtocolFrameSourceResult.Unavailable;
            current.CopyTo(destination, 0);
            return ProtocolFrameSourceResult.Success;
        }

        public void Dispose() { }

        private static void WriteF64(byte[] frame, int offset, double value)
            => BinaryPrimitives.WriteInt64LittleEndian(frame.AsSpan(offset), BitConverter.DoubleToInt64Bits(value));
    }

    // Lets a test wait until the lifecycle has finished handling one update.
    private sealed class ObservedFeed(ProtocolTelemetryFeed inner) : ITelemetryFeed
    {
        private readonly Channel<bool> processed = Channel.CreateUnbounded<bool>();

        public TelemetrySnapshot Current => inner.Current;

        public IAsyncEnumerable<TelemetryUpdate> Updates => Read();

        public async Task DriveAsync(byte[] frame)
        {
            _ = frame;
            Assert.Equal(TelemetryPollResult.Published, inner.Poll().Result);
            await processed.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        }

        private async IAsyncEnumerable<TelemetryUpdate> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await foreach (var update in inner.Updates.WithCancellation(cancellationToken))
            {
                yield return update;
                processed.Writer.TryWrite(true);
            }
        }
    }

    private sealed class RecordingOutput : IAnnouncementOutput
    {
        private readonly Channel<string> manual = Channel.CreateUnbounded<string>();

        public List<string> Automatic { get; } = [];

        public async Task<string> NextManualAsync() => await manual.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

        public ValueTask AnnounceAsync(Announcement announcement, CancellationToken cancellationToken = default)
        {
            if (announcement.Priority == MessagePriority.Manual) manual.Writer.TryWrite(announcement.Text);
            else if (announcement.Priority is MessagePriority.Automatic or MessagePriority.Guidance) lock (Automatic) Automatic.Add(announcement.Text);
            return ValueTask.CompletedTask;
        }

        public ValueTask StopAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
    }

    private sealed class RecordingSpeech : ISpeechBackend
    {
        public Channel<(string Text, MessagePriority Priority)> Spoken { get; } = Channel.CreateUnbounded<(string, MessagePriority)>();

        public void EnsureAvailable() { }

        public void CancelSpeech() { }

        public ValueTask SpeakAsync(string text, MessagePriority priority, CancellationToken cancellationToken = default)
        {
            Spoken.Writer.TryWrite((text, priority));
            return ValueTask.CompletedTask;
        }
    }

    private sealed class AllowOutput : IOutputGuard
    {
        public bool IsOutputAllowed => true;
    }
}
