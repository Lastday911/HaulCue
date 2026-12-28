namespace HaulCue.Core;

public enum ServiceAnnouncementMode
{
    Always,
    WhenNeeded,
    Off,
}

public sealed record ServiceAnnouncementSettings(
    ServiceAnnouncementMode Fuel = ServiceAnnouncementMode.Always,
    ServiceAnnouncementMode Rest = ServiceAnnouncementMode.Always);

/// <summary>
/// Announces each fuel station or rest place once, shortly before the point
/// where its entry must be taken, and only when it is reached from the road and
/// direction the truck is on.
/// </summary>
/// <remarks>
/// The rule remembers the drive: inside a junction the map index knows no road
/// section, so a place must stay known across such a gap. A place first seen at
/// a new start (first position, baseline, jump of the position, map just
/// loaded) is taken as already known and stays silent.
/// </remarks>
public sealed class ServiceAheadRule : IStatefulTelemetryRule
{
    // Time to hear the message, decide and brake before the entry.
    private const double LeadSeconds = 20;
    private const double MinimumLeadMetres = 250;
    // Below this the entry can no longer be taken comfortably; say nothing.
    private const double TooLateSeconds = 4;
    private const double TooLateMetres = 30;
    // Further than any truck moves between two snapshots: fast travel, a load or a gap.
    private const double JumpMetres = 150;
    // Places behind one entry are spoken as one message.
    private const double SameEntryMetres = 75;
    private const double ForgetBeyondApproachMetres = 1000;
    // Any real movement backwards counts. 0.1 km/h is the standstill tolerance
    // the value formatter uses too: far above sensor noise at rest.
    private const double ReverseMetresPerSecond = -0.1 / 3.6;
    private const double FuelNeededRatio = 0.25;
    private const int RestNeededMinutes = 120;

    private readonly IServiceMapSource map;
    private readonly ServiceAnnouncementSettings settings;
    private readonly ServiceAheadFormatter formatter;
    // Per place, because one place can have its pumps and its rest area behind different entries.
    private readonly HashSet<int> announcedFuel = [];
    private readonly HashSet<int> announcedRest = [];
    private ServiceMapIndex? observedIndex;
    private (double X, double Z)? lastPosition;

