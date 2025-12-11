using HaulCue.Core;

namespace HaulCue.Telemetry.Tests;

public sealed class TelemetryFeedSmokeTests
{
    [Fact]
    public async Task Current_and_updates_expose_ordered_immutable_snapshots()
    {
        var disconnected = new TelemetrySnapshot(TelemetryStatus.Disconnected, 0, null);
        var first = new TelemetrySnapshot(TelemetryStatus.Live, 1, 40d / 3.6d);
        var second = new TelemetrySnapshot(TelemetryStatus.Live, 2, 50d / 3.6d);
        var telemetry = new SyntheticTelemetryFeed(disconnected);

        await telemetry.PublishAsync(first);
        await telemetry.PublishAsync(second);

        await using var updates = telemetry.Updates.GetAsyncEnumerator();
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(first, updates.Current.Snapshot);
        Assert.True(await updates.MoveNextAsync());
        Assert.Equal(second, updates.Current.Snapshot);
        Assert.Equal(second, telemetry.Current);
    }
}
