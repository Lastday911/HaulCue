using HaulCue.Core;

namespace HaulCue.App.Tests;

public sealed class ServiceMapStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "HaulCue-map-" + Guid.NewGuid());

    internal const string MotorwayIndex = """
        {
          "format": "haulcue-map-index",
          "formatVersion": 1,
          "game": { "id": "ets2", "version": "1.62.3.3" },
          "parameters": { "maxApproachMeters": 1500 },
          "places": [ { "id": 1, "kind": "fuel", "x": 1850, "z": 30, "y": 0 } ],
          "sections": [
            { "id": 1, "uid": "1", "length": 2000, "forward": true, "backward": false,
              "points": [[0, 0, 0], [2000, 0, 0]],
              "forwardOpportunities": [ { "place": 1, "kind": "fuel", "distance": -200, "side": "right", "branches": 0, "turns": 0 } ],
              "backwardOpportunities": [] },
            { "id": 2, "uid": "2", "length": 2000, "forward": true, "backward": false,
              "points": [[2000, -20, 0], [0, -20, 0]],
              "forwardOpportunities": [], "backwardOpportunities": [] }
          ]
        }
        """;

    [Fact]
    public async Task A_valid_index_becomes_ready_and_is_never_locked_or_changed()
    {
        var file = Write("map-index.json", MotorwayIndex);
        var before = File.ReadAllBytes(file);

        var store = new ServiceMapStore([file]);
        await store.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(ServiceMapState.Ready, store.State);
        Assert.Equal("1.62.3.3", store.Index!.GameVersion);
        Assert.Equal(2, store.Index.Sections.Count);
        using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    [Fact]
    public async Task Without_any_file_the_state_is_missing()
    {
        var store = new ServiceMapStore([Path.Combine(directory, "none", "map-index.json"), Path.Combine(directory, "map-index.json")]);
        await store.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(ServiceMapState.Missing, store.State);
        Assert.Null(store.Index);
    }

    [Fact]
    public async Task The_second_place_is_used_when_the_first_has_no_file()
    {
        var file = Write("map-index.json", MotorwayIndex);

        var store = new ServiceMapStore([Path.Combine(directory, "portable", "map-index.json"), file]);
        await store.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(ServiceMapState.Ready, store.State);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("""{"format":"haulcue-map-index","formatVersion":99,"game":{"version":"1.62.3.3"},"places":[],"sections":[]}""")]
    public async Task A_damaged_or_newer_file_is_invalid_and_does_not_fall_back_to_an_older_copy(string content)
    {
        var damaged = Write("first.json", content);
        var older = Write("second.json", MotorwayIndex);

        var store = new ServiceMapStore([damaged, older]);
        await store.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(ServiceMapState.Invalid, store.State);
        Assert.Null(store.Index);
    }

    [Theory]
    [InlineData("1.62.3.3", ServiceMapState.Ready)]
    [InlineData(" 1.62.3.3 ", ServiceMapState.Ready)]
    [InlineData(null, ServiceMapState.Ready)]
    [InlineData("1.63.0.1", ServiceMapState.Outdated)]
    public async Task Index_of_another_game_version_is_outdated_while_an_unknown_version_is_no_objection(
        string? runningVersion, ServiceMapState expected)
    {
        var store = new ServiceMapStore([Write("map-index.json", MotorwayIndex)], () => runningVersion);
        await store.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(expected, store.State);
        Assert.Equal(expected == ServiceMapState.Ready, store.Index is not null);
    }

    [Fact]
    public async Task The_game_version_is_checked_again_when_the_game_starts_later()
    {
        string? running = null;
        var store = new ServiceMapStore([Write("map-index.json", MotorwayIndex)], () => running);
        await store.Completion.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(ServiceMapState.Ready, store.State);

        running = "1.70.0.0";

        Assert.Equal(ServiceMapState.Outdated, store.State);
        Assert.Null(store.Index);
    }

    [Fact]
    public async Task Until_the_file_is_read_the_state_is_loading()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new ServiceMapStore(["anything"], openFile: _ =>
        {
            release.Task.Wait(TimeSpan.FromSeconds(10));
            return new MemoryStream(System.Text.Encoding.UTF8.GetBytes(MotorwayIndex));
        });

        Assert.Equal(ServiceMapState.Loading, store.State);
        Assert.Null(store.Index);
        release.SetResult();
        await store.Completion.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(ServiceMapState.Ready, store.State);
    }

    [Fact]
    public void Default_places_are_the_application_data_folder_and_the_import_programs_folder()
    {
        var files = ServiceMapStore.DefaultFiles(@"C:\portable\data", @"C:\Users\someone\AppData\Local");

        Assert.Equal(
            [@"C:\portable\data\map\map-index.json", @"C:\Users\someone\AppData\Local\HaulCue\map\map-index.json"],
            files);
    }

    [Fact]
    public void Running_game_version_is_read_rarely_and_retried_sooner_while_unknown()
    {
        var clock = new ManualTimeProvider();
        var reads = 0;
        string? answer = null;
        var version = new RunningGameVersion(clock, () => { reads++; return answer; });

        Assert.Null(version.Get());
        Assert.Null(version.Get());
        Assert.Equal(1, reads);
        answer = "1.62.3.3";
        clock.Advance(TimeSpan.FromSeconds(4));
        Assert.Null(version.Get());
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("1.62.3.3", version.Get());
        Assert.Equal(2, reads);
        answer = "1.63.0.0";
        clock.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal("1.62.3.3", version.Get());
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("1.63.0.0", version.Get());
        Assert.Equal(3, reads);
    }

    [Fact]
    public void A_failing_version_read_counts_as_unknown()
    {
        var version = new RunningGameVersion(new ManualTimeProvider(), () => throw new InvalidOperationException("process gone"));

        Assert.Null(version.Get());
    }

    private string Write(string name, string content)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose() { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
}
