namespace HaulCue.Core.Tests;

public sealed class RuleReplayStateTests
{
    [Fact]
    public void Mid_session_checkpoint_preserves_hysteresis_without_serializing_identifying_keys()
    {
        var rules = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.English)]);
        TelemetrySnapshot Fuel(double value) => new(TelemetryStatus.Live, 1, 5, Fuel: new(value, 100),
            TruckIdentity: new(Id: new("private-name")));
        rules.Observe(Fuel(30));
        Assert.Single(rules.Observe(Fuel(19)));
        rules.Observe(Fuel(22)); // Not rearmed: three percentage points above required.
        var firstRecorded = Fuel(19);
        var state = rules.CaptureReplayState(firstRecorded);
        Assert.DoesNotContain("private-name", System.Text.Json.JsonSerializer.Serialize(state));
        var replay = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.English)]);
        var redacted = firstRecorded with { TruckIdentity = new(Id: new("anonymous")) };
        replay.RestoreReplayState(redacted, state);
        Assert.Equal(rules.Observe(firstRecorded), replay.Observe(redacted));
        Assert.Equal(rules.Observe(Fuel(9)), replay.Observe(redacted with { Fuel = new(9, 100) }));
    }
}
