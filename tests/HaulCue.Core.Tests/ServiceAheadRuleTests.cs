using static HaulCue.Core.Tests.SyntheticServiceMap;

namespace HaulCue.Core.Tests;

public sealed class ServiceAheadRuleTests
{
    private const double MotorwaySpeed = 25; // 90 km/h, 20 s of lead are 500 m

    [Fact]
    public void A_reachable_fuel_station_is_announced_once_with_side_and_distance_before_the_entry()
    {
        var rule = Rule(Motorway().Build());

        var heard = Drive(rule, from: 0, to: 1990, z: 2, heading: East);

        var announcement = Assert.Single(heard);
        // Only an explicit query or stop may cut this announcement off.
        Assert.Equal(MessagePriority.Guidance, announcement.Message.Priority);
        Assert.Equal("Tankstelle voraus, Einfahrt rechts in etwa 500 Metern.", announcement.Message.Text);
        Assert.InRange(1800 - announcement.X, 480, 500);
    }

    [Fact]
    public void Nothing_is_announced_on_the_opposite_carriageway()
    {
        var rule = Rule(Motorway().Build());

        Assert.Empty(Drive(rule, from: 1990, to: 0, z: -22, heading: West));
    }

    [Theory]
    [InlineData("fuel", OutputLanguage.German, UnitSystem.Metric, "Tankstelle voraus, Einfahrt rechts in etwa 500 Metern.")]
    [InlineData("sleep", OutputLanguage.German, UnitSystem.Metric, "Schlafplatz voraus, Einfahrt rechts in etwa 500 Metern.")]
    [InlineData("both", OutputLanguage.German, UnitSystem.Metric, "Tankstelle und Schlafplatz voraus, Einfahrt rechts in etwa 500 Metern.")]
    [InlineData("fuel", OutputLanguage.English, UnitSystem.Metric, "Fuel station ahead, entry on the right in about 500 meters.")]
    [InlineData("sleep", OutputLanguage.English, UnitSystem.Metric, "Rest stop ahead, entry on the right in about 500 meters.")]
    [InlineData("both", OutputLanguage.English, UnitSystem.Imperial, "Fuel station and rest stop ahead, entry on the right in about 1600 feet.")]
    [InlineData("fuel", OutputLanguage.German, UnitSystem.Imperial, "Tankstelle voraus, Einfahrt rechts in etwa 1600 Fuß.")]
    public void Announcement_names_the_kind_in_the_configured_language_and_units(
        string kind, OutputLanguage language, UnitSystem units, string expected)
    {
        var rule = Rule(Motorway(kind).Build(), language: language, units: units);

        Assert.Equal(expected, Assert.Single(Drive(rule, 0, 1990, 2, East)).Message.Text);
    }

    [Theory]
    [InlineData("left", "Tankstelle voraus, Einfahrt links in etwa 500 Metern.")]
    [InlineData("ahead", "Tankstelle voraus in etwa 500 Metern.")]
    public void Side_is_spoken_as_stored_and_left_out_when_the_place_lies_straight_ahead(string side, string expected)
    {
        var map = new SyntheticServiceMap()
            .Place(1, "fuel", 1850, 30)
            .Section(1, [(0, 0), (2000, 0)], forwardOpportunities: [Opportunity(1, "fuel", -200, side)]);

        Assert.Equal(expected, Assert.Single(Drive(Rule(map.Build()), 0, 1990, 2, East)).Message.Text);
    }

    [Fact]
    public void Lead_grows_with_speed_but_never_falls_below_the_minimum_distance()
    {
        var slow = Assert.Single(Drive(Rule(Motorway().Build()), 0, 1990, 2, East, speed: 5, step: 2));
        var fast = Assert.Single(Drive(Rule(Motorway().Build()), 0, 1990, 2, East, speed: 36, step: 4));

        Assert.Equal("Tankstelle voraus, Einfahrt rechts in etwa 250 Metern.", slow.Message.Text);
        Assert.Equal("Tankstelle voraus, Einfahrt rechts in etwa 700 Metern.", fast.Message.Text);
    }

    [Fact]
    public void A_first_position_or_a_baseline_inside_the_lead_zone_stays_silent()
    {
        var index = Motorway().Build();

        Assert.Empty(Drive(Rule(index), from: 1500, to: 1990, z: 2, heading: East));

        var rule = Rule(index);
        Assert.Empty(Drive(rule, from: 0, to: 1200, z: 2, heading: East));
        Assert.Empty(rule.Observe(Snapshot(Truck(1400, 2, East), MotorwaySpeed), isBaseline: true));
        Assert.Empty(Drive(rule, from: 1410, to: 1990, z: 2, heading: East, continued: true));
    }

