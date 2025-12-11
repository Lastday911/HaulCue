namespace HaulCue.Core;

// Conditions describe current truth and a distinct safe rearm point. Product
// thresholds and their hysteresis are supplied by the following rule tickets.
public sealed record RuleSignal(string Key, bool? IsActive, bool CanRearm, Announcement Message);

public interface ITelemetryRule
{
    IReadOnlyList<RuleSignal> Evaluate(TelemetrySnapshot snapshot);
}

/// <summary>
/// A rule that has to remember the drive, for example which place it already
/// announced. The engine tells it about baselines and resets; it takes no part
/// in the slot-aligned replay state of the threshold rules.
/// </summary>
public interface IStatefulTelemetryRule
{
    IReadOnlyList<Announcement> Observe(TelemetrySnapshot snapshot, bool isBaseline);

    void Reset();
}

// Slot-aligned state contains no signal keys (which can contain game names).
// Restore uses the same versioned rules and first snapshot to rebuild those keys.
public sealed record RuleReplayState(bool NeedsBaseline, IReadOnlyList<IReadOnlyList<bool?>> Armed);

public sealed class TelemetryRuleEngine
{
    private readonly ITelemetryRule[] rules;
    private readonly IStatefulTelemetryRule[] statefulRules;
    private Dictionary<(int Rule, string Key), bool> armed = [];
    private bool needsBaseline = true;

    public TelemetryRuleEngine(
        IReadOnlyList<ITelemetryRule> rules,
        IReadOnlyList<IStatefulTelemetryRule>? statefulRules = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        this.rules = rules.ToArray();
        if (this.rules.Any(rule => rule is null)) throw new ArgumentException("A rule cannot be null.", nameof(rules));
        this.statefulRules = statefulRules?.ToArray() ?? [];
        if (this.statefulRules.Any(rule => rule is null)) throw new ArgumentException("A rule cannot be null.", nameof(statefulRules));
    }

    public IReadOnlyList<Announcement> Observe(TelemetrySnapshot snapshot, bool isBaseline = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Status != TelemetryStatus.Live)
        {
            // Paused data is retained for manual queries, not evidence of a crossing.
            // Resume, reconnect and gaps all establish a new quiet rule baseline.
            Reset();
            return [];
        }

        var baseline = needsBaseline || isBaseline;
        Dictionary<(int Rule, string Key), bool> next = [];
        List<Announcement> messages = [];
        for (var index = 0; index < rules.Length; index++)
        {
            HashSet<string> seen = new(StringComparer.Ordinal);
            foreach (var signal in rules[index].Evaluate(snapshot))
            {
                if (string.IsNullOrWhiteSpace(signal.Key) || !seen.Add(signal.Key))
                    throw new InvalidOperationException("Rule signal keys must be nonempty and unique within a rule.");
                if (signal.IsActive is not { } active) continue;
                if (active && signal.CanRearm)
                    throw new InvalidOperationException("An active rule condition cannot simultaneously rearm.");
                var key = (index, signal.Key);
                if (baseline || !armed.TryGetValue(key, out var wasArmed))
                {
                    next[key] = !active;
                    continue;
                }

                if (active && wasArmed) messages.Add(signal.Message);
                next[key] = active ? false : wasArmed || signal.CanRearm;
            }
        }

        foreach (var rule in statefulRules) messages.AddRange(rule.Observe(snapshot, baseline));

        // Missing conditions become unknown, not remembered indefinitely across field gaps.
        armed = next;
        needsBaseline = false;
        return messages.OrderBy(message => message.Priority).ToArray();
    }

    public void Reset()
    {
        armed.Clear();
        needsBaseline = true;
        foreach (var rule in statefulRules) rule.Reset();
    }

    public RuleReplayState CaptureReplayState(TelemetrySnapshot firstSnapshot) => new(needsBaseline,
        rules.Select((rule, index) => (IReadOnlyList<bool?>)rule.Evaluate(firstSnapshot)
            .Select(signal => armed.TryGetValue((index, signal.Key), out var value) ? (bool?)value : null).ToArray()).ToArray());

    public void RestoreReplayState(TelemetrySnapshot firstSnapshot, RuleReplayState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Armed is null || state.Armed.Count != rules.Length) throw new ArgumentException("Replay rule set differs.", nameof(state));
        Dictionary<(int Rule, string Key), bool> restored = [];
        for (var index = 0; index < rules.Length; index++)
        {
            var signals = rules[index].Evaluate(firstSnapshot);
            if (state.Armed[index] is null || state.Armed[index].Count != signals.Count)
                throw new ArgumentException("Replay rule signals differ.", nameof(state));
            for (var slot = 0; slot < signals.Count; slot++)
                if (state.Armed[index][slot] is { } value) restored.Add((index, signals[slot].Key), value);
        }
        armed = restored;
        needsBaseline = state.NeedsBaseline;
    }
}
