using static HaulCue.Core.Tests.SyntheticServiceMap;

namespace HaulCue.Core.Tests;

// The query finds the nearest road and hands a ready "goto" console
// command to the clipboard. HaulCue itself presses nothing in the game.
public sealed class NearestRoadQueryTests
{
    [Theory]
    [InlineData(OutputLanguage.German, UnitSystem.Metric, "Nächste Straße in etwa 60 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.")]
    [InlineData(OutputLanguage.English, UnitSystem.Metric, "Nearest road in about 60 meters. Goto command copied. Lane position unknown, point on the centre line.")]
    [InlineData(OutputLanguage.English, UnitSystem.Imperial, "Nearest road in about 200 feet. Goto command copied. Lane position unknown, point on the centre line.")]
    public void The_query_names_the_distance_and_copies_the_console_command(
        OutputLanguage language, UnitSystem units, string expected)
    {
        var clipboard = new Clipboard();

        var answer = Query(EastboundRoad(), Truck(1000, 60, North), clipboard, language, units);

        Assert.Equal(MessagePriority.Manual, answer.Priority);
        Assert.Equal(expected, answer.Text);
        // x; height half a metre above the road; z; console yaw facing east in radians; level pitch.
        Assert.Equal(["goto 1000.00;0.50;0.00;1.5708;0"], clipboard.Texts);
    }

    [Fact]
    public void The_nearer_of_two_roads_is_chosen()
    {
        var index = new SyntheticServiceMap()
            .Section(1, [(0, 0), (2000, 0)])
            .Section(2, [(0, 100), (2000, 100)])
            .Build();
        var clipboard = new Clipboard();

        var answer = Query(index, Truck(1000, 60, North), clipboard);

        Assert.Equal("Nächste Straße in etwa 40 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", answer.Text);
        Assert.Equal(["goto 1000.00;0.50;100.00;1.5708;0"], clipboard.Texts);
    }

    [Fact]
    public void A_road_far_outside_the_usual_road_assignment_is_still_found()
    {
        var clipboard = new Clipboard();

        var answer = Query(EastboundRoad(), Truck(1000, 700, North), clipboard);

        Assert.Equal("Nächste Straße in etwa 700 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", answer.Text);
        Assert.Equal(["goto 1000.00;0.50;0.00;1.5708;0"], clipboard.Texts);
    }

    [Fact]
    public void Beyond_the_end_of_a_road_the_point_stays_clear_of_the_end()
    {
        var clipboard = new Clipboard();

        var answer = Query(EastboundRoad(), Truck(2300, 400, North), clipboard);

        Assert.Equal("Nächste Straße in etwa 500 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", answer.Text);
        Assert.Equal(["goto 1995.00;0.50;0.00;1.5708;0"], clipboard.Texts);
    }