    public ServiceAheadRule(
        IServiceMapSource map, ServiceAnnouncementSettings settings, OutputLanguage language, UnitSystem units)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(settings);
        if (!Enum.IsDefined(settings.Fuel) || !Enum.IsDefined(settings.Rest)) throw new ArgumentOutOfRangeException(nameof(settings));
        this.map = map;
        this.settings = settings;
        formatter = new ServiceAheadFormatter(language, units);
    }

    public IReadOnlyList<Announcement> Observe(TelemetrySnapshot snapshot, bool isBaseline)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (map.State != ServiceMapState.Ready || map.Index is not { } index)
        {
            Reset();
            return [];
        }

        if (snapshot.World is not { } world) return [];

        var newStart = isBaseline
            || !ReferenceEquals(index, observedIndex)
            || lastPosition is not { } last
            || Distance(last.X, last.Z, world.X, world.Z) > JumpMetres;
        if (newStart)
        {
            announcedFuel.Clear();
            announcedRest.Clear();
        }

        observedIndex = index;
        lastPosition = (world.X, world.Z);

        // While rolling backwards nothing lies "ahead" in the sense of the drive.
        var speed = snapshot.SpeedMetresPerSecond ?? 0;
        if (speed < ReverseMetresPerSecond) return [];

        Forget(index, world);
        var lead = Math.Max(MinimumLeadMetres, speed * LeadSeconds);
        var tooLate = Math.Max(TooLateMetres, speed * TooLateSeconds);
        var due = index.FindAhead(world).Services
            .Where(service => service.Turns == 0)
            .Select(service => (Service: service, Kind: StillNew(service.PlaceId, Wanted(service.Kind, snapshot))))
            .Where(item => item.Kind is not null)
            .Select(item => (item.Service, Kind: item.Kind!.Value))
            .ToList();

        List<Announcement> messages = [];
        while (due.FindIndex(item => item.Service.MetresToEntry <= lead) is >= 0 and var first)
        {
            var (service, kind) = due[first];
            due.RemoveAt(first);
            Remember(service.PlaceId, kind);
            for (var candidate = due.Count - 1; candidate >= 0; candidate--)
            {
                var other = due[candidate];
                if (other.Service.Side != service.Side
                    || Math.Abs(other.Service.MetresToEntry - service.MetresToEntry) > SameEntryMetres)
                    continue;
                kind = Union(kind, other.Kind);
                Remember(other.Service.PlaceId, other.Kind);
                due.RemoveAt(candidate);
            }

            if (!newStart && service.MetresToEntry >= tooLate)
                messages.Add(new Announcement(MessagePriority.Guidance, formatter.Announcement(kind, service.Side, service.MetresToEntry)));
        }

        return messages;
    }

    public void Reset()
    {
        announcedFuel.Clear();
        announcedRest.Clear();
        observedIndex = null;
        lastPosition = null;
    }

    // A place becomes new again once the truck has clearly left its surroundings.
    private void Forget(ServiceMapIndex index, WorldPlacementTelemetry world)
    {
        if (announcedFuel.Count == 0 && announcedRest.Count == 0) return;
        var limit = index.ApproachMetres + ForgetBeyondApproachMetres;
        bool Left(int place) => !index.Places.TryGetValue(place, out var known)
            || Distance(known.X, known.Z, world.X, world.Z) > limit;
        announcedFuel.RemoveWhere(Left);
        announcedRest.RemoveWhere(Left);
    }

    private void Remember(int place, ServiceKind kind)
    {
        if (kind is ServiceKind.Fuel or ServiceKind.FuelAndRest) announcedFuel.Add(place);
        if (kind is ServiceKind.Rest or ServiceKind.FuelAndRest) announcedRest.Add(place);
    }

    // What of the wanted services of this place has not been announced on this approach yet.
    private ServiceKind? StillNew(int place, ServiceKind? wanted)
    {
        if (wanted is not { } kind) return null;
        var fuel = (kind is ServiceKind.Fuel or ServiceKind.FuelAndRest) && !announcedFuel.Contains(place);
        var rest = (kind is ServiceKind.Rest or ServiceKind.FuelAndRest) && !announcedRest.Contains(place);
        return (fuel, rest) switch
        {
            (true, true) => ServiceKind.FuelAndRest,
            (true, false) => ServiceKind.Fuel,
            (false, true) => ServiceKind.Rest,
            _ => null,
        };
    }

    private ServiceKind? Wanted(ServiceKind offered, TelemetrySnapshot snapshot)
    {
        var fuel = (offered is ServiceKind.Fuel or ServiceKind.FuelAndRest) && settings.Fuel switch
        {
            ServiceAnnouncementMode.Always => true,
            // An unknown fuel level is not evidence of a full tank.
            ServiceAnnouncementMode.WhenNeeded => FuelLevelAnalysis.Ratio(snapshot.Fuel) is not { } ratio || ratio <= FuelNeededRatio,
            _ => false,
        };
        var rest = (offered is ServiceKind.Rest or ServiceKind.FuelAndRest) && settings.Rest switch
        {
            ServiceAnnouncementMode.Always => true,
            // Without fatigue simulation the game reports no time and no rest is needed.
            ServiceAnnouncementMode.WhenNeeded => snapshot.MinutesUntilRest is <= RestNeededMinutes,
            _ => false,
        };
        return (fuel, rest) switch
        {
            (true, true) => ServiceKind.FuelAndRest,
            (true, false) => ServiceKind.Fuel,
            (false, true) => ServiceKind.Rest,
            _ => null,
        };
    }

    private static ServiceKind Union(ServiceKind first, ServiceKind second)
        => first == second ? first : ServiceKind.FuelAndRest;

    private static double Distance(double x1, double z1, double x2, double z2)
        => Math.Sqrt(((x2 - x1) * (x2 - x1)) + ((z2 - z1) * (z2 - z1)));
}
