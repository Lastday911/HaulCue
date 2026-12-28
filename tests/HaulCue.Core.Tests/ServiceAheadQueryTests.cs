using static HaulCue.Core.Tests.SyntheticServiceMap;

namespace HaulCue.Core.Tests;

public sealed class ServiceAheadQueryTests
{
    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric,
        "Tankstelle rechts in etwa 800 Metern. Kein Schlafplatz in der Nähe voraus. Pause fällig in 3 Stunden und 20 Minuten.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric,
        "Fuel station on the right in about 800 meters. No rest stop nearby ahead. Rest due in 3 hours and 20 minutes.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial,
        "Fuel station on the right in about 2600 feet. No rest stop nearby ahead. Rest due in 3 hours and 20 minutes.")]
    public void Query_names_the_next_fuel_station_and_the_time_until_rest(OutputLanguage language, UnitSystem units, string expected)
    {
        var answer = Query(Motorway().Build(), Truck(1000, 2, East), language, units, minutesUntilRest: 200);

        Assert.Equal(MessagePriority.Manual, answer.Priority);
        Assert.Equal(expected, answer.Text);
    }

    [Fact]
    public void One_place_with_both_services_is_named_once()
    {
        Assert.Equal(
            "Tankstelle und Schlafplatz rechts in etwa 800 Metern.",
            Query(Motorway("both").Build(), Truck(1000, 2, East)).Text);
    }

    [Fact]
    public void One_place_with_separate_entries_is_not_merged_into_one_sentence()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "both", 1700, 0)
            .Section(1, [(0, 0), (2000, 0)], forward: true, backward: true, forwardOpportunities:
            [
                Opportunity(1, "fuel", -500, "right"),
                Opportunity(1, "sleep", -100, "left"),
            ])
            .Build();

        Assert.Equal(
            "Tankstelle rechts in etwa 500 Metern. Schlafplatz links in etwa 900 Metern.",
            Query(index, Truck(1000, 2, East)).Text);
    }

    [Fact]
    public void The_nearest_place_of_each_kind_is_named_with_its_own_side_and_distance()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "sleep", 500, -30)
            .Place(2, "both", 1400, 30)
            .Place(3, "fuel", 1300, 0)
            .Section(1, [(0, 0), (2000, 0)], forward: true, backward: true, forwardOpportunities:
            [
                Opportunity(2, "both", -550, "right"),
                Opportunity(1, "sleep", -1480, "left"),
                Opportunity(3, "fuel", -760, "ahead", branches: 1),
            ])
            .Build();

        Assert.Equal(
            "Tankstelle voraus in etwa 1,1 Kilometern. Schlafplatz links in etwa 400 Metern.",
            Query(index, Truck(120, 2, East)).Text);
    }

    [Fact]
    public void A_place_that_needs_an_earlier_turn_is_not_offered()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1300, 630)
            .Section(1, [(0, 0), (1000, 0)], forwardOpportunities: [Opportunity(1, "fuel", 620, "right", branches: 1, turns: 1)])
            .Build();

        Assert.Equal(
            "Keine Tankstelle und kein Schlafplatz in der Nähe voraus.",
            Query(index, Truck(500, 2, East)).Text);
    }

    [Theory]
    [InlineData(0, "Keine Tankstelle und kein Schlafplatz in der Nähe voraus. Pause ist fällig.")]
    [InlineData(-30, "Keine Tankstelle und kein Schlafplatz in der Nähe voraus. Pause ist fällig.")]
    [InlineData(45, "Keine Tankstelle und kein Schlafplatz in der Nähe voraus. Pause fällig in 45 Minuten.")]
    public void Opposite_carriageway_reports_nothing_ahead_and_a_due_rest(int minutesUntilRest, string expected)
    {
        Assert.Equal(expected, Query(Motorway().Build(), Truck(1000, -22, West), minutesUntilRest: minutesUntilRest).Text);
    }

    [Theory]
    [InlineData(ServiceMapState.Missing, OutputLanguage.German, "Kartendaten fehlen. Bitte zuerst den Kartenimport ausführen.")]
    [InlineData(ServiceMapState.Outdated, OutputLanguage.German, "Kartendaten passen nicht zur Spielversion. Bitte den Kartenimport neu ausführen.")]
    [InlineData(ServiceMapState.Loading, OutputLanguage.German, "Kartendaten werden noch geladen.")]
    [InlineData(ServiceMapState.Invalid, OutputLanguage.German, "Kartendaten sind nicht lesbar. Bitte den Kartenimport neu ausführen.")]
    [InlineData(ServiceMapState.Missing, OutputLanguage.English, "Map data is missing. Run the map import first.")]
    [InlineData(ServiceMapState.Outdated, OutputLanguage.English, "Map data does not match the game version. Run the map import again.")]
    [InlineData(ServiceMapState.Loading, OutputLanguage.English, "Map data is still loading.")]
    [InlineData(ServiceMapState.Invalid, OutputLanguage.English, "Map data cannot be read. Run the map import again.")]
    public void Missing_coverage_is_never_reported_as_nothing_ahead(ServiceMapState state, OutputLanguage language, string expected)
    {
        var source = new FixedServiceMap(Motorway().Build(), state);

        var answer = CommandHandler.Execute(HotkeyCommand.ServicesAhead, Snapshot(Truck(1000, 2, East)), language, services: source);

        Assert.Equal(expected, answer.Text);
    }

    [Fact]
    public void Without_any_map_source_the_query_says_that_map_data_is_missing()
    {
        Assert.Equal(
            "Kartendaten fehlen. Bitte zuerst den Kartenimport ausführen.",
            CommandHandler.Execute(HotkeyCommand.ServicesAhead, Snapshot(Truck(1000, 2, East)), OutputLanguage.German).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Position nicht verfügbar. Das installierte Plugin überträgt sie noch nicht.")]
    [InlineData(OutputLanguage.English, "Position unavailable. The installed plugin does not transfer it yet.")]
    public void A_plugin_without_position_is_named_as_the_reason(OutputLanguage language, string expected)
    {
        Assert.Equal(expected, Query(Motorway().Build(), null, language).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Straße nicht sicher erkannt.")]
    [InlineData(OutputLanguage.English, "Road not recognized with certainty.")]
    public void An_uncertain_road_is_said_instead_of_guessed(OutputLanguage language, string expected)
    {
        Assert.Equal(expected, Query(Motorway().Build(), Truck(1000, 300, East), language).Text);
    }

    [Fact]
    public void Paused_game_answers_from_the_last_position_with_the_pause_prefix()
    {
        var source = new FixedServiceMap(Motorway().Build());
        var paused = Snapshot(Truck(1000, 2, East)) with { Status = TelemetryStatus.Paused };

        var text = CommandHandler.Execute(HotkeyCommand.ServicesAhead, paused, OutputLanguage.German, services: source).Text;

        Assert.EndsWith("Tankstelle rechts in etwa 800 Metern. Kein Schlafplatz in der Nähe voraus.", text);
        Assert.NotEqual("Tankstelle rechts in etwa 800 Metern. Kein Schlafplatz in der Nähe voraus.", text);
    }

    [Theory]
    [InlineData(20, "50 Metern")]
    [InlineData(74, "50 Metern")]
    [InlineData(75, "100 Metern")]
    [InlineData(949, "950 Metern")]
    [InlineData(975, "1 Kilometer")]
    [InlineData(1040, "1 Kilometer")]
    [InlineData(1260, "1,3 Kilometern")]
    public void Metric_distances_are_rounded_to_what_can_be_judged_while_driving(double metres, string expected)
    {
        var formatter = new ServiceAheadFormatter(OutputLanguage.German, UnitSystem.Metric);

        Assert.Equal(expected, formatter.Distance(metres));
    }

    [Theory]
    [InlineData(20, "100 feet")]
    [InlineData(500, "1600 feet")]
    [InlineData(1400, "0.9 miles")]
    [InlineData(1609.344, "1 mile")]
    public void Imperial_distances_use_feet_and_miles(double metres, string expected)
    {
        var formatter = new ServiceAheadFormatter(OutputLanguage.English, UnitSystem.Imperial);

        Assert.Equal(expected, formatter.Distance(metres));
    }

    private static Announcement Query(
        ServiceMapIndex index, WorldPlacementTelemetry? world,
        OutputLanguage language = OutputLanguage.German, UnitSystem units = UnitSystem.Metric, int? minutesUntilRest = null)
        => CommandHandler.Execute(
            HotkeyCommand.ServicesAhead, Snapshot(world, minutesUntilRest), language, units, new FixedServiceMap(index));

    private static TelemetrySnapshot Snapshot(WorldPlacementTelemetry? world, int? minutesUntilRest = null)
        => new(TelemetryStatus.Live, 1, 20, World: world, MinutesUntilRest: minutesUntilRest);
}
