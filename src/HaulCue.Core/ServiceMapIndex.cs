using System.Text.Json;

namespace HaulCue.Core;

public enum ServiceKind
{
    Fuel,
    Rest,
    FuelAndRest,
}

public enum EntrySide
{
    Ahead,
    Left,
    Right,
}

/// <summary>
/// One entry of the map index: from the end of a road section, in one driving
/// direction, it is <see cref="DistanceFromSectionEnd"/> metres to the point
/// where the entry to the place must be taken.
/// </summary>
public sealed record ServiceOpportunity(
    int PlaceId, ServiceKind Kind, double DistanceFromSectionEnd, EntrySide Side, int Branches, int Turns);

public sealed record ServicePlace(int Id, ServiceKind Kind, double X, double Z);

/// <summary>A place ahead of the truck. Turns counts junctions that must be left other than straight on.</summary>
public sealed record UpcomingService(
    int PlaceId, ServiceKind Kind, EntrySide Side, double MetresToEntry, int Branches, int Turns);

public sealed record ServiceAheadResult(bool OnKnownRoad, IReadOnlyList<UpcomingService> Services)
{
    public static ServiceAheadResult UnknownRoad { get; } = new(false, []);
}

public sealed class RoadSection
{
    internal RoadSection(
        int id, double length, bool forwardAllowed, bool backwardAllowed,
        double[] x, double[] z, double[] y,
        IReadOnlyList<ServiceOpportunity> forwardOpportunities,
        IReadOnlyList<ServiceOpportunity> backwardOpportunities,
        double[] forwardLanes,
        double[] backwardLanes)
    {
        ForwardLanes = forwardLanes;
        BackwardLanes = backwardLanes;
        Id = id;
        Length = length;
        ForwardAllowed = forwardAllowed;
        BackwardAllowed = backwardAllowed;
        X = x;
        Z = z;
        Y = y;
        ForwardOpportunities = forwardOpportunities;
        BackwardOpportunities = backwardOpportunities;
        Along = new double[x.Length];
        for (var index = 1; index < x.Length; index++)
            Along[index] = Along[index - 1] + Math.Sqrt(Square(x[index] - x[index - 1]) + Square(z[index] - z[index - 1]));
    }

    public int Id { get; }
    public double Length { get; }
    public bool ForwardAllowed { get; }
    public bool BackwardAllowed { get; }
    public IReadOnlyList<ServiceOpportunity> ForwardOpportunities { get; }
    public IReadOnlyList<ServiceOpportunity> BackwardOpportunities { get; }
    internal double[] X { get; }
    internal double[] Z { get; }
    internal double[] Y { get; }
    internal double[] Along { get; }
    internal double DrawnLength => Along[^1];

    // Lane centres of each driving direction as signed metres from the line of
    // points, positive to the right of the direction in which the points are
    // listed, from the inner lane to the lane at the edge of the road. Empty
    // when the index does not know them.
    internal double[] ForwardLanes { get; }
    internal double[] BackwardLanes { get; }

    private static double Square(double value) => value * value;
}

/// <summary>Where the truck is: on which section, in which driving direction, and how far before its end.</summary>
public sealed record RoadLocation(RoadSection Section, bool Forward, double RemainingMetres);

/// <summary>
/// The point of the road network nearest to a position, with the heading of a
/// direction in which that road may be driven. It lies in the middle of the
/// lane at the edge of the road for that direction; when the index holds no
/// lane positions, <see cref="LaneKnown"/> is false and it lies on the centre
/// line of the road.
/// </summary>
public sealed record NearestRoadPoint(
    double X, double Y, double Z, double HeadingTurns, double DistanceMetres, bool LaneKnown = false);

/// <summary>
/// Read-only view of the file written by the separate map import program.
/// Coordinates are game world metres: x east, z south, y up.
/// </summary>
public sealed class ServiceMapIndex
{
    public const string ExpectedFormat = "haulcue-map-index";
    public const int ExpectedFormatVersion = 1;

