using System.Text;
using static HaulCue.Core.Tests.SyntheticServiceMap;

namespace HaulCue.Core.Tests;

public sealed class ServiceMapIndexTests
{
    [Fact]
    public void Index_exposes_game_version_and_the_remaining_way_to_the_entry()
    {
        var index = Motorway().Build();

        var ahead = index.FindAhead(Truck(1000, 3, East));

        Assert.Equal("1.62.3.3", index.GameVersion);
        Assert.True(ahead.OnKnownRoad);
        var service = Assert.Single(ahead.Services);
        Assert.Equal(1, service.PlaceId);
        Assert.Equal(ServiceKind.Fuel, service.Kind);
        Assert.Equal(EntrySide.Right, service.Side);
        Assert.Equal(800, service.MetresToEntry, precision: 6);
    }

    [Fact]
    public void Opposite_carriageway_has_a_road_but_no_service()
    {
        var index = Motorway().Build();

        var ahead = index.FindAhead(Truck(1000, -22, West));

        Assert.True(ahead.OnKnownRoad);
        Assert.Empty(ahead.Services);
    }

    [Fact]
    public void A_truck_facing_against_a_one_way_road_is_not_placed_on_it()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1850, 30)
            .Section(1, [(0, 0), (2000, 0)], forwardOpportunities: [Opportunity(1, "fuel", -200, "right")])
            .Build();

        Assert.Null(index.Locate(Truck(1000, 0, West)));
        Assert.False(index.FindAhead(Truck(1000, 0, West)).OnKnownRoad);
        Assert.NotNull(index.Locate(Truck(1000, 0, East)));
    }

    [Fact]
    public void An_entry_that_already_lies_behind_the_truck_is_not_reported()
    {
        var index = Motorway().Build();

        Assert.Empty(index.FindAhead(Truck(1900, 0, East)).Services);
    }

    [Fact]
    public void A_two_way_road_uses_the_heading_to_choose_the_direction()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "sleep", 900, 20)
            .Place(2, "both", 100, -20)
            .Section(1, [(0, 0), (1000, 0)], forward: true, backward: true,
                forwardOpportunities: [Opportunity(1, "sleep", 50, "right")],
                backwardOpportunities: [Opportunity(2, "both", -100, "left", branches: 1)])
            .Build();

        var eastbound = index.FindAhead(Truck(400, 2, East));
        var westbound = index.FindAhead(Truck(400, -2, West));

        var rest = Assert.Single(eastbound.Services);
        Assert.Equal((1, ServiceKind.Rest, EntrySide.Right), (rest.PlaceId, rest.Kind, rest.Side));
        Assert.Equal(650, rest.MetresToEntry, precision: 6);
        var both = Assert.Single(westbound.Services);
        Assert.Equal((2, ServiceKind.FuelAndRest, EntrySide.Left, 1), (both.PlaceId, both.Kind, both.Side, both.Branches));
        Assert.Equal(300, both.MetresToEntry, precision: 6);
    }

    [Fact]
    public void Remaining_distance_follows_the_bends_and_the_stated_section_length()
    {
        // The drawn line is 300 m, the road item says 330 m: the index length wins.
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 100, 210)
            .Section(1, [(0, 0), (100, 0), (100, 200)], length: 330,
                forwardOpportunities: [Opportunity(1, "fuel", 0, "ahead")])
            .Build();

        var location = index.Locate(Truck(50, 0, East));

        Assert.NotNull(location);
        Assert.True(location.Forward);
        Assert.Equal(275, location.RemainingMetres, precision: 6);
        Assert.Equal(EntrySide.Ahead, Assert.Single(index.FindAhead(Truck(100, 100, South)).Services).Side);
    }

    [Theory]
    [InlineData(30, 0)] // too far beside the road
    [InlineData(0, 12)] // on a bridge above or in a tunnel below
    public void A_truck_away_from_the_road_or_on_another_level_is_not_placed(double lateral, double height)
    {
        var index = Motorway().Build();

        Assert.Null(index.Locate(Truck(1000, lateral, East, height)));
    }

    [Fact]
    public void Heading_across_the_road_is_not_a_match()
    {
        var index = Motorway().Build();

        Assert.Null(index.Locate(Truck(1000, 0, North)));
    }

    [Fact]
    public void Two_parallel_roads_in_the_same_direction_are_too_uncertain_to_choose()
    {
        // A service road runs 6 m beside the main road; only it reaches the station.
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 900, 20)
            .Section(1, [(0, 0), (1000, 0)])
            .Section(2, [(0, 6), (1000, 6)], forwardOpportunities: [Opportunity(1, "fuel", -100, "right")])
            .Build();

        Assert.Null(index.Locate(Truck(500, 3.5, East)));
        Assert.Equal(1, index.Locate(Truck(500, -3, East))!.Section.Id);
        Assert.Equal(2, index.Locate(Truck(500, 12, East))!.Section.Id);
    }

    [Fact]
    public void Where_one_section_continues_another_the_joint_is_not_ambiguous()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 1900, 20)
            .Section(1, [(0, 0), (1000, 0)], forwardOpportunities: [Opportunity(1, "fuel", 800, "right")])
            .Section(2, [(1000, 0), (2000, 0)], forwardOpportunities: [Opportunity(1, "fuel", -200, "right")])
            .Build();

        foreach (var x in new[] { 990d, 999.8, 1000, 1000.2, 1010 })
        {
            var service = Assert.Single(index.FindAhead(Truck(x, 2, East)).Services);
            Assert.Equal(1800 - x, service.MetresToEntry, precision: 6);
        }
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"format":"something-else","formatVersion":1,"game":{"version":"1"},"places":[],"sections":[]}""")]
    [InlineData("""{"format":"haulcue-map-index","formatVersion":2,"game":{"version":"1"},"places":[],"sections":[]}""")]
    [InlineData("""{"format":"haulcue-map-index","formatVersion":1,"places":[],"sections":[]}""")]
    [InlineData("""{"format":"haulcue-map-index","formatVersion":1,"game":{"version":"1"},"places":[],"sections":[{"id":1,"length":10,"forward":true,"backward":false,"points":[[0,0,0]],"forwardOpportunities":[],"backwardOpportunities":[]}]}""")]
    [InlineData("not json")]
    // A file without any road can place no truck; it must not pass as usable map data.
    [InlineData("""{"format":"haulcue-map-index","formatVersion":1,"game":{"version":"1"},"places":[],"sections":[]}""")]
    public void Foreign_newer_or_damaged_files_are_rejected_as_a_whole(string json)
    {
        Assert.Throws<InvalidDataException>(() => ServiceMapIndex.Parse(new MemoryStream(Encoding.UTF8.GetBytes(json))));
    }

    [Fact]
    public void An_opportunity_with_an_unknown_kind_side_or_place_is_dropped_not_guessed()
    {
        var index = new SyntheticServiceMap()
            .Place(1, "fuel", 900, 20)
            .Section(1, [(0, 0), (1000, 0)], forwardOpportunities:
            [
                Opportunity(1, "charging", 0, "right"),
                Opportunity(1, "fuel", 0, "above"),
                Opportunity(7, "fuel", 0, "right"),
                Opportunity(1, "fuel", 0, "left"),
            ])
            .Build();

        var service = Assert.Single(index.FindAhead(Truck(500, 0, East)).Services);
        Assert.Equal(EntrySide.Left, service.Side);
    }
}
