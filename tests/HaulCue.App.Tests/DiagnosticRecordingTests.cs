using HaulCue.Core;
using HaulCue.Telemetry;

namespace HaulCue.App.Tests;

public sealed class DiagnosticRecordingTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "HaulCue-recording-" + Guid.NewGuid());

    [Fact]
    public async Task Stop_has_a_deadline_even_when_disk_does_not_complete_a_write()
    {
        var disk = new BlockedDisk();
        using var recorder = new DiagnosticRecorder(directory, openFile: _ => disk);
        recorder.Start();
        await disk.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            await recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(4));
            Assert.Equal("write-timeout", recorder.LastStopReason);
            Assert.False(recorder.IsRecording);
        }
        finally { disk.Release.TrySetResult(); }
    }

    [Fact]
    public async Task Blocked_disk_does_not_block_live_updates_and_overflow_is_explicit()
    {
        var disk = new BlockedDisk();
        using var recorder = new DiagnosticRecorder(directory, openFile: _ => disk);
        recorder.Start();
        await disk.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            for (var i = 0; i < 300; i++) recorder.Observe(new(new(TelemetryStatus.Live, i, i)));
            Assert.False(recorder.IsRecording);
            Assert.Equal("overflow", recorder.LastStopReason);
        }
        finally { disk.Release.TrySetResult(); }
        await recorder.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("overflow", System.Text.Encoding.UTF8.GetString(disk.ToArray()));
    }

    private sealed class BlockedDisk : MemoryStream
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            await base.WriteAsync(buffer, cancellationToken);
        }
    }

    [Fact]
    public async Task Explicit_names_option_preserves_text_and_timeline_and_dispose_closes_the_file()
    {
        var clock = new ManualTimeProvider();
        using (var recorder = new DiagnosticRecorder(directory, includeNames: true, clock: clock))
        {
            recorder.Start();
            clock.Advance(TimeSpan.FromSeconds(2));
            recorder.Observe(new(new(TelemetryStatus.Live, 1, 5, Job: new(true, CargoName: new("Synthetic cargo")))));
            clock.Advance(TimeSpan.FromSeconds(3));
            recorder.Observe(new(new(TelemetryStatus.Paused, 2, 5), TelemetryUpdateKind.Status), outputAllowed: false);
            await Task.Yield();
        }
        var file = Assert.Single(Directory.GetFiles(directory));
        var entries = DiagnosticReplay.Read(file);
        Assert.Equal("Synthetic cargo", entries[0].Update!.Snapshot.Job!.CargoName!.Value);
        Assert.Equal(TimeSpan.FromSeconds(2).Ticks, entries[0].ElapsedTicks);
        Assert.Equal(TimeSpan.FromSeconds(5).Ticks, entries[1].ElapsedTicks);
        Assert.False(entries[1].OutputAllowed);
        Assert.Equal(TelemetryStatus.Paused, entries[1].Update!.Snapshot.Status);
        Assert.Contains("shutdown", File.ReadAllText(file));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task World_position_is_left_out_unless_explicitly_enabled_even_when_names_are_included(bool includeNames)
    {
        var placement = new WorldPlacementTelemetry(-12_345.5, 87.25, 6_789.125, 0.25);
        using (var recorder = new DiagnosticRecorder(directory, includeNames: includeNames))
        {
            recorder.Start();
            recorder.Observe(new(new(TelemetryStatus.Live, 1, 5, World: placement, MinutesUntilRest: 437)));
            await recorder.StopAsync();
        }

        var file = Assert.Single(Directory.GetFiles(directory));
        var snapshot = Assert.Single(DiagnosticReplay.Read(file)).Update!.Snapshot;
        Assert.Null(snapshot.World);
        Assert.Equal(437, snapshot.MinutesUntilRest);
        Assert.DoesNotContain("12345.5", File.ReadAllText(file));
        Assert.DoesNotContain("6789.125", File.ReadAllText(file));
    }

    [Fact]
    public async Task Explicit_position_option_records_the_world_placement_for_replay()
    {
        var placement = new WorldPlacementTelemetry(-12_345.5, 87.25, 6_789.125, 0.25);
        using (var recorder = new DiagnosticRecorder(directory, includePosition: true))
        {
            recorder.Start();
            recorder.Observe(new(new(TelemetryStatus.Live, 1, 5, World: placement,
                Job: new(true, CargoName: new("private cargo")))));
            await recorder.StopAsync();
        }

        var file = Assert.Single(Directory.GetFiles(directory));
        Assert.Equal(placement, Assert.Single(DiagnosticReplay.Read(file)).Update!.Snapshot.World);
        Assert.DoesNotContain("private", File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Unwritable_recording_stops_without_throwing_into_the_live_reader()
    {
        Directory.CreateDirectory(directory);
        var blocked = Path.Combine(directory, "blocked");
        File.WriteAllText(blocked, "synthetic");
        using var recorder = new DiagnosticRecorder(blocked);
        recorder.Start();
        recorder.Observe(new(new(TelemetryStatus.Live, 1, 1)));
        await recorder.StopAsync();
        Assert.False(recorder.IsRecording);
        Assert.Equal("write-error", recorder.LastStopReason);
    }

    [Theory]
    [InlineData("{\"Schema\":1,\"Sequence\":0,\"ElapsedTicks\":0}\n")]
    [InlineData("{\"Schema\":2,\"Sequence\":0,\"ElapsedTicks\":0}\n")]
    [InlineData("{\"Schema\":1,\"Sequence\":0,\"ElapsedTicks\":0}\n{\"Schema\":1,\"Sequence\":2,\"ElapsedTicks\":0,\"EndReason\":\"manual\"}\n")]
    public void Replay_rejects_truncated_incompatible_and_reordered_files(string text)
    {
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, "synthetic.haulcue.jsonl");
        File.WriteAllText(file, text);
        Assert.Throws<InvalidDataException>(() => DiagnosticReplay.Read(file));
    }

    [Fact]
    public async Task Two_hour_deadline_stops_even_without_telemetry_and_allows_a_new_recording()
    {
        var clock = new ManualTimeProvider();
        using var recorder = new DiagnosticRecorder(directory, clock: clock);
        Assert.True(recorder.Start());
        Assert.False(recorder.Start());
        clock.Advance(TimeSpan.FromHours(2));
        Assert.False(recorder.IsRecording);
        await recorder.StopAsync();
        Assert.Equal("duration", recorder.LastStopReason);
        Assert.Empty(DiagnosticReplay.Read(Assert.Single(Directory.GetFiles(directory))));
        Assert.True(recorder.Start());
        await recorder.StopAsync();
        Assert.Equal(2, Directory.GetFiles(directory).Length);
    }

    [Fact]
    public async Task Size_cap_keeps_a_clean_readable_prefix_including_footer()
    {
        using var recorder = new DiagnosticRecorder(directory, maximumBytes: 4096);
        recorder.Start();
        for (var i = 0; i < 10; i++) recorder.Observe(new(new(TelemetryStatus.Live, i, i)));
        await recorder.StopAsync();
        var file = Assert.Single(Directory.GetFiles(directory));
        Assert.InRange(new FileInfo(file).Length, 1, 4096);
        Assert.Equal("size", recorder.LastStopReason);
        Assert.NotEmpty(DiagnosticReplay.Read(file));
    }

    [Fact]
    public async Task Recording_is_opt_in_and_round_trips_baselines_events_and_redacted_identity()
    {
        using var recorder = new DiagnosticRecorder(directory);
        var first = new TelemetryUpdate(new(TelemetryStatus.Live, 1, 10,
            Fuel: new(40, 100), TruckIdentity: new(Id: new("private-truck"), LicensePlate: new("PRIVATE-123")),
            Job: new(true, CargoName: new("private cargo"))));
        recorder.Observe(first);
        Assert.False(Directory.Exists(directory));
        Assert.True(recorder.Start());
        recorder.Observe(first);
        recorder.Observe(first with
        {
            Snapshot = first.Snapshot with { Revision = 2, Fuel = new(19, 100) },
            Events = [new(7, GameplayEventType.JobDelivered, 123, Text: new("private destination"))]
        });
        await recorder.StopAsync();
        var file = Assert.Single(Directory.GetFiles(directory));
        var text = File.ReadAllText(file);
        Assert.DoesNotContain("private", text, StringComparison.OrdinalIgnoreCase);
        var entries = DiagnosticReplay.Read(file);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry => Assert.NotNull(entry.Update));
        Assert.Equal(TelemetryUpdateKind.Continuous, entries[0].Update!.Kind);
        Assert.NotNull(entries[0].RuleState);
        Assert.Equal(7UL, Assert.Single(entries[1].Update!.Events).Id);
        Assert.Equal(entries[0].Update!.Snapshot.TruckIdentity, entries[1].Update!.Snapshot.TruckIdentity);
        var rules = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.German)]);
        Assert.Empty(rules.Observe(entries[0].Update!.Snapshot, true));
        Assert.Single(rules.Observe(entries[1].Update!.Snapshot));
    }

    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