    // A road item is described by its centre line. On a wide motorway the
    // outer lane runs up to about 20 m beside it.
    private const double MaximumLateralMetres = 22;
    private const double MaximumLevelDifferenceMetres = 6;
    // cos 40°: the truck must roughly follow the road, not cross it.
    private const double MinimumAlignment = 0.766;
    // Two different roads this close to equally near cannot be told apart.
    private const double AmbiguityMarginMetres = 5;
    private const double EndToleranceMetres = 1;
    // Road sections end at junction and prefab nodes. A teleport point right at
    // the node can overlap the prefab or a guardrail; keep a short road stretch
    // between the point and each end.
    private const double EndClearanceMetres = 5;
    private const double CellMetres = 64;
    // Far enough for any company yard, near enough to stay a small search.
    public const double DefaultNearestRoadMetres = 2000;
    private const double MaximumNearestRoadMetres = 10000;

    private readonly Dictionary<(int X, int Z), (int Section, int Segment)[]> cells;
    private readonly RoadSection[] sections;

    private ServiceMapIndex(string gameVersion, double approachMetres, RoadSection[] sections, Dictionary<int, ServicePlace> places)
    {
        GameVersion = gameVersion;
        ApproachMetres = approachMetres;
        this.sections = sections;
        Places = places;
        Dictionary<(int X, int Z), List<(int Section, int Segment)>> building = [];
        for (var section = 0; section < sections.Length; section++)
        {
            var road = sections[section];
            for (var segment = 0; segment < road.X.Length - 1; segment++)
            {
                var minimumX = Cell(Math.Min(road.X[segment], road.X[segment + 1]) - MaximumLateralMetres);
                var maximumX = Cell(Math.Max(road.X[segment], road.X[segment + 1]) + MaximumLateralMetres);
                var minimumZ = Cell(Math.Min(road.Z[segment], road.Z[segment + 1]) - MaximumLateralMetres);
                var maximumZ = Cell(Math.Max(road.Z[segment], road.Z[segment + 1]) + MaximumLateralMetres);
                for (var cellX = minimumX; cellX <= maximumX; cellX++)
                {
                    for (var cellZ = minimumZ; cellZ <= maximumZ; cellZ++)
                    {
                        if (!building.TryGetValue((cellX, cellZ), out var entries)) building[(cellX, cellZ)] = entries = [];
                        entries.Add((section, segment));
                    }
                }
            }
        }

        // The index lives as long as the program: keep it without spare capacity.
        cells = new Dictionary<(int X, int Z), (int Section, int Segment)[]>(building.Count);
        foreach (var (cell, entries) in building) cells[cell] = [.. entries];
    }

    public string GameVersion { get; }

    /// <summary>How far before an entry the index knows about it.</summary>
    public double ApproachMetres { get; }

    public IReadOnlyList<RoadSection> Sections => sections;

    public IReadOnlyDictionary<int, ServicePlace> Places { get; }

    public static ServiceMapIndex Parse(Stream utf8Json)
    {
        ArgumentNullException.ThrowIfNull(utf8Json);
        try
        {
            // The whole file is read once into an ordinary array and walked token by
            // token. A document tree of a 25 MB index would keep large pooled
            // buffers alive in a program that otherwise needs very little memory.
            return Read(ReadAll(utf8Json));
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException
            or FormatException or OverflowException or ArgumentException)
        {
            throw new InvalidDataException("The map index is not a readable HaulCue map index.", error);
        }
    }