    [Fact]
    public void A_jump_of_the_position_is_treated_like_a_new_start()
    {
        var rule = Rule(Motorway().Build());

        Assert.Empty(Drive(rule, from: 0, to: 300, z: 2, heading: East));
        Assert.Empty(Drive(rule, from: 1500, to: 1990, z: 2, heading: East, continued: true));
    }

    [Fact]
    public void Reset_forgets_the_earlier_drive()
    {
        var rule = Rule(Motorway().Build());
        Assert.Empty(Drive(rule, from: 0, to: 1200, z: 2, heading: East));

        rule.Reset();

        Assert.Empty(Drive(rule, from: 1500, to: 1990, z: 2, heading: East, continued: true));
    }

    [Fact]
    public void A_place_that_needs_an_earlier_turn_is_announced_only_after_that_turn()
    {
        // Section 1 leads to a junction; the station is reached only by turning
        // there. Section 2 is the road after the turn.
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1050, 230)
            .Section(1, [(0, 0), (1000, 0)], forwardOpportunities: [Opportunity(1, "fuel", 220, "right", branches: 1, turns: 1)])
            .Section(2, [(1020, 20), (1020, 300)], forwardOpportunities: [Opportunity(1, "fuel", -80, "left")])
            .Build();
        var rule = Rule(index);

        // On the first road the entry comes within the lead distance, but only for a driver who turns.
        Assert.Empty(Drive(rule, from: 0, to: 1000, z: 2, heading: East, speed: 15));
        var afterTurn = DriveSouth(rule, x: 1018, from: 30, to: 290, speed: 15);

