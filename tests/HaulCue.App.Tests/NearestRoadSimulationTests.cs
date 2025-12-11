using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using HaulCue.Core;
using HaulCue.Telemetry;
using HaulCue.Telemetry.Protocol;

namespace HaulCue.App.Tests;

// Without the game: protocol frames -> ProtocolTelemetryFeed ->
// ApplicationLifecycle -> map file loaded by ServiceMapStore -> the real
// announcement queue and the real Windows clipboard.
[Collection(DesktopFocusCollection.Name)]
public sealed class NearestRoadSimulationTests : IDisposable
{
    private const double North = 0;
    private readonly string directory = Path.Combine(Path.GetTempPath(), "HaulCue-nearest-road-sim-" + Guid.NewGuid());
    private readonly string? previousClipboard = ClipboardProbe.ReadText();

    [Fact]
    public async Task The_key_puts_the_goto_command_for_the_nearest_road_on_the_clipboard_and_says_so()
    {
        var map = await LoadMapAsync();
        var frames = new FrameScript();
        using var protocol = new ProtocolTelemetryFeed(frames);
        var feed = new ObservedFeed(protocol);
        var speech = new RecordingSpeech();
        await using var queue = new AnnouncementQueue(speech, new Guard());
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var app = new ApplicationLifecycle(feed, queue, new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            serviceMap: map, copyText: WindowsClipboard.TrySetText);
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        try
        {
            // In a company yard 80 m south of the eastbound carriageway, facing north.
            await feed.DriveAsync(frames.Next(1000, 80, North));
            commands.Writer.TryWrite(HotkeyCommand.NearestRoad);

            Assert.Equal(("Nächste Straße in etwa 80 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", MessagePriority.Manual), await speech.NextAsync());
            Assert.Equal("goto 1000.00;0.50;0.00;1.5708;0", ClipboardProbe.ReadText());

            // Moved on: the next press replaces the command with the one for the new place.
            await feed.DriveAsync(frames.Next(1500, -70, North));
            commands.Writer.TryWrite(HotkeyCommand.NearestRoad);

            Assert.Equal(("Nächste Straße in etwa 50 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", MessagePriority.Manual), await speech.NextAsync());
            Assert.Equal("goto 1500.00;0.50;-20.00;-1.5708;0", ClipboardProbe.ReadText());
        }
        finally
        {
            commands.Writer.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public async Task On_the_locked_screen_the_key_neither_speaks_nor_touches_the_clipboard()
    {
        var map = await LoadMapAsync();
        var frames = new FrameScript();
        using var protocol = new ProtocolTelemetryFeed(frames);
        var feed = new ObservedFeed(protocol);
        var speech = new RecordingSpeech();
        var guard = new Guard();
        await using var queue = new AnnouncementQueue(speech, guard);
        List<string> copied = [];
        var app = new ApplicationLifecycle(feed, queue, new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            guard, serviceMap: map, copyText: text => { copied.Add(text); return true; });
        feed.Publish(frames.Next(1000, 80, North));

        guard.IsOutputAllowed = false;
        await app.ExecuteAsync(HotkeyCommand.NearestRoad);

        Assert.Empty(copied);
        Assert.False(speech.Spoken.Reader.TryRead(out _));

        guard.IsOutputAllowed = true;
        await app.ExecuteAsync(HotkeyCommand.NearestRoad);

        Assert.Equal(["goto 1000.00;0.50;0.00;1.5708;0"], copied);
        Assert.Equal("Nächste Straße in etwa 80 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", (await speech.NextAsync()).Text);
    }

    [Fact]
    public async Task A_clipboard_that_refuses_is_spoken_as_not_copied()
    {
        var map = await LoadMapAsync();
        var frames = new FrameScript();
        using var protocol = new ProtocolTelemetryFeed(frames);
        var feed = new ObservedFeed(protocol);
        var speech = new RecordingSpeech();
        await using var queue = new AnnouncementQueue(speech, new Guard());
        var app = new ApplicationLifecycle(feed, queue, new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            serviceMap: map, copyText: _ => false);
        feed.Publish(frames.Next(1000, 80, North));

        await app.ExecuteAsync(HotkeyCommand.NearestRoad);

        Assert.Equal("Zwischenablage nicht verfügbar. Befehl nicht kopiert.", (await speech.NextAsync()).Text);
    }

    // An index as the import program writes it since lane positions
    // exist. One road item carries both carriageways of a motorway with a
    // central reservation; it is drawn towards the east.
    private const string MotorwayWithLanes = """
        {
          "format": "haulcue-map-index",
          "formatVersion": 1,
          "lanes": "forwardLanes and backwardLanes: lane centres ...",
          "game": { "id": "ets2", "version": "1.62.3.3" },
          "parameters": { "maxApproachMeters": 1500 },
          "places": [],
          "sections": [
            { "id": 1, "uid": "1", "length": 2000, "forward": true, "backward": true,
              "points": [[0, 0, 0], [2000, 0, 0]],
              "forwardLanes": [4.25, 8.75], "backwardLanes": [-4.25, -8.75],
              "forwardOpportunities": [], "backwardOpportunities": [] }
          ]
        }
        """;

    [Fact]
    public async Task With_lane_positions_the_command_puts_the_truck_into_the_right_hand_lane_of_its_direction()
    {
        var map = await LoadMapAsync(MotorwayWithLanes);
        var frames = new FrameScript();
        using var protocol = new ProtocolTelemetryFeed(frames);
        var feed = new ObservedFeed(protocol);
        var speech = new RecordingSpeech();
        await using var queue = new AnnouncementQueue(speech, new Guard());
        var commands = Channel.CreateUnbounded<HotkeyCommand>();
        var app = new ApplicationLifecycle(feed, queue, new EffectiveSettings(ConfiguredLanguage.German, UnitSystem.Metric),
            serviceMap: map, copyText: WindowsClipboard.TrySetText);
        var run = app.RunAsync(commands.Reader.ReadAllAsync()).AsTask();
        try
        {
            // In a yard south of the motorway, facing east: the eastbound right-hand lane, 8.75 m south of the middle.
            await feed.DriveAsync(frames.Next(1000, 88.75, 0.75));
            commands.Writer.TryWrite(HotkeyCommand.NearestRoad);

            Assert.Equal(("Nächste Straße in etwa 80 Metern. Goto-Befehl kopiert.", MessagePriority.Manual), await speech.NextAsync());
            Assert.Equal("goto 1000.00;0.50;8.75;1.5708;0", ClipboardProbe.ReadText());

            // Facing west from the same place: the westbound right-hand lane, 8.75 m north of the middle.
            await feed.DriveAsync(frames.Next(1000, 88.75, 0.25));
            commands.Writer.TryWrite(HotkeyCommand.NearestRoad);

            Assert.Equal(("Nächste Straße in etwa 100 Metern. Goto-Befehl kopiert.", MessagePriority.Manual), await speech.NextAsync());
            Assert.Equal("goto 1000.00;0.50;-8.75;-1.5708;0", ClipboardProbe.ReadText());
        }
        finally
        {
            commands.Writer.Complete();
            await run.WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    private async Task<ServiceMapStore> LoadMapAsync(string index = ServiceMapStoreTests.MotorwayIndex)
    {
        Directory.CreateDirectory(Path.Combine(directory, ServiceMapStore.FolderName));
        var file = Path.Combine(directory, ServiceMapStore.FolderName, ServiceMapStore.FileName);
        File.WriteAllText(file, index);
        var store = new ServiceMapStore(ServiceMapStore.DefaultFiles(directory, Path.Combine(directory, "none")), () => "1.62.3.3");
        await store.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(ServiceMapState.Ready, store.State);
        return store;
    }

    public void Dispose()
    {
        // The test replaced whatever text the clipboard held; put it back.
        if (previousClipboard is not null) WindowsClipboard.TrySetText(previousClipboard);
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }

    // Builds protocol 1.1 frames from the shared fixture and hands them to the feed one at a time.
    private sealed class FrameScript : IProtocolFrameSource
    {
        private readonly byte[] template = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fixtures", "protocol", "happy-path.bin"));
        private byte[]? current;
        private ulong sequence = 42;

        public byte[] Next(double x, double z, double heading)
        {
            var frame = (byte[])template.Clone();
            sequence += 2;
            BinaryPrimitives.WriteUInt64LittleEndian(frame.AsSpan(TelemetryProtocolV1.HeaderSequenceOffset), sequence);
            BinaryPrimitives.WriteUInt64LittleEndian(frame.AsSpan(TelemetryProtocolV1.HeaderWriterStateOffset),
                (ulong)(TelemetryWriterState.Initialized | TelemetryWriterState.Live));
            BinaryPrimitives.WriteUInt64LittleEndian(
                frame.AsSpan(TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotStateLowOffset), 0);
            var world = TelemetryProtocolV1.SnapshotOffset + TelemetryProtocolV1.SnapshotWorldOffset;
            WriteF64(frame, world + TelemetryProtocolV1.WorldPositionXOffset, x);
            WriteF64(frame, world + TelemetryProtocolV1.WorldPositionYOffset, 0);
            WriteF64(frame, world + TelemetryProtocolV1.WorldPositionZOffset, z);
            BinaryPrimitives.WriteInt32LittleEndian(
                frame.AsSpan(world + TelemetryProtocolV1.WorldHeadingOffset), BitConverter.SingleToInt32Bits((float)heading));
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

        public void Publish(byte[] frame)
        {
            _ = frame;
            Assert.Equal(TelemetryPollResult.Published, inner.Poll().Result);
        }

        public async Task DriveAsync(byte[] frame)
        {
            Publish(frame);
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

    private sealed class RecordingSpeech : ISpeechBackend
    {
        public Channel<(string Text, MessagePriority Priority)> Spoken { get; } = Channel.CreateUnbounded<(string, MessagePriority)>();

        public async Task<(string Text, MessagePriority Priority)> NextAsync()
            => await Spoken.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));

        public void EnsureAvailable() { }

        public void CancelSpeech() { }

        public ValueTask SpeakAsync(string text, MessagePriority priority, CancellationToken cancellationToken = default)
        {
            Spoken.Writer.TryWrite((text, priority));
            return ValueTask.CompletedTask;
        }
    }

    private sealed class Guard : IOutputGuard
    {
        public bool IsOutputAllowed { get; set; } = true;
    }
}