    public RoadLocation? Locate(WorldPlacementTelemetry world)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!cells.TryGetValue((Cell(world.X), Cell(world.Z)), out var entries)) return null;

        var turn = world.HeadingTurns * 2 * Math.PI;
        var headingX = -Math.Sin(turn);
        var headingZ = -Math.Cos(turn);
        Dictionary<int, Candidate> best = [];
        foreach (var (sectionIndex, segment) in entries)
        {
            var road = sections[sectionIndex];
            var segmentX = road.X[segment + 1] - road.X[segment];
            var segmentZ = road.Z[segment + 1] - road.Z[segment];
            var segmentLength = road.Along[segment + 1] - road.Along[segment];
            if (segmentLength <= 0) continue;
            var along = (((world.X - road.X[segment]) * segmentX) + ((world.Z - road.Z[segment]) * segmentZ)) / segmentLength;
            along = Math.Clamp(along, 0, segmentLength);
            var share = along / segmentLength;
            var offsetX = world.X - (road.X[segment] + (segmentX * share));
            var offsetZ = world.Z - (road.Z[segment] + (segmentZ * share));
            var lateral = Math.Sqrt((offsetX * offsetX) + (offsetZ * offsetZ));
            if (lateral > MaximumLateralMetres) continue;
            var level = road.Y[segment] + ((road.Y[segment + 1] - road.Y[segment]) * share);
            if (Math.Abs(world.Y - level) > MaximumLevelDifferenceMetres) continue;
            var alignment = ((headingX * segmentX) + (headingZ * segmentZ)) / segmentLength;
            bool forward;
            if (alignment >= MinimumAlignment && road.ForwardAllowed) forward = true;
            else if (alignment <= -MinimumAlignment && road.BackwardAllowed) forward = false;
            else continue;
            var position = road.Along[segment] + along;
            if (!best.TryGetValue(sectionIndex, out var known) || lateral < known.Lateral)
                best[sectionIndex] = new Candidate(road, forward, lateral, position);
        }

        if (best.Count == 0) return null;
        var nearest = best.Values.MinBy(candidate => candidate.Lateral)!;
        foreach (var other in best.Values)
        {
            // Where one section continues another, both end at the same point; that
            // is a joint, not a second road. Two roads side by side are not decided.
            if (!ReferenceEquals(other, nearest)
                && other.Lateral - nearest.Lateral < AmbiguityMarginMetres
                && !other.AtAnEnd && !nearest.AtAnEnd)
                return null;
        }

        var scale = nearest.Section.DrawnLength > 0 ? nearest.Section.Length / nearest.Section.DrawnLength : 1;
        var remaining = nearest.Forward ? nearest.Section.DrawnLength - nearest.Position : nearest.Position;
        return new RoadLocation(nearest.Section, nearest.Forward, remaining * scale);
    }

    /// <summary>
    /// Finds the nearest road wherever it lies, for leaving a place that is not
    /// on any road. Unlike <see cref="Locate"/> this ignores level and heading of
    /// the truck. The road is chosen by the distance to its centre line on the
    /// ground plan; the point returned lies in a lane of that road.
    /// </summary>
    public NearestRoadPoint? NearestRoad(WorldPlacementTelemetry world, double maximumMetres = DefaultNearestRoadMetres)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!double.IsFinite(world.X) || !double.IsFinite(world.Z) || !(maximumMetres > 0)) return null;

        var turn = world.HeadingTurns * 2 * Math.PI;
        var headingX = double.IsFinite(turn) ? -Math.Sin(turn) : 0;
        var headingZ = double.IsFinite(turn) ? -Math.Cos(turn) : 0;
        var centreX = Cell(world.X);
        var centreZ = Cell(world.Z);
        var rings = (int)Math.Ceiling(Math.Min(maximumMetres, MaximumNearestRoadMetres) / CellMetres);
        var bestDistance = double.PositiveInfinity;
        NearestRoadPoint? best = null;
        for (var ring = 0; ring <= rings; ring++)
        {
            for (var cellX = centreX - ring; cellX <= centreX + ring; cellX++)
            {
                var edgeColumn = cellX == centreX - ring || cellX == centreX + ring;
                for (var cellZ = centreZ - ring; cellZ <= centreZ + ring; cellZ += edgeColumn || ring == 0 ? 1 : 2 * ring)
                {
                    if (!cells.TryGetValue((cellX, cellZ), out var entries)) continue;
                    foreach (var (sectionIndex, segment) in entries)
                    {
                        var road = sections[sectionIndex];
                        if (!road.ForwardAllowed && !road.BackwardAllowed) continue;
                        var segmentX = road.X[segment + 1] - road.X[segment];
                        var segmentZ = road.Z[segment + 1] - road.Z[segment];
                        var segmentLength = road.Along[segment + 1] - road.Along[segment];
                        if (segmentLength <= 0) continue;
                        var along = (((world.X - road.X[segment]) * segmentX) + ((world.Z - road.Z[segment]) * segmentZ)) / segmentLength;
                        along = Math.Clamp(along, 0, segmentLength);
                        var clearance = Math.Min(EndClearanceMetres, road.DrawnLength / 2);
                        var total = road.Along[segment] + along;
                        if (total < clearance)
                            along = clearance - road.Along[segment];
                        else if (total > road.DrawnLength - clearance)
                            along = road.DrawnLength - clearance - road.Along[segment];
                        if (along < 0 || along > segmentLength) continue;
                        var share = along / segmentLength;
                        var pointX = road.X[segment] + (segmentX * share);
                        var pointZ = road.Z[segment] + (segmentZ * share);
                        var distance = Math.Sqrt(((world.X - pointX) * (world.X - pointX)) + ((world.Z - pointZ) * (world.Z - pointZ)));
                        if (distance >= bestDistance || distance > maximumMetres) continue;

                        // A one-way road is driven the way it allows. On a two-way
                        // road the truck keeps the direction closer to its own.
                        var alignment = ((headingX * segmentX) + (headingZ * segmentZ)) / segmentLength;
                        var forward = road.ForwardAllowed && (!road.BackwardAllowed || alignment >= 0);
                        var directionX = forward ? segmentX : -segmentX;
                        var directionZ = forward ? segmentZ : -segmentZ;
                        var heading = Math.Atan2(-directionX, -directionZ) / (2 * Math.PI);
                        if (heading < 0) heading += 1;
                        if (heading >= 1) heading = 0;
                        bestDistance = distance;

                        // The slow lane of the chosen direction is the last one listed.
                        // Lane positions are measured to the right of the drawn direction,
                        // whichever way the lane is driven: north (0, -1) turns to east (1, 0).
                        var lanes = forward ? road.ForwardLanes : road.BackwardLanes;
                        var lane = lanes.Length > 0 ? lanes[^1] : 0;
                        var laneX = pointX - (segmentZ / segmentLength * lane);
                        var laneZ = pointZ + (segmentX / segmentLength * lane);
                        best = new NearestRoadPoint(
                            laneX, road.Y[segment] + ((road.Y[segment + 1] - road.Y[segment]) * share), laneZ, heading,
                            Math.Sqrt(((world.X - laneX) * (world.X - laneX)) + ((world.Z - laneZ) * (world.Z - laneZ))),
                            lanes.Length > 0);
                    }
                }
            }

            // Every point nearer than this ring's width lies in a cell already searched.
            if (bestDistance <= ring * CellMetres) break;
        }

        return best;
    }

    /// <summary>Lists the places whose entry still lies ahead on the current road and direction, nearest first.</summary>
    public ServiceAheadResult FindAhead(WorldPlacementTelemetry world)
    {
        if (Locate(world) is not { } location) return ServiceAheadResult.UnknownRoad;
        var opportunities = location.Forward ? location.Section.ForwardOpportunities : location.Section.BackwardOpportunities;
        return new ServiceAheadResult(true, opportunities
            .Select(item => new UpcomingService(
                item.PlaceId, item.Kind, item.Side, location.RemainingMetres + item.DistanceFromSectionEnd, item.Branches, item.Turns))
            .Where(item => item.MetresToEntry >= 0)
            .OrderBy(item => item.MetresToEntry)
            .ThenBy(item => item.PlaceId)
            .ToArray());
    }

    private static int Cell(double metres) => (int)Math.Floor(metres / CellMetres);

    private static byte[] ReadAll(Stream stream)
    {
        if (stream.CanSeek)
        {
            var bytes = new byte[checked((int)(stream.Length - stream.Position))];
            stream.ReadExactly(bytes);
            return bytes;
        }

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static ServiceMapIndex Read(ReadOnlySpan<byte> json)
    {
        ReadOnlySpan<byte> byteOrderMark = [0xEF, 0xBB, 0xBF];
        if (json.StartsWith(byteOrderMark)) json = json[byteOrderMark.Length..];
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = 16 });
        string? format = null;
        int? formatVersion = null;
        string? gameVersion = null;
        var approach = 1500d;
        Dictionary<int, ServicePlace>? places = null;
        List<PendingSection>? pending = null;

        Begin(ref reader, JsonTokenType.StartObject);
        while (NextProperty(ref reader))
        {
            if (reader.ValueTextEquals("format")) { reader.Read(); format = reader.GetString(); }
            else if (reader.ValueTextEquals("formatVersion")) { reader.Read(); formatVersion = reader.GetInt32(); }
            else if (reader.ValueTextEquals("game"))
            {
                Begin(ref reader, JsonTokenType.StartObject);
                while (NextProperty(ref reader))
                {
                    if (reader.ValueTextEquals("version")) { reader.Read(); gameVersion = reader.GetString(); }
                    else SkipValue(ref reader);
                }
            }
            else if (reader.ValueTextEquals("parameters"))
            {
                Begin(ref reader, JsonTokenType.StartObject);
                while (NextProperty(ref reader))
                {
                    if (reader.ValueTextEquals("maxApproachMeters"))
                    {
                        reader.Read();
                        if (reader.TokenType == JsonTokenType.Number && reader.GetDouble() is > 0 and var metres && double.IsFinite(metres))
                            approach = metres;
                    }
                    else SkipValue(ref reader);
                }
            }
            else if (reader.ValueTextEquals("places")) places = ReadPlaces(ref reader);
            else if (reader.ValueTextEquals("sections")) pending = ReadSections(ref reader);
            else SkipValue(ref reader);
        }

        if (reader.Read()) throw new InvalidDataException("The map index has content after its end.");
        if (format != ExpectedFormat || formatVersion != ExpectedFormatVersion)
            throw new InvalidDataException("The file is not a HaulCue map index of the supported format version.");
        if (string.IsNullOrWhiteSpace(gameVersion)) throw new InvalidDataException("The map index names no game version.");
        if (places is null || pending is null) throw new InvalidDataException("The map index lacks places or sections.");
        // Without any road no truck can be placed; such a file would answer every
        // query with "road not recognized" instead of pointing to the import.
        if (pending.Count == 0) throw new InvalidDataException("The map index contains no road section.");

        // An opportunity for a place this program does not know is left out. It is
        // never turned into a nearby guess.
        var sections = new RoadSection[pending.Count];
        for (var index = 0; index < sections.Length; index++)
        {
            var section = pending[index];
            sections[index] = new RoadSection(
                section.Id, section.Length, section.Forward, section.Backward, section.X, section.Z, section.Y,
                Known(section.ForwardOpportunities, places), Known(section.BackwardOpportunities, places),
                section.ForwardLanes, section.BackwardLanes);
        }

        return new ServiceMapIndex(gameVersion.Trim(), approach, sections, places);
    }

    private static Dictionary<int, ServicePlace> ReadPlaces(ref Utf8JsonReader reader)
    {
        Dictionary<int, ServicePlace> places = [];
        Begin(ref reader, JsonTokenType.StartArray);
        while (NextElement(ref reader, JsonTokenType.StartObject))
        {
            int? id = null;
            string? kind = null;
            double? x = null;
            double? z = null;
            while (NextProperty(ref reader))
            {
                if (reader.ValueTextEquals("id")) { reader.Read(); id = reader.GetInt32(); }
                else if (reader.ValueTextEquals("kind")) { reader.Read(); kind = reader.GetString(); }
                else if (reader.ValueTextEquals("x")) { reader.Read(); x = Finite(ref reader); }
                else if (reader.ValueTextEquals("z")) { reader.Read(); z = Finite(ref reader); }
                else SkipValue(ref reader);
            }

            if (id is null || kind is null || x is null || z is null) throw new InvalidDataException("A place lacks id, kind or position.");
            if (Kind(kind) is { } known) places[id.Value] = new ServicePlace(id.Value, known, x.Value, z.Value);
        }

        return places;
    }

    private static List<PendingSection> ReadSections(ref Utf8JsonReader reader)
    {
        List<PendingSection> sections = [];
        List<double> x = [];
        List<double> z = [];
        List<double> y = [];
        Begin(ref reader, JsonTokenType.StartArray);
        while (NextElement(ref reader, JsonTokenType.StartObject))
        {
            int? id = null;
            double? length = null;
            bool? forward = null;
            bool? backward = null;
            var hasPoints = false;
            IReadOnlyList<ServiceOpportunity>? forwardOpportunities = null;
            IReadOnlyList<ServiceOpportunity>? backwardOpportunities = null;
            // Optional: an index written before lane positions existed has neither.
            double[] forwardLanes = [];
            double[] backwardLanes = [];
            x.Clear();
            z.Clear();
            y.Clear();
            while (NextProperty(ref reader))
            {
                if (reader.ValueTextEquals("id")) { reader.Read(); id = reader.GetInt32(); }
                else if (reader.ValueTextEquals("length")) { reader.Read(); length = Finite(ref reader); }
                else if (reader.ValueTextEquals("forward")) { reader.Read(); forward = reader.GetBoolean(); }
                else if (reader.ValueTextEquals("backward")) { reader.Read(); backward = reader.GetBoolean(); }
                else if (reader.ValueTextEquals("forwardOpportunities")) forwardOpportunities = ReadOpportunities(ref reader);
                else if (reader.ValueTextEquals("backwardOpportunities")) backwardOpportunities = ReadOpportunities(ref reader);
                else if (reader.ValueTextEquals("forwardLanes")) forwardLanes = ReadLanes(ref reader);
                else if (reader.ValueTextEquals("backwardLanes")) backwardLanes = ReadLanes(ref reader);
                else if (reader.ValueTextEquals("points"))
                {
                    hasPoints = true;
                    Begin(ref reader, JsonTokenType.StartArray);
                    while (NextElement(ref reader, JsonTokenType.StartArray))
                    {
                        // [x, z, y]; further numbers of a later format are ignored.
                        var count = 0;
                        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                        {
                            var value = Finite(ref reader);
                            if (count == 0) x.Add(value);
                            else if (count == 1) z.Add(value);
                            else if (count == 2) y.Add(value);
                            count++;
                        }

                        if (count < 3) throw new InvalidDataException("A point needs x, z and y.");
                    }
                }
                else SkipValue(ref reader);
            }

            if (id is null || length is null || forward is null || backward is null || !hasPoints
                || forwardOpportunities is null || backwardOpportunities is null)
                throw new InvalidDataException("A road section lacks a required field.");
            if (x.Count < 2) throw new InvalidDataException("A road section needs at least two points.");
            if (length < 0) throw new InvalidDataException("A road section cannot have a negative length.");
            sections.Add(new PendingSection(
                id.Value, length.Value, forward.Value, backward.Value, [.. x], [.. z], [.. y],
                forwardOpportunities, backwardOpportunities, forwardLanes, backwardLanes));
        }

        return sections;
    }

    private static double[] ReadLanes(ref Utf8JsonReader reader)
    {
        List<double> lanes = [];
        Begin(ref reader, JsonTokenType.StartArray);
        while (NextElement(ref reader, JsonTokenType.Number)) lanes.Add(Finite(ref reader));
        return [.. lanes];
    }

    // An entry with a kind or side this program does not understand is left out,
    // because a wrong side or kind would mislead the driver.
    private static IReadOnlyList<ServiceOpportunity> ReadOpportunities(ref Utf8JsonReader reader)
    {
        List<ServiceOpportunity>? result = null;
        Begin(ref reader, JsonTokenType.StartArray);
        while (NextElement(ref reader, JsonTokenType.StartObject))
        {
            int? place = null;
            string? kind = null;
            string? side = null;
            double? distance = null;
            int? branches = null;
            int? turns = null;
            while (NextProperty(ref reader))
            {
                if (reader.ValueTextEquals("place")) { reader.Read(); place = reader.GetInt32(); }
                else if (reader.ValueTextEquals("kind")) { reader.Read(); kind = reader.GetString(); }
                else if (reader.ValueTextEquals("side")) { reader.Read(); side = reader.GetString(); }
                else if (reader.ValueTextEquals("distance")) { reader.Read(); distance = Finite(ref reader); }
                else if (reader.ValueTextEquals("branches")) { reader.Read(); branches = reader.GetInt32(); }
                else if (reader.ValueTextEquals("turns")) { reader.Read(); turns = reader.GetInt32(); }
                else SkipValue(ref reader);
            }

            if (place is null || kind is null || side is null || distance is null || branches is null || turns is null)
                throw new InvalidDataException("An opportunity lacks a required field.");
            if (Kind(kind) is { } knownKind && Side(side) is { } knownSide && branches >= 0 && turns >= 0)
                (result ??= []).Add(new ServiceOpportunity(place.Value, knownKind, distance.Value, knownSide, branches.Value, turns.Value));
        }

        return result is null ? [] : result.ToArray();
    }

    private static IReadOnlyList<ServiceOpportunity> Known(
        IReadOnlyList<ServiceOpportunity> opportunities, Dictionary<int, ServicePlace> places)
        => opportunities.Count == 0 || opportunities.All(item => places.ContainsKey(item.PlaceId))
            ? opportunities
            : opportunities.Where(item => places.ContainsKey(item.PlaceId)).ToArray();

    private static void Begin(ref Utf8JsonReader reader, JsonTokenType expected)
    {
        if (!reader.Read() || reader.TokenType != expected)
            throw new InvalidDataException("The map index has an unexpected structure.");
    }

    // Moves to the next property name of the current object; false at its end.
    private static bool NextProperty(ref Utf8JsonReader reader)
    {
        if (!reader.Read()) throw new InvalidDataException("The map index ends too early.");
        return reader.TokenType switch
        {
            JsonTokenType.PropertyName => true,
            JsonTokenType.EndObject => false,
            _ => throw new InvalidDataException("The map index has an unexpected structure."),
        };
    }

    // Moves to the next element of the current array; false at its end.
    private static bool NextElement(ref Utf8JsonReader reader, JsonTokenType expected)
    {
        if (!reader.Read()) throw new InvalidDataException("The map index ends too early.");
        if (reader.TokenType == JsonTokenType.EndArray) return false;
        return reader.TokenType == expected ? true : throw new InvalidDataException("The map index has an unexpected structure.");
    }

    private static void SkipValue(ref Utf8JsonReader reader)
    {
        if (!reader.Read()) throw new InvalidDataException("The map index ends too early.");
        reader.Skip();
    }

    private static double Finite(ref Utf8JsonReader reader)
    {
        var number = reader.GetDouble();
        return double.IsFinite(number) ? number : throw new InvalidDataException("The map index contains a non-finite number.");
    }

    private static ServiceKind? Kind(string? text) => text switch
    {
        "fuel" => ServiceKind.Fuel,
        "sleep" => ServiceKind.Rest,
        "both" => ServiceKind.FuelAndRest,
        _ => null,
    };

    private static EntrySide? Side(string? text) => text switch
    {
        "left" => EntrySide.Left,
        "right" => EntrySide.Right,
        "ahead" => EntrySide.Ahead,
        _ => null,
    };

    private sealed record PendingSection(
        int Id, double Length, bool Forward, bool Backward, double[] X, double[] Z, double[] Y,
        IReadOnlyList<ServiceOpportunity> ForwardOpportunities, IReadOnlyList<ServiceOpportunity> BackwardOpportunities,
        double[] ForwardLanes, double[] BackwardLanes);

    private sealed record Candidate(RoadSection Section, bool Forward, double Lateral, double Position)
    {
        public bool AtAnEnd => Position <= EndToleranceMetres || Position >= Section.DrawnLength - EndToleranceMetres;
    }
}

public enum ServiceMapState
{
    Loading,
    Ready,
    Missing,
    Outdated,
    Invalid,
}

/// <summary>The map index as the running application currently holds it.</summary>
public interface IServiceMapSource
{
    ServiceMapState State { get; }

    /// <summary>Only meaningful while <see cref="State"/> is <see cref="ServiceMapState.Ready"/>.</summary>
    ServiceMapIndex? Index { get; }
}