    [Fact]
    public void A_short_section_keeps_the_point_away_from_both_prefab_boundaries()
    {
        var index = new SyntheticServiceMap()
            .Section(1, [(0, 0), (14, 0)], forward: true, backward: true, forwardLanes: [2.25], backwardLanes: [-2.25])
            .Build();

        var point = index.NearestRoad(Truck(50, 60, East));

        Assert.NotNull(point);
        Assert.Equal(9, point.X, 6);
        Assert.Equal(2.25, point.Z, 6);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Keine Straße in der Nähe gefunden.")]
    [InlineData(OutputLanguage.English, "No road found nearby.")]
    public void A_road_several_kilometres_away_is_not_offered(OutputLanguage language, string expected)
    {
        var clipboard = new Clipboard();

        var answer = Query(EastboundRoad(), Truck(1000, 2500, North), clipboard, language);

        Assert.Equal(expected, answer.Text);
        Assert.Empty(clipboard.Texts);
    }

    [Fact]
    public void A_section_that_may_not_be_driven_in_either_direction_is_passed_over()
    {
        var index = new SyntheticServiceMap()
            .Section(1, [(0, 50), (2000, 50)], forward: false, backward: false)
            .Section(2, [(0, 0), (2000, 0)])
            .Build();
        var clipboard = new Clipboard();

        Query(index, Truck(1000, 60, North), clipboard);

        Assert.Equal(["goto 1000.00;0.50;0.00;1.5708;0"], clipboard.Texts);
    }

    [Theory]
    // One-way roads: the truck is turned the way the road may be driven,
    // whatever it faced before.
    [InlineData(true, false, West, "1.5708")]
    [InlineData(false, true, East, "-1.5708")]
    // Two-way road: the direction closer to where the truck already faces.
    [InlineData(true, true, West, "-1.5708")]
    [InlineData(true, true, East, "1.5708")]
    // Standing exactly across a two-way road: the direction the road was drawn in.
    [InlineData(true, true, North, "1.5708")]
    public void The_command_turns_the_truck_along_the_road_in_a_permitted_direction(
        bool forward, bool backward, double truckHeading, string expectedYaw)
    {
        var index = new SyntheticServiceMap().Section(1, [(0, 0), (2000, 0)], forward, backward).Build();
        var clipboard = new Clipboard();

        Query(index, Truck(1000, 60, truckHeading), clipboard);

        Assert.Equal([$"goto 1000.00;0.50;0.00;{expectedYaw};0"], clipboard.Texts);
    }

    [Theory]
    // The console counts yaw clockwise from north, opposite to the telemetry heading.
    [InlineData(0, 0, 0, -100, "0")]            // north
    [InlineData(0, 0, 0, 100, "3.1416")]        // south
    [InlineData(0, 0, -100, 0, "-1.5708")]      // west
    [InlineData(0, 0, 100, -100, "0.7854")]     // north-east
    [InlineData(0, 0, 100, 0, "1.5708")]        // east
    public void Yaw_uses_the_console_convention_in_radians(double fromX, double fromZ, double toX, double toZ, string expectedYaw)
    {
        var index = new SyntheticServiceMap().Section(1, [(fromX, fromZ), (toX, toZ)]).Build();
        var clipboard = new Clipboard();

        Query(index, Truck(fromX, fromZ, North), clipboard);

        Assert.EndsWith($";{expectedYaw};0", Assert.Single(clipboard.Texts));
    }

    [Fact]
    public void The_height_of_the_road_is_taken_from_the_map_and_not_from_the_truck()
    {
        var index = new SyntheticServiceMap().Section(1, [(0, 0), (2000, 0)], y: 12).Build();
        var clipboard = new Clipboard();

        Query(index, Truck(1000.126, 60, North, y: 3), clipboard);

        Assert.Equal(["goto 1000.13;12.50;0.00;1.5708;0"], clipboard.Texts);
    }

    [Fact]
    public void Standing_on_the_road_still_gives_a_judgeable_distance()
    {
        var clipboard = new Clipboard();

        var answer = Query(EastboundRoad(), Truck(1000, 2, East), clipboard);

        Assert.Equal("Nächste Straße in etwa 10 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", answer.Text);
        Assert.Single(clipboard.Texts);
    }

    [Theory]
    [InlineData(1260, "Nächste Straße in etwa 1,3 Kilometern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.")]
    [InlineData(1000, "Nächste Straße in etwa 1 Kilometer. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.")]
    [InlineData(996, "Nächste Straße in etwa 1 Kilometer. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.")]
    [InlineData(994, "Nächste Straße in etwa 990 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.")]
    public void Longer_distances_are_rounded_to_what_can_be_judged(double metres, string expected)
    {
        Assert.Equal(expected, Query(EastboundRoad(), Truck(1000, metres, North), new Clipboard()).Text);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Zwischenablage nicht verfügbar. Befehl nicht kopiert.")]
    [InlineData(OutputLanguage.English, "Clipboard unavailable. Command not copied.")]
    public void A_refused_clipboard_is_said_instead_of_a_false_success(OutputLanguage language, string expected)
    {
        var clipboard = new Clipboard { Accepts = false };

        var answer = Query(EastboundRoad(), Truck(1000, 60, North), clipboard, language);

        Assert.Equal(expected, answer.Text);
    }

    [Fact]
    public void Without_a_clipboard_nothing_is_claimed_as_copied()
    {
        var answer = CommandHandler.Execute(
            HotkeyCommand.NearestRoad, Snapshot(Truck(1000, 60, North)), OutputLanguage.German,
            services: new FixedServiceMap(EastboundRoad()));

        Assert.Equal("Zwischenablage nicht verfügbar. Befehl nicht kopiert.", answer.Text);
    }

    [Theory]
    [InlineData(ServiceMapState.Missing, "Kartendaten fehlen. Bitte zuerst den Kartenimport ausführen.")]
    [InlineData(ServiceMapState.Outdated, "Kartendaten passen nicht zur Spielversion. Bitte den Kartenimport neu ausführen.")]
    [InlineData(ServiceMapState.Loading, "Kartendaten werden noch geladen.")]
    [InlineData(ServiceMapState.Invalid, "Kartendaten sind nicht lesbar. Bitte den Kartenimport neu ausführen.")]
    public void Without_usable_map_data_nothing_is_copied(ServiceMapState state, string expected)
    {
        var clipboard = new Clipboard();

        var answer = CommandHandler.Execute(
            HotkeyCommand.NearestRoad, Snapshot(Truck(1000, 60, North)), OutputLanguage.German,
            services: new FixedServiceMap(EastboundRoad(), state), copyText: clipboard.Copy);

        Assert.Equal(expected, answer.Text);
        Assert.Empty(clipboard.Texts);
    }

    [Fact]
    public void A_plugin_without_position_is_named_as_the_reason()
    {
        var clipboard = new Clipboard();

        var answer = Query(EastboundRoad(), null, clipboard);

        Assert.Equal("Position nicht verfügbar. Das installierte Plugin überträgt sie noch nicht.", answer.Text);
        Assert.Empty(clipboard.Texts);
    }

    [Theory]
    [InlineData(TelemetryStatus.Stale)]
    [InlineData(TelemetryStatus.Disconnected)]
    [InlineData(TelemetryStatus.Failed)]
    [InlineData(TelemetryStatus.Incompatible)]
    public void An_old_position_is_never_copied(TelemetryStatus status)
    {
        var clipboard = new Clipboard();

        var answer = CommandHandler.Execute(
            HotkeyCommand.NearestRoad, Snapshot(Truck(1000, 60, North)) with { Status = status }, OutputLanguage.German,
            services: new FixedServiceMap(EastboundRoad()), copyText: clipboard.Copy);

        Assert.Equal("Telemetrie nicht verfügbar.", answer.Text);
        Assert.Empty(clipboard.Texts);
    }

    [Fact]
    public void A_paused_game_answers_from_the_last_position_with_the_pause_prefix()
    {
        var clipboard = new Clipboard();

        var answer = CommandHandler.Execute(
            HotkeyCommand.NearestRoad, Snapshot(Truck(1000, 60, North)) with { Status = TelemetryStatus.Paused },
            OutputLanguage.German, services: new FixedServiceMap(EastboundRoad()), copyText: clipboard.Copy);

        Assert.EndsWith("Nächste Straße in etwa 60 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", answer.Text);
        Assert.NotEqual("Nächste Straße in etwa 60 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", answer.Text);
        Assert.Single(clipboard.Texts);
    }

    [Fact]
    public void No_other_query_touches_the_clipboard()
    {
        var clipboard = new Clipboard();
        var snapshot = Snapshot(Truck(1000, 2, East));

        foreach (var definition in HotkeyConfiguration.Definitions.Where(item => item.Command != HotkeyCommand.NearestRoad))
        {
            CommandHandler.Execute(definition.Command, snapshot, OutputLanguage.German,
                services: new FixedServiceMap(EastboundRoad()), copyText: clipboard.Copy);
        }

        Assert.Empty(clipboard.Texts);
    }

    [Fact]
    public void The_nearest_point_of_the_index_names_position_height_direction_and_distance()
    {
        var index = new SyntheticServiceMap().Section(1, [(0, 0), (1000, 0), (1000, 1000)], y: 7).Build();

        var point = index.NearestRoad(Truck(1030, 400, North));

        Assert.NotNull(point);
        Assert.Equal(1000, point.X, 6);
        Assert.Equal(400, point.Z, 6);
        Assert.Equal(7, point.Y, 6);
        Assert.Equal(30, point.DistanceMetres, 6);
        Assert.Equal(South, point.HeadingTurns, 6);
    }

    [Fact]
    public void A_stated_section_length_that_differs_from_the_drawn_line_does_not_move_the_point()
    {
        // The index states the driving length of a section separately from its
        // drawn points. The nearest point is a matter of the drawn points alone.
        var index = new SyntheticServiceMap().Section(1, [(0, 0), (1000, 0), (1000, 1000)], length: 3100).Build();

        var point = index.NearestRoad(Truck(1030, 400, North));

        Assert.NotNull(point);
        Assert.Equal(1000, point.X, 6);
        Assert.Equal(400, point.Z, 6);
        Assert.Equal(30, point.DistanceMetres, 6);
    }

    // With lane positions in the index the command puts the truck
    // into the lane at the edge of the road instead of onto the centre line.
    // The road runs east; to its right is south, a larger z.
    [Theory]
    [InlineData(East, "goto 1000.00;0.50;2.25;1.5708;0")]
    [InlineData(West, "goto 1000.00;0.50;-2.25;-1.5708;0")]
    public void On_a_two_way_road_the_truck_is_put_into_the_lane_of_its_direction(double truckHeading, string expected)
    {
        var index = new SyntheticServiceMap()
            .Section(1, [(0, 0), (2000, 0)], forward: true, backward: true, forwardLanes: [2.25], backwardLanes: [-2.25])
            .Build();
        var clipboard = new Clipboard();

        var answer = Query(index, Truck(1000, 60, truckHeading), clipboard);

        Assert.Equal([expected], clipboard.Texts);
        Assert.Equal("Nächste Straße in etwa 60 Metern. Goto-Befehl kopiert.", answer.Text);
    }

    [Theory]
    // Motorway with a central reservation: the outer of two lanes.
    [InlineData(new[] { 4.25, 8.75 }, new[] { -4.25, -8.75 }, East, "goto 1000.00;0.50;8.75;1.5708;0")]
    [InlineData(new[] { 4.25, 8.75 }, new[] { -4.25, -8.75 }, West, "goto 1000.00;0.50;-8.75;-1.5708;0")]
    // Left-hand traffic: driving east the lanes are on the left, the north side.
    [InlineData(new[] { -3.25, -7.75 }, new[] { 3.25, 7.75 }, East, "goto 1000.00;0.50;-7.75;1.5708;0")]
    [InlineData(new[] { -3.25, -7.75 }, new[] { 3.25, 7.75 }, West, "goto 1000.00;0.50;7.75;-1.5708;0")]
    public void The_lane_at_the_edge_of_the_road_is_chosen(double[] forwardLanes, double[] backwardLanes, double truckHeading, string expected)
    {
        var index = new SyntheticServiceMap()
            .Section(1, [(0, 0), (2000, 0)], forward: true, backward: true, forwardLanes: forwardLanes, backwardLanes: backwardLanes)
            .Build();
        var clipboard = new Clipboard();

        Query(index, Truck(1000, 60, truckHeading), clipboard);

        Assert.Equal([expected], clipboard.Texts);
    }

    [Fact]
    public void On_a_one_way_road_whose_lanes_lie_across_the_centre_line_the_right_lane_is_chosen()
    {
        var index = new SyntheticServiceMap().Section(1, [(0, 0), (2000, 0)], forwardLanes: [-6.75, -2.25, 2.25]).Build();
        var clipboard = new Clipboard();

        Query(index, Truck(1000, 60, West), clipboard);

        Assert.Equal(["goto 1000.00;0.50;2.25;1.5708;0"], clipboard.Texts);
    }

    [Fact]
    public void A_lane_exactly_on_the_centre_line_is_a_known_lane()
    {
        var index = new SyntheticServiceMap().Section(1, [(0, 0), (2000, 0)], forwardLanes: [0]).Build();
        var clipboard = new Clipboard();

        var answer = Query(index, Truck(1000, 60, North), clipboard);

        Assert.Equal(["goto 1000.00;0.50;0.00;1.5708;0"], clipboard.Texts);
        Assert.Equal("Nächste Straße in etwa 60 Metern. Goto-Befehl kopiert.", answer.Text);
    }

    [Fact]
    public void The_lane_is_set_off_at_a_right_angle_to_a_road_in_any_direction()
    {
        // The road runs north-east; 2 m to its right is 1.41 m east and 1.41 m south.
        var index = new SyntheticServiceMap().Section(1, [(0, 0), (1000, -1000)], forwardLanes: [2]).Build();

        var point = index.NearestRoad(Truck(500, -500, North));

        Assert.NotNull(point);
        Assert.True(point.LaneKnown);
        Assert.Equal(500 + Math.Sqrt(2), point.X, 6);
        Assert.Equal(-500 + Math.Sqrt(2), point.Z, 6);
        Assert.Equal(2, point.DistanceMetres, 6);
        Assert.Equal(0.875, point.HeadingTurns, 6);
    }

    [Fact]
    public void The_distance_is_measured_to_the_lane_and_not_to_the_centre_line()
    {
        var index = new SyntheticServiceMap()
            .Section(1, [(0, 0), (2000, 0)], forward: true, backward: true, forwardLanes: [4.25, 8.75], backwardLanes: [-4.25, -8.75])
            .Build();

        var point = index.NearestRoad(Truck(1000, 28.75, East));

        Assert.NotNull(point);
        Assert.Equal(20, point.DistanceMetres, 6);
    }

    [Fact]
    public void A_direction_without_lane_positions_stays_on_the_centre_line_and_says_so()
    {
        var index = new SyntheticServiceMap()
            .Section(1, [(0, 0), (2000, 0)], forward: true, backward: true, forwardLanes: [2.25])
            .Build();
        var clipboard = new Clipboard();

        var answer = Query(index, Truck(1000, 60, West), clipboard);

        Assert.Equal(["goto 1000.00;0.50;0.00;-1.5708;0"], clipboard.Texts);
        Assert.Equal("Nächste Straße in etwa 60 Metern. Goto-Befehl kopiert. Spurlage unbekannt, Punkt auf der Mittellinie.", answer.Text);
    }

    [Fact]
    public void An_index_without_lane_positions_is_still_read()
    {
        var index = new SyntheticServiceMap().Section(1, [(0, 0), (2000, 0)]).Build();

        var point = index.NearestRoad(Truck(1000, 60, North));

        Assert.NotNull(point);
        Assert.False(point.LaneKnown);
        Assert.Equal(0, point.Z, 6);
    }

    [Theory]
    [InlineData("""[2.25, "x"]""")]
    [InlineData("""{"a": 1}""")]
    [InlineData(""""2.25"""")]
    public void Lane_positions_that_are_not_numbers_make_the_index_unreadable(string lanes)
    {
        var json = new SyntheticServiceMap().Section(1, [(0, 0), (2000, 0)], forwardLanes: [777]).ToJson().Replace("[777]", lanes);

        Assert.Throws<InvalidDataException>(() => ServiceMapIndex.Parse(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json))));
    }

    [Fact]
    public void A_search_limit_keeps_distant_roads_out()
    {
        var index = EastboundRoad();

        Assert.NotNull(index.NearestRoad(Truck(1000, 1990, North)));
        Assert.Null(index.NearestRoad(Truck(1000, 2010, North)));
        Assert.Null(index.NearestRoad(Truck(1000, 60, North), maximumMetres: 50));
    }

    private static ServiceMapIndex EastboundRoad() => new SyntheticServiceMap().Section(1, [(0, 0), (2000, 0)]).Build();

    private static Announcement Query(
        ServiceMapIndex index, WorldPlacementTelemetry? world, Clipboard clipboard,
        OutputLanguage language = OutputLanguage.German, UnitSystem units = UnitSystem.Metric)
        => CommandHandler.Execute(
            HotkeyCommand.NearestRoad, Snapshot(world), language, units, new FixedServiceMap(index), clipboard.Copy);

    private static TelemetrySnapshot Snapshot(WorldPlacementTelemetry? world) => new(TelemetryStatus.Live, 1, 0, World: world);

    private sealed class Clipboard
    {
        public bool Accepts { get; init; } = true;

        public List<string> Texts { get; } = [];

        public bool Copy(string text)
        {
            if (Accepts) Texts.Add(text);
            return Accepts;
        }
    }
}