        Assert.Equal("Tankstelle voraus, Einfahrt links in etwa 200 Metern.", Assert.Single(afterTurn).Message.Text);
    }

    [Fact]
    public void Going_straight_through_a_junction_does_not_delay_the_announcement()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "sleep", 1300, 30)
            .Section(1, [(0, 0), (1000, 0)], forwardOpportunities: [Opportunity(1, "sleep", 250, "right", branches: 1, turns: 0)])
            .Build();

        var heard = Assert.Single(Drive(Rule(index), 0, 990, 2, East));

        Assert.Equal("Schlafplatz voraus, Einfahrt rechts in etwa 500 Metern.", heard.Message.Text);
    }

    [Fact]
    public void A_stretch_without_a_known_road_inside_a_junction_does_not_swallow_the_announcement()
    {
        // 60 m of junction between the two sections carry no section at all.
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1500, 30)
            .Section(1, [(0, 0), (1000, 0)], forwardOpportunities: [Opportunity(1, "fuel", 460, "right", branches: 1, turns: 1)])
            .Section(2, [(1060, 0), (2000, 0)], forwardOpportunities: [Opportunity(1, "fuel", -540, "right")])
            .Build();

        var heard = Assert.Single(Drive(Rule(index), 0, 1900, 2, East));

        // First placed again 20 m before the second section begins.
        Assert.Equal("Tankstelle voraus, Einfahrt rechts in etwa 400 Metern.", heard.Message.Text);
    }

    [Fact]
    public void An_entry_that_can_no_longer_be_taken_in_time_is_not_announced()
    {
        // The road is joined 60 m before the entry at motorway speed.
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1500, 30)
            .Section(1, [(0, 0), (1000, 0)])
            .Section(2, [(1000, 0), (2000, 0)], forwardOpportunities: [Opportunity(1, "fuel", -940, "right")])
            .Build();
        var rule = Rule(index);
        Assert.Empty(Drive(rule, 900, 995, 2, East));

        Assert.Empty(Drive(rule, 1005, 1900, 2, East, continued: true));
    }

    [Fact]
    public void Two_places_behind_the_same_entry_become_one_announcement()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1850, 30)
            .Place(2, "sleep", 1880, 60)
            .Section(1, [(0, 0), (2000, 0)], forwardOpportunities:
            [
                Opportunity(1, "fuel", -200, "right"),
                Opportunity(2, "sleep", -180, "right"),
            ])
            .Build();

        var heard = Assert.Single(Drive(Rule(index), 0, 1990, 2, East));

        Assert.Equal("Tankstelle und Schlafplatz voraus, Einfahrt rechts in etwa 500 Metern.", heard.Message.Text);
    }

    [Fact]
    public void One_place_with_separate_entries_for_fuel_and_sleep_is_announced_at_each_entry()
    {
        // The pumps are entered on the right after 1500 m, the rest area of the same place on the left after 1900 m.
        var index = new SyntheticServiceMap()
            .Place(1, "both", 1700, 0)
            .Section(1, [(0, 0), (2000, 0)], forward: true, backward: true, forwardOpportunities:
            [
                Opportunity(1, "fuel", -500, "right"),
                Opportunity(1, "sleep", -100, "left"),
            ])
            .Build();

        var heard = Drive(Rule(index), 0, 1990, 2, East);

        Assert.Equal(
            ["Tankstelle voraus, Einfahrt rechts in etwa 500 Metern.", "Schlafplatz voraus, Einfahrt links in etwa 500 Metern."],
            heard.Select(item => item.Message.Text));
        Assert.Equal([1000d, 1400d], heard.Select(item => item.X));
    }

    [Fact]
    public void A_second_entry_to_the_same_service_of_a_place_is_not_announced_again()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1700, 30)
            .Section(1, [(0, 0), (2000, 0)], forwardOpportunities:
            [
                Opportunity(1, "fuel", -500, "right"),
                Opportunity(1, "fuel", -100, "right"),
            ])
            .Build();

        Assert.Single(Drive(Rule(index), 0, 1990, 2, East));
    }

    [Fact]
    public void A_place_announced_for_fuel_is_announced_for_sleep_once_rest_becomes_needed()
    {
        var rule = Rule(Motorway("both").Build(),
            new ServiceAnnouncementSettings(ServiceAnnouncementMode.Always, ServiceAnnouncementMode.WhenNeeded));

        var early = Drive(rule, 0, 1400, 2, East, minutesUntilRest: 600);
        var later = Drive(rule, 1410, 1990, 2, East, continued: true, minutesUntilRest: 100);

        Assert.Equal(["Tankstelle voraus, Einfahrt rechts in etwa 500 Metern."], early.Select(item => item.Message.Text));
        Assert.Equal(["Schlafplatz voraus, Einfahrt rechts in etwa 400 Metern."], later.Select(item => item.Message.Text));
    }

    [Fact]
    public void Places_on_different_sides_are_announced_separately()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1850, 30)
            .Place(2, "sleep", 1850, -30)
            .Section(1, [(0, 0), (2000, 0)], forward: true, backward: true, forwardOpportunities:
            [
                Opportunity(1, "fuel", -200, "right"),
                Opportunity(2, "sleep", -200, "left"),
            ])
            .Build();

        var heard = Drive(Rule(index), 0, 1990, 2, East);

        Assert.Equal(
            ["Tankstelle voraus, Einfahrt rechts in etwa 500 Metern.", "Schlafplatz voraus, Einfahrt links in etwa 500 Metern."],
            heard.Select(item => item.Message.Text));
    }

    [Theory]
    [InlineData(ServiceAnnouncementMode.Off, ServiceAnnouncementMode.Always, "Schlafplatz voraus, Einfahrt rechts in etwa 500 Metern.")]
    [InlineData(ServiceAnnouncementMode.Always, ServiceAnnouncementMode.Off, "Tankstelle voraus, Einfahrt rechts in etwa 500 Metern.")]
    [InlineData(ServiceAnnouncementMode.Off, ServiceAnnouncementMode.Off, null)]
    public void Each_kind_can_be_switched_off_on_its_own(
        ServiceAnnouncementMode fuel, ServiceAnnouncementMode rest, string? expected)
    {
        var rule = Rule(Motorway("both").Build(), new ServiceAnnouncementSettings(fuel, rest));

        Assert.Equal(expected, Drive(rule, 0, 1990, 2, East).Select(item => item.Message.Text).SingleOrDefault());
    }

    [Theory]
    [InlineData(80d, 600, null)]
    [InlineData(25d, 600, "Tankstelle voraus, Einfahrt rechts in etwa 500 Metern.")]
    [InlineData(80d, 120, "Schlafplatz voraus, Einfahrt rechts in etwa 500 Metern.")]
    [InlineData(20d, 60, "Tankstelle und Schlafplatz voraus, Einfahrt rechts in etwa 500 Metern.")]
    [InlineData(null, null, "Tankstelle voraus, Einfahrt rechts in etwa 500 Metern.")]
    public void When_needed_mode_follows_fuel_level_and_time_until_rest(double? fuelPercent, int? minutesUntilRest, string? expected)
    {
        var rule = Rule(Motorway("both").Build(),
            new ServiceAnnouncementSettings(ServiceAnnouncementMode.WhenNeeded, ServiceAnnouncementMode.WhenNeeded));

        var heard = Drive(rule, 0, 1990, 2, East,
            fuel: fuelPercent is { } percent ? new FuelTelemetry(percent, 100) : null, minutesUntilRest: minutesUntilRest);

        Assert.Equal(expected, heard.Select(item => item.Message.Text).SingleOrDefault());
    }

    [Fact]
    public void Reversing_or_a_missing_position_announces_nothing_and_does_not_lose_the_drive()
    {
        var rule = Rule(Motorway().Build());
        Assert.Empty(Drive(rule, 0, 1200, 2, East));

        Assert.Empty(rule.Observe(Snapshot(Truck(1210, 2, East), -3), isBaseline: false));
        Assert.Empty(rule.Observe(Snapshot(null, MotorwaySpeed), isBaseline: false));

        Assert.Single(Drive(rule, 1220, 1990, 2, East, continued: true));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(-0.29)]
    [InlineData(-5)]
    public void Even_slow_rolling_backwards_inside_the_lead_announces_nothing(double reverseSpeed)
    {
        var rule = Rule(Motorway().Build());
        Assert.Empty(Drive(rule, 0, 1540, 2, East, speed: 5));

        // 248 m before the entry, inside the 250 m lead of a slow truck.
        Assert.Empty(rule.Observe(Snapshot(Truck(1552, 2, East), reverseSpeed), isBaseline: false));

        var forwardAgain = rule.Observe(Snapshot(Truck(1553, 2, East), 5), isBaseline: false);
        Assert.Equal("Tankstelle voraus, Einfahrt rechts in etwa 250 Metern.", Assert.Single(forwardAgain).Text);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-0.02)]
    public void Standstill_with_sensor_noise_is_not_taken_for_reversing(double speed)
    {
        var rule = Rule(Motorway().Build());
        Assert.Empty(Drive(rule, 0, 1540, 2, East, speed: 5));

        Assert.Single(rule.Observe(Snapshot(Truck(1552, 2, East), speed), isBaseline: false));
    }

    [Fact]
    public void After_leaving_the_area_the_same_place_is_announced_again()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1850, 30)
            .Section(1, [(0, 0), (2000, 0)], forwardOpportunities: [Opportunity(1, "fuel", -200, "right")])
            .Section(2, [(2000, 0), (6000, 0)])
            .Section(3, [(6000, 0), (6000, 400), (0, 400), (0, 0)])
            .Build();
        var rule = Rule(index);

        Assert.Single(Drive(rule, 0, 1990, 2, East));
        Assert.Empty(Drive(rule, 2000, 5990, 2, East, continued: true));
        // Back to the start by another road, without any jump of the position.
        for (var z = 10d; z <= 390; z += 10) Assert.Empty(rule.Observe(Snapshot(Truck(5998, z, South), MotorwaySpeed), false));
        for (var x = 5990d; x >= 10; x -= 10) Assert.Empty(rule.Observe(Snapshot(Truck(x, 398, West), MotorwaySpeed), false));
        for (var z = 390d; z >= 10; z -= 10) Assert.Empty(rule.Observe(Snapshot(Truck(2, z, North), MotorwaySpeed), false));

        Assert.Single(Drive(rule, 10, 1990, 2, East, continued: true));
    }

    [Theory]
    [InlineData(ServiceMapState.Missing)]
    [InlineData(ServiceMapState.Loading)]
    [InlineData(ServiceMapState.Outdated)]
    [InlineData(ServiceMapState.Invalid)]
    public void Without_a_usable_map_the_rule_is_silent(ServiceMapState state)
    {
        var source = new FixedServiceMap(Motorway().Build(), state);
        var rule = new ServiceAheadRule(source, new ServiceAnnouncementSettings(), OutputLanguage.German, UnitSystem.Metric);

        Assert.Empty(Drive(rule, 0, 1990, 2, East));
    }

    [Fact]
    public void A_map_that_finishes_loading_during_the_drive_starts_quietly()
    {
        var source = new FixedServiceMap(Motorway().Build(), ServiceMapState.Loading);
        var rule = new ServiceAheadRule(source, new ServiceAnnouncementSettings(), OutputLanguage.German, UnitSystem.Metric);
        Assert.Empty(Drive(rule, 0, 1500, 2, East));

        source.State = ServiceMapState.Ready;

        Assert.Empty(Drive(rule, 1510, 1990, 2, East, continued: true));
    }

    [Fact]
    public void Engine_runs_the_rule_only_on_live_data_and_passes_baselines_on()
    {
        var engine = new TelemetryRuleEngine([], [Rule(Motorway().Build())]);
        List<string> heard = [];
        for (var x = 0d; x <= 1200; x += 10)
            heard.AddRange(engine.Observe(Snapshot(Truck(x, 2, East), MotorwaySpeed)).Select(message => message.Text));
        // A pause inside the lead zone resets the engine; resuming is a baseline.
        heard.AddRange(engine.Observe(Snapshot(Truck(1400, 2, East), MotorwaySpeed) with { Status = TelemetryStatus.Paused }).Select(message => message.Text));
        for (var x = 1400d; x <= 1990; x += 10)
            heard.AddRange(engine.Observe(Snapshot(Truck(x, 2, East), MotorwaySpeed)).Select(message => message.Text));

        Assert.Empty(heard);

        var second = new TelemetryRuleEngine([], [Rule(Motorway().Build())]);
        for (var x = 0d; x <= 1990; x += 10)
            heard.AddRange(second.Observe(Snapshot(Truck(x, 2, East), MotorwaySpeed)).Select(message => message.Text));
        Assert.Equal(["Tankstelle voraus, Einfahrt rechts in etwa 500 Metern."], heard);
    }

    [Fact]
    public void Stateful_rules_do_not_change_the_replay_state_of_the_threshold_rules()
    {
        var plain = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.German)]);
        var extended = new TelemetryRuleEngine([new FuelWarningRule(OutputLanguage.German)], [Rule(Motorway().Build())]);
        var snapshot = Snapshot(Truck(0, 2, East), MotorwaySpeed) with { Fuel = new(40, 100) };
        plain.Observe(snapshot);
        extended.Observe(snapshot);

        var state = plain.CaptureReplayState(snapshot);

        Assert.Equal(state.Armed.Select(slots => slots.Count), extended.CaptureReplayState(snapshot).Armed.Select(slots => slots.Count));
        extended.RestoreReplayState(snapshot, state);
    }

    private static ServiceAheadRule Rule(
        ServiceMapIndex index,
        ServiceAnnouncementSettings? settings = null,
        OutputLanguage language = OutputLanguage.German,
        UnitSystem units = UnitSystem.Metric)
        => new(new FixedServiceMap(index), settings ?? new ServiceAnnouncementSettings(), language, units);

    private static TelemetrySnapshot Snapshot(
        WorldPlacementTelemetry? world, double speed, FuelTelemetry? fuel = null, int? minutesUntilRest = null)
        => new(TelemetryStatus.Live, 1, speed, Fuel: fuel, World: world, MinutesUntilRest: minutesUntilRest);

    // Drives along a west-east line. Without "continued" the first sample is the
    // first position the rule ever sees.
    private static List<(double X, Announcement Message)> Drive(
        ServiceAheadRule rule, double from, double to, double z, double heading,
        double speed = MotorwaySpeed, double step = 10, bool continued = false,
        FuelTelemetry? fuel = null, int? minutesUntilRest = null)
    {
        _ = continued;
        List<(double, Announcement)> heard = [];
        var direction = to >= from ? 1 : -1;
        for (var x = from; direction > 0 ? x <= to : x >= to; x += direction * step)
        {
            foreach (var message in rule.Observe(Snapshot(Truck(x, z, heading), speed, fuel, minutesUntilRest), isBaseline: false))
                heard.Add((x, message));
        }

        return heard;
    }

    private static List<(double Z, Announcement Message)> DriveSouth(ServiceAheadRule rule, double x, double from, double to, double speed)
    {
        List<(double, Announcement)> heard = [];
        for (var z = from; z <= to; z += 5)
        {
            foreach (var message in rule.Observe(Snapshot(Truck(x, z, South), speed), isBaseline: false))
                heard.Add((z, message));
        }

        return heard;
    }
}
