using System.Globalization;

namespace HaulCue.Core;

/// <summary>Spoken texts for fuel stations and rest places ahead.</summary>
public sealed class ServiceAheadFormatter
{
    private const double MetresPerFoot = 0.3048;
    private const double MetresPerMile = 1609.344;

    private readonly OutputLanguage language;
    private readonly UnitSystem units;
    private readonly CultureInfo culture;

    public ServiceAheadFormatter(OutputLanguage language, UnitSystem units)
    {
        if (!Enum.IsDefined(language)) throw new ArgumentOutOfRangeException(nameof(language));
        if (!Enum.IsDefined(units)) throw new ArgumentOutOfRangeException(nameof(units));
        this.language = language;
        this.units = units;
        culture = CultureInfo.GetCultureInfo(language == OutputLanguage.English ? "en-US" : "de-DE");
    }

    /// <summary>"Tankstelle voraus, Einfahrt rechts in etwa 400 Metern."</summary>
    public string Announcement(ServiceKind kind, EntrySide side, double metresToEntry)
    {
        var entry = side switch
        {
            EntrySide.Left => Word(", Einfahrt links", ", entry on the left"),
            EntrySide.Right => Word(", Einfahrt rechts", ", entry on the right"),
            _ => "",
        };
        return Name(kind) + Word(" voraus", " ahead") + entry + Word(" in etwa ", " in about ") + Distance(metresToEntry) + ".";
    }

    /// <summary>Answer of the manual query. Missing coverage is never worded as "nothing ahead".</summary>
    public string Query(IServiceMapSource? source, TelemetrySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (Unavailable(source, snapshot) is { } reason) return reason;
        var ahead = source!.Index!.FindAhead(snapshot.World!);
        if (!ahead.OnKnownRoad)
            return Word("Straße nicht sicher erkannt.", "Road not recognized with certainty.");

        // Only what is reached by simply driving on; a place behind an earlier turn would mislead.
        var reachable = ahead.Services.Where(service => service.Turns == 0).ToArray();
        var fuel = reachable.FirstOrDefault(service => service.Kind is ServiceKind.Fuel or ServiceKind.FuelAndRest);
        var rest = reachable.FirstOrDefault(service => service.Kind is ServiceKind.Rest or ServiceKind.FuelAndRest);
        List<string> sentences = [];
        if (fuel is null && rest is null)
        {
            sentences.Add(Word("Keine Tankstelle und kein Schlafplatz in der Nähe voraus.",
                "No fuel station and no rest stop nearby ahead."));
        }
        else if (fuel is not null && ReferenceEquals(fuel, rest))
        {
            sentences.Add(Found(ServiceKind.FuelAndRest, fuel));
        }
        else
        {
            sentences.Add(fuel is null
                ? Word("Keine Tankstelle in der Nähe voraus.", "No fuel station nearby ahead.")
                : Found(ServiceKind.Fuel, fuel));
            sentences.Add(rest is null
                ? Word("Kein Schlafplatz in der Nähe voraus.", "No rest stop nearby ahead.")
                : Found(ServiceKind.Rest, rest));
        }

        if (snapshot.MinutesUntilRest is { } minutes)
        {
            sentences.Add(minutes <= 0
                ? Word("Pause ist fällig.", "Rest is due.")
                : Word("Pause fällig in ", "Rest due in ")
                    + new TelemetryValueFormatter(language, units).Duration(minutes * 60d) + ".");
        }

        return string.Join(" ", sentences);
    }

    /// <summary>
    /// Why a question to the map cannot be answered, or null when both the index
    /// and the position of the truck are there.
    /// </summary>
    public string? Unavailable(IServiceMapSource? source, TelemetrySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        switch (source?.State ?? ServiceMapState.Missing)
        {
            case ServiceMapState.Missing:
                return Word("Kartendaten fehlen. Bitte zuerst den Kartenimport ausführen.",
                    "Map data is missing. Run the map import first.");
            case ServiceMapState.Outdated:
                return Word("Kartendaten passen nicht zur Spielversion. Bitte den Kartenimport neu ausführen.",
                    "Map data does not match the game version. Run the map import again.");
            case ServiceMapState.Loading:
                return Word("Kartendaten werden noch geladen.", "Map data is still loading.");
            case ServiceMapState.Invalid:
                return Word("Kartendaten sind nicht lesbar. Bitte den Kartenimport neu ausführen.",
                    "Map data cannot be read. Run the map import again.");
        }

        if (source?.Index is null)
            return Word("Kartendaten werden noch geladen.", "Map data is still loading.");
        if (snapshot.World is null)
            return Word("Position nicht verfügbar. Das installierte Plugin überträgt sie noch nicht.",
                "Position unavailable. The installed plugin does not transfer it yet.");
        return null;
    }

    /// <summary>A distance the driver can judge: 50 m steps, then tenths of a kilometre.</summary>
    public string Distance(double metres)
    {
        metres = double.IsFinite(metres) ? Math.Max(0, metres) : 0;
        if (units == UnitSystem.Metric)
        {
            var rounded = Math.Max(50, Math.Round(metres / 50, MidpointRounding.AwayFromZero) * 50);
            if (rounded < 1000)
                return Number(rounded) + " " + Word("Metern", "meters");
            var kilometres = Math.Round(metres / 1000, 1, MidpointRounding.AwayFromZero);
            return Number(kilometres) + " " + Word(kilometres == 1 ? "Kilometer" : "Kilometern", kilometres == 1 ? "kilometer" : "kilometers");
        }

        if (metres < MetresPerMile / 2)
        {
            var feet = Math.Max(100, Math.Round(metres / MetresPerFoot / 100, MidpointRounding.AwayFromZero) * 100);
            return Number(feet) + " " + Word("Fuß", "feet");
        }

        var miles = Math.Round(metres / MetresPerMile, 1, MidpointRounding.AwayFromZero);
        return Number(miles) + " " + Word(miles == 1 ? "Meile" : "Meilen", miles == 1 ? "mile" : "miles");
    }

    private string Found(ServiceKind kind, UpcomingService service)
    {
        var where = service.Side switch
        {
            EntrySide.Left => Word(" links", " on the left"),
            EntrySide.Right => Word(" rechts", " on the right"),
            _ => Word(" voraus", " ahead"),
        };
        return Name(kind) + where + Word(" in etwa ", " in about ") + Distance(service.MetresToEntry) + ".";
    }

    private string Name(ServiceKind kind) => kind switch
    {
        ServiceKind.Fuel => Word("Tankstelle", "Fuel station"),
        ServiceKind.Rest => Word("Schlafplatz", "Rest stop"),
        _ => Word("Tankstelle und Schlafplatz", "Fuel station and rest stop"),
    };

    private string Word(string german, string english) => language == OutputLanguage.English ? english : german;

    private string Number(double value) => value.ToString("0.#", culture);
}
