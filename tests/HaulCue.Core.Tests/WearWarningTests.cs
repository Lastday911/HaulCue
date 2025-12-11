namespace HaulCue.Core.Tests;

public sealed class WearWarningTests
{
    [Fact]
    public void New_cargo_in_the_same_trailer_is_not_damage_to_the_old_cargo_but_body_wear_still_warns()
    {
        TelemetrySnapshot Load(string cargo, double ratio) => new(TelemetryStatus.Live, 1, 0,
            Job: new(true, CargoName: new(cargo), CargoDamageRatio: ratio),
            Trailers: [new(0, BodyWearRatio: ratio, CargoDamageRatio: ratio, Id: new("same owned trailer"))]);
        var engine = Engine();
        engine.Observe(Load("first job", 0));
        var messages = engine.Observe(Load("second job", .6));
        Assert.Equal(4, messages.Count);
        Assert.All(messages, message => Assert.Contains("Body wear", message.Text));
        Assert.DoesNotContain(messages, message => message.Text.Contains("Cargo damage", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Kritisch: LKW-Verschleiß, Motor, Schwelle 50 Prozent erreicht.")]
    [InlineData(OutputLanguage.English, "Critical: Truck wear, Engine, 50 percent threshold reached.")]
    public void Critical_wear_text_names_its_threshold_without_inventing_a_total(OutputLanguage language, string expected)
    {
        var engine = Engine(language);
        engine.Observe(Snapshot(0, .49));
        Assert.Equal(new Announcement(MessagePriority.Critical, expected), Assert.Single(engine.Observe(Snapshot(0, .5))));
    }

    public static IEnumerable<object[]> Categories()
    {
        string[] german = ["LKW-Verschleiß, Motor", "LKW-Verschleiß, Getriebe", "LKW-Verschleiß, Kabine", "LKW-Verschleiß, Fahrgestell", "LKW-Verschleiß, Räder",
            "Anhänger 10, Aufbauverschleiß", "Anhänger 10, Fahrgestellverschleiß", "Anhänger 10, Radverschleiß", "Anhänger 10, Frachtschaden", "Frachtschaden des Auftrags"];
        string[] english = ["Truck wear, Engine", "Truck wear, Transmission", "Truck wear, Cabin", "Truck wear, Chassis", "Truck wear, Wheels",
            "Trailer 10, Body wear", "Trailer 10, Chassis wear", "Trailer 10, Wheel wear", "Trailer 10, Cargo damage", "Job cargo damage"];
        for (var i = 0; i < german.Length; i++)
        {
            yield return [i, OutputLanguage.German, "Warnung: " + german[i] + ", Schwelle 5 Prozent erreicht."];
            yield return [i, OutputLanguage.English, "Warning: " + english[i] + ", 5 percent threshold reached."];
        }
    }

    [Theory]
    [MemberData(nameof(Categories))]
    public void All_separate_categories_have_exact_localized_names(int category, OutputLanguage language, string text)
    {
        var engine = Engine(language);
        Assert.Empty(engine.Observe(Snapshot(category, 0)));
        Assert.Equal(new Announcement(MessagePriority.Automatic, text), Assert.Single(engine.Observe(Snapshot(category, .05))));
        Assert.Empty(engine.Observe(Snapshot(category, .05)));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(10)]
    [InlineData(25)]
    [InlineData(50)]
    public void Each_threshold_uses_unrounded_values_and_one_point_repair_hysteresis(int threshold)
    {
        var engine = Engine();
        var value = threshold / 100d;
        engine.Observe(Snapshot(0, value - .005));
        Assert.Empty(engine.Observe(Snapshot(0, value - .0001)));
        var message = Assert.Single(engine.Observe(Snapshot(0, value)));
        Assert.Equal(threshold == 50 ? MessagePriority.Critical : MessagePriority.Automatic, message.Priority);
        for (var i = 0; i < 100; i++) Assert.Empty(engine.Observe(Snapshot(0, value)));
        Assert.Empty(engine.Observe(Snapshot(0, (threshold - .99) / 100)));
        Assert.Empty(engine.Observe(Snapshot(0, value)));
        Assert.Empty(engine.Observe(Snapshot(0, (threshold - 1) / 100d)));
        Assert.Single(engine.Observe(Snapshot(0, value)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-.1)]
    [InlineData(1.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Unknown_or_invalid_values_return_silently(double? ratio)
    {
        var engine = Engine();
        engine.Observe(Snapshot(0, 0));
        Assert.Empty(engine.Observe(Snapshot(0, ratio)));
        Assert.Empty(engine.Observe(Snapshot(0, 1)));
    }

    [Fact]
    public void All_ten_trailers_truck_and_job_categories_are_independent_and_critical_first()
    {
        TelemetrySnapshot Full(double value) => new(TelemetryStatus.Live, 1, 0,
            Wear: new(value, value, value, value, value), Job: new(true, CargoDamageRatio: value),
            Trailers: Enumerable.Range(0, 10).Select(i => new TrailerTelemetry(i, true, value, value, value, value)).ToArray());
        var engine = Engine();
        Assert.Empty(engine.Observe(Full(0)));
        var messages = engine.Observe(Full(1));
        Assert.Equal(184, messages.Count); // 46 categories, each crossing four thresholds.
        Assert.Equal(46, messages.Count(message => message.Priority == MessagePriority.Critical));
        Assert.All(messages.Take(46), message => Assert.Equal(MessagePriority.Critical, message.Priority));
        Assert.Equal(184, messages.Select(message => message.Text).Distinct().Count());
        Assert.Empty(engine.Observe(Full(1)));
    }

    [Fact]
    public void Baseline_pause_gap_and_profile_reset_never_create_damage_alerts()
    {
        var engine = Engine();
        Assert.Empty(engine.Observe(Snapshot(0, 1)));
        Assert.Empty(engine.Observe(Snapshot(0, 0), isBaseline: true));
        Assert.Empty(engine.Observe(Snapshot(0, 1) with { Status = TelemetryStatus.Paused }));
        Assert.Empty(engine.Observe(Snapshot(0, 1)));
        Assert.Empty(engine.Observe(Snapshot(0, 0) with { Status = TelemetryStatus.Stale }));
        Assert.Empty(engine.Observe(Snapshot(0, 1)));
    }

    [Fact]
    public void Replaced_known_truck_trailer_or_job_is_not_a_damage_crossing()
    {
        var truck = Engine();
        truck.Observe(Snapshot(0, 0) with { TruckIdentity = new(Id: new("truck-a")) });
        Assert.Empty(truck.Observe(Snapshot(0, 1) with { TruckIdentity = new(Id: new("truck-b")) }));
        var trailer = Engine();
        trailer.Observe(Snapshot(5, 0) with { Trailers = [new(9, BodyWearRatio: 0, Id: new("a"))] });
        Assert.Empty(trailer.Observe(Snapshot(5, 1) with { Trailers = [new(9, BodyWearRatio: 1, Id: new("b"))] }));
        var job = Engine();
        job.Observe(Snapshot(9, 0) with { Job = new(true, CargoDamageRatio: 0, CargoName: new("a")) });
        Assert.Empty(job.Observe(Snapshot(9, 1) with { Job = new(true, CargoDamageRatio: 1, CargoName: new("b")) }));
        Assert.Empty(job.Observe(Snapshot(9, 1) with { Job = new(false, CargoDamageRatio: 1) }));
        Assert.Empty(job.Observe(Snapshot(9, 1)));
    }

    private static TelemetryRuleEngine Engine(OutputLanguage language = OutputLanguage.English) => new([new WearWarningRule(language)]);
    private static TelemetrySnapshot Snapshot(int category, double? ratio) => new(TelemetryStatus.Live, 1, 0,
        Wear: category switch
        {
            0 => new(EngineRatio: ratio),
            1 => new(TransmissionRatio: ratio),
            2 => new(CabinRatio: ratio),
            3 => new(ChassisRatio: ratio),
            4 => new(WheelsRatio: ratio),
            _ => null
        },
        Trailers: category switch
        {
            5 => [new(9, BodyWearRatio: ratio)],
            6 => [new(9, ChassisWearRatio: ratio)],
            7 => [new(9, WheelsWearRatio: ratio)],
            8 => [new(9, CargoDamageRatio: ratio)],
            _ => null
        },
        Job: category == 9 ? new(true, CargoDamageRatio: ratio) : null);
}
