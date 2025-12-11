namespace HaulCue.Core.Tests;

public sealed class TelemetryRuleEngineTests
{
    [Fact]
    public void First_valid_snapshot_and_explicit_baselines_never_warn()
    {
        var engine = Engine();
        Assert.Empty(engine.Observe(Snapshot(60)));
        Assert.Empty(engine.Observe(Snapshot(60)));
        Assert.Empty(engine.Observe(Snapshot(40), isBaseline: true));
        Assert.Single(engine.Observe(Snapshot(60)));
        Assert.Empty(engine.Observe(Snapshot(60), isBaseline: true));
        Assert.Empty(engine.Observe(Snapshot(60)));
    }

    [Fact]
    public void Active_conditions_do_not_repeat_and_rearm_requires_explicit_safe_condition()
    {
        var engine = Engine();
        Assert.Empty(engine.Observe(Snapshot(30)));
        Assert.Single(engine.Observe(Snapshot(60)));
        for (var i = 0; i < 100; i++) Assert.Empty(engine.Observe(Snapshot(60)));
        Assert.Empty(engine.Observe(Snapshot(49))); // inactive but not safe enough to rearm
        Assert.Empty(engine.Observe(Snapshot(60)));
        Assert.Empty(engine.Observe(Snapshot(40)));
        Assert.Single(engine.Observe(Snapshot(50)));
    }

    [Theory]
    [InlineData(TelemetryStatus.Paused)]
    [InlineData(TelemetryStatus.Stale)]
    [InlineData(TelemetryStatus.Disconnected)]
    [InlineData(TelemetryStatus.Failed)]
    [InlineData(TelemetryStatus.Incompatible)]
    public void Pauses_and_unavailable_periods_resume_with_a_quiet_baseline(TelemetryStatus status)
    {
        var engine = Engine();
        engine.Observe(Snapshot(30));
        Assert.Empty(engine.Observe(Snapshot(60) with { Status = status }));
        Assert.Empty(engine.Observe(Snapshot(60)));
        Assert.Empty(engine.Observe(Snapshot(40)));
        Assert.Single(engine.Observe(Snapshot(60)));
    }

    [Fact]
    public void Missing_or_absent_fields_return_as_a_baseline_not_an_inferred_crossing()
    {
        var engine = Engine();
        engine.Observe(Snapshot(30));
        Assert.Empty(engine.Observe(Snapshot(null)));
        Assert.Empty(engine.Observe(Snapshot(60)));
        engine.Reset();
        Assert.Empty(engine.Observe(Snapshot(60)));
    }

    [Fact]
    public void Output_priorities_and_rule_order_are_deterministic()
    {
        var engine = new TelemetryRuleEngine([
            new TestRule("automatic", MessagePriority.Automatic),
            new TestRule("critical", MessagePriority.Critical),
            new TestRule("other critical", MessagePriority.Critical)]);
        engine.Observe(Snapshot(30));
        Assert.Equal(["critical", "other critical", "automatic"], engine.Observe(Snapshot(60)).Select(m => m.Text));
    }

    [Fact]
    public void No_product_rules_means_no_inferred_job_or_trailer_events()
    {
        var engine = new TelemetryRuleEngine([]);
        engine.Observe(Snapshot(0) with { Job = new(true), Trailers = [new(0, true)] });
        Assert.Empty(engine.Observe(Snapshot(0) with { Job = new(false), Trailers = [] }));
    }

    private static TelemetrySnapshot Snapshot(double? value) => new(TelemetryStatus.Live, 1, value);
    private static TelemetryRuleEngine Engine() => new([new TestRule("test threshold", MessagePriority.Automatic)]);

    // A synthetic condition exercises the public engine seam; it is not a product speed warning.
    private sealed class TestRule(string text, MessagePriority priority) : ITelemetryRule
    {
        public IReadOnlyList<RuleSignal> Evaluate(TelemetrySnapshot snapshot) =>
            [new("condition", snapshot.SpeedMetresPerSecond is { } value ? value >= 50 : null,
                snapshot.SpeedMetresPerSecond <= 40, new Announcement(priority, text))];
    }
}
