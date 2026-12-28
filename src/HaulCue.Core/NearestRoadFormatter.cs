using System.Globalization;

namespace HaulCue.Core;

/// <summary>
/// Answer of the query "nearest road". It hands the driver a
/// ready command for the developer console of the game; HaulCue itself presses
/// no key in the game and moves nothing.
/// </summary>
public sealed class NearestRoadFormatter
{
    private const double MetresPerFoot = 0.3048;
    private const double MetresPerMile = 1609.344;

    // The camera of the game is placed slightly above the road so that the
    // truck is set down onto it instead of into it.
    private const double HeightAboveRoadMetres = 0.5;

    private readonly OutputLanguage language;
    private readonly UnitSystem units;
    private readonly CultureInfo culture;
    private readonly ServiceAheadFormatter map;

    public NearestRoadFormatter(OutputLanguage language, UnitSystem units)
    {
        map = new ServiceAheadFormatter(language, units);
        this.language = language;
        this.units = units;
        culture = CultureInfo.GetCultureInfo(language == OutputLanguage.English ? "en-US" : "de-DE");
    }

    /// <summary>
    /// Finds the nearest road, passes the console command to
    /// <paramref name="copyText"/> and says what happened. Nothing is passed on
    /// unless a road was found from a current position.
    /// </summary>
    public string Query(IServiceMapSource? source, TelemetrySnapshot snapshot, Func<string, bool>? copyText)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (map.Unavailable(source, snapshot) is { } reason) return reason;
        if (source!.Index!.NearestRoad(snapshot.World!) is not { } road)
            return Word("Keine Straße in der Nähe gefunden.", "No road found nearby.");
        if (copyText is null || !copyText(ConsoleCommand(road)))
            return Word("Zwischenablage nicht verfügbar. Befehl nicht kopiert.", "Clipboard unavailable. Command not copied.");
        return Word("Nächste Straße in etwa ", "Nearest road in about ") + Distance(road.DistanceMetres)
            + Word(". Goto-Befehl kopiert.", ". Goto command copied.")
            // Only with a map index from before lane positions were imported.
            + (road.LaneKnown ? "" : Word(" Spurlage unbekannt, Punkt auf der Mittellinie.", " Lane position unknown, point on the centre line."));
    }

    /// <summary>
    /// "goto x;y;z;yaw;pitch" as the developer console of the game reads it:
    /// x east, y up, z south in metres, yaw in radians with 0 north and a
    /// quarter turn to the east as +π/2 (clockwise, opposite to the telemetry
    /// heading), pitch level.
    /// </summary>
    public static string ConsoleCommand(NearestRoadPoint road)
    {
        ArgumentNullException.ThrowIfNull(road);
        var yaw = -road.HeadingTurns * 2 * Math.PI;
        if (yaw <= -Math.PI) yaw += 2 * Math.PI;
        return string.Create(CultureInfo.InvariantCulture,
            $"goto {Fixed(road.X, 2)};{Fixed(road.Y + HeightAboveRoadMetres, 2)};{Fixed(road.Z, 2)};{Fixed(yaw, 4)};0");
    }

    /// <summary>A distance to judge how far away the road is: 10 m steps, then tenths of a kilometre.</summary>
    public string Distance(double metres)
    {
        metres = double.IsFinite(metres) ? Math.Max(0, metres) : 0;
        if (units == UnitSystem.Metric)
        {
            var rounded = Math.Max(10, Math.Round(metres / 10, MidpointRounding.AwayFromZero) * 10);
            if (rounded < 1000)
                return Number(rounded) + " " + Word("Metern", "meters");
            var kilometres = Math.Round(metres / 1000, 1, MidpointRounding.AwayFromZero);
            return Number(kilometres) + " " + Word(kilometres == 1 ? "Kilometer" : "Kilometern", kilometres == 1 ? "kilometer" : "kilometers");
        }

        if (metres < MetresPerMile / 2)
        {
            var feet = Math.Max(50, Math.Round(metres / MetresPerFoot / 50, MidpointRounding.AwayFromZero) * 50);
            return Number(feet) + " " + Word("Fuß", "feet");
        }

        var miles = Math.Round(metres / MetresPerMile, 1, MidpointRounding.AwayFromZero);
        return Number(miles) + " " + Word(miles == 1 ? "Meile" : "Meilen", miles == 1 ? "mile" : "miles");
    }

    // Rounds first and adds zero so that a tiny negative value is not written as "-0.00".
    private static string Fixed(double value, int decimals)
        => (Math.Round(value, decimals, MidpointRounding.AwayFromZero) + 0d)
            .ToString(decimals == 2 ? "0.00" : "0.####", CultureInfo.InvariantCulture);

    private string Word(string german, string english) => language == OutputLanguage.English ? english : german;

    private string Number(double value) => value.ToString("0.#", culture);
}
