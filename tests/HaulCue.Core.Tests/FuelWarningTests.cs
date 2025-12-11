namespace HaulCue.Core.Tests;

public sealed class FuelWarningTests
{
    [Fact]
    public void A_changed_truck_or_tank_capacity_starts_a_new_quiet_fuel_baseline()
    {
        var engine = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.English)]);
        engine.Observe(Snapshot(80) with { TruckIdentity = new(Id: new("a")) });
        Assert.Empty(engine.Observe(Snapshot(3) with { TruckIdentity = new(Id: new("b")) }));
        engine.Observe(Snapshot(80));
        Assert.Empty(engine.Observe(Snapshot(3) with { Fuel = new(3, 200) }));
    }

    [Theory]
    [InlineData(OutputLanguage.German, 20, "Kraftstoffwarnung: höchstens 20 Prozent.")]
    [InlineData(OutputLanguage.German, 10, "Kraftstoffwarnung: höchstens 10 Prozent.")]
    [InlineData(OutputLanguage.German, 5, "Kritischer Kraftstoff: höchstens 5 Prozent.")]
    [InlineData(OutputLanguage.English, 20, "Fuel warning: at or below 20 percent.")]
    [InlineData(OutputLanguage.English, 10, "Fuel warning: at or below 10 percent.")]
    [InlineData(OutputLanguage.English, 5, "Critical fuel: at or below 5 percent.")]
    public void Each_downward_threshold_has_exact_text_priority_and_three_point_rearm(OutputLanguage language, int threshold, string text)
    {
        var engine = new TelemetryRuleEngine([new FuelWarningRule(language)]);
        Assert.Empty(engine.Observe(Snapshot(threshold + 1)));
        Assert.Empty(engine.Observe(Snapshot(threshold + .01)));
        Assert.Equal(new Announcement(threshold == 5 ? MessagePriority.Critical : MessagePriority.Automatic, text),
            Assert.Single(engine.Observe(Snapshot(threshold))));
        for (var i = 0; i < 100; i++) Assert.Empty(engine.Observe(Snapshot(threshold)));
        Assert.Empty(engine.Observe(Snapshot(threshold + 2.99)));
        Assert.Empty(engine.Observe(Snapshot(threshold)));
        Assert.Empty(engine.Observe(Snapshot(threshold + 3)));
        Assert.Single(engine.Observe(Snapshot(threshold)));
    }

    [Theory]
    [InlineData(TelemetryStatus.Paused)]
    [InlineData(TelemetryStatus.Stale)]
    [InlineData(TelemetryStatus.Disconnected)]
    public void Interrupted_data_and_resumption_are_silent(TelemetryStatus status)
    {
        var engine = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.English)]);
        engine.Observe(Snapshot(80));
        Assert.Empty(engine.Observe(Snapshot(3) with { Status = status }));
        Assert.Empty(engine.Observe(Snapshot(3)));
        Assert.Empty(engine.Observe(Snapshot(80), isBaseline: true));
        Assert.Empty(engine.Observe(Snapshot(3), isBaseline: true));
    }

    [Theory]
    [InlineData(null, 100d)]
    [InlineData(10d, null)]
    [InlineData(10d, 0d)]
    [InlineData(-1d, 100d)]
    [InlineData(101d, 100d)]
    [InlineData(double.NaN, 100d)]
    [InlineData(1d, double.PositiveInfinity)]
    public void Invalid_or_unknown_fuel_breaks_crossing_evidence(double? amount, double? capacity)
    {
        var engine = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.German)]);
        engine.Observe(Snapshot(80));
        Assert.Empty(engine.Observe(Snapshot(80) with { Fuel = new(amount, capacity) }));
        Assert.Empty(engine.Observe(Snapshot(3)));
    }

    [Fact]
    public void One_large_drop_reports_each_crossed_threshold_once_with_critical_first()
    {
        var engine = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.English)]);
        engine.Observe(Snapshot(80));
        Assert.Equal(["Critical fuel: at or below 5 percent.", "Fuel warning: at or below 20 percent.", "Fuel warning: at or below 10 percent."],
            engine.Observe(Snapshot(0)).Select(message => message.Text));
        Assert.Empty(engine.Observe(Snapshot(0)));
    }

    private static TelemetrySnapshot Snapshot(double percent) => new(TelemetryStatus.Live, 1, 0, Fuel: new(percent, 100));
}
