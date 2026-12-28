using System.Text;
using System.Text.Json;

namespace HaulCue.Core.Tests;

// Hand-made maps in the index format written by the separate import program.
// Coordinates: x east, z south, y up. Heading in turns: 0 north, 0.25 west,
// 0.5 south, 0.75 east.
internal sealed class SyntheticServiceMap
{
    public const double East = 0.75;
    public const double West = 0.25;
    public const double North = 0;
    public const double South = 0.5;

    private readonly List<object> places = [];
    private readonly List<object> sections = [];

    public string GameVersion { get; init; } = "1.62.3.3";
    public int FormatVersion { get; init; } = 1;
    public string Format { get; init; } = "haulcue-map-index";

    public SyntheticServiceMap Place(int id, string kind, double x, double z, double y = 0)
    {
        places.Add(new { id, kind, x, z, y });
        return this;
    }

    public SyntheticServiceMap Section(
        int id,
        (double X, double Z)[] line,
        bool forward = true,
        bool backward = false,
        object[]? forwardOpportunities = null,
        object[]? backwardOpportunities = null,
        double y = 0,
        double? length = null,
        double[]? forwardLanes = null,
        double[]? backwardLanes = null)
    {
        var measured = 0d;
        for (var index = 1; index < line.Length; index++)
            measured += Math.Sqrt(Math.Pow(line[index].X - line[index - 1].X, 2) + Math.Pow(line[index].Z - line[index - 1].Z, 2));
        Dictionary<string, object> section = new()
        {
            ["id"] = id,
            ["uid"] = id.ToString("X", System.Globalization.CultureInfo.InvariantCulture),
            ["length"] = length ?? measured,
            ["forward"] = forward,
            ["backward"] = backward,
            ["points"] = line.Select(point => new[] { point.X, point.Z, y }).ToArray(),
            ["forwardOpportunities"] = forwardOpportunities ?? [],
            ["backwardOpportunities"] = backwardOpportunities ?? [],
        };
        // An index written before lane positions existed has neither property.
        if (forwardLanes is not null) section["forwardLanes"] = forwardLanes;
        if (backwardLanes is not null) section["backwardLanes"] = backwardLanes;
        sections.Add(section);
        return this;
    }

    public static object Opportunity(int place, string kind, double distance, string side, int branches = 0, int turns = 0)
        => new { place, kind, distance, side, branches, turns };

    public string ToJson() => JsonSerializer.Serialize(new
    {
        format = Format,
        formatVersion = FormatVersion,
        game = new { id = "ets2", version = GameVersion },
        parameters = new { maxApproachMeters = 1500 },
        places,
        sections,
    });

    public ServiceMapIndex Build() => ServiceMapIndex.Parse(new MemoryStream(Encoding.UTF8.GetBytes(ToJson())));

    // A motorway with one carriageway per road item. Eastbound runs along z = 0
    // from x = 0 to x = 2000; westbound runs 20 m further north, back to x = 0.
    // The fuel station is entered on the right of the eastbound carriageway,
    // 200 m before its end. Nothing leads there from the westbound side.
    public static SyntheticServiceMap Motorway(string kind = "fuel") => new SyntheticServiceMap()
        .Place(1, kind, 1850, 30)
        .Section(1, [(0, 0), (2000, 0)], forwardOpportunities: [Opportunity(1, kind, -200, "right")])
        .Section(2, [(2000, -20), (0, -20)]);

    public static WorldPlacementTelemetry Truck(double x, double z, double heading, double y = 0) => new(x, y, z, heading);
}

internal sealed class FixedServiceMap(ServiceMapIndex? index, ServiceMapState state = ServiceMapState.Ready) : IServiceMapSource
{
    public ServiceMapState State { get; set; } = index is null && state == ServiceMapState.Ready ? ServiceMapState.Missing : state;
    public ServiceMapIndex? Index { get; set; } = index;
}
