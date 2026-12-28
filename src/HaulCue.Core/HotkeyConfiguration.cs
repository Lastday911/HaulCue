using System.Globalization;
using System.Text;
using System.Text.Json;

namespace HaulCue.Core;

public enum HotkeyFailureKind
{
    InvalidConfiguration,
    InvalidChord,
    Duplicate,
    RegistrationFailed,
    ControlInputFailed,
}

public sealed class HotkeyConfigurationException(
    HotkeyFailureKind kind,
    string commandId,
    string combination,
    string? conflictingCommandId = null,
    int? nativeError = null,
    Exception? innerException = null)
    : Exception($"Hotkey {commandId}: {combination} ({kind}; {conflictingCommandId}; {nativeError}).", innerException)
{
    public HotkeyFailureKind Kind { get; } = kind;
    public string CommandId { get; } = commandId;
    public string Combination { get; } = combination;
    public string? ConflictingCommandId { get; } = conflictingCommandId;
    public int? NativeError { get; } = nativeError;
    public string? JsonPath { get; internal set; }
    public long? LineNumber { get; internal set; }

    public string FormatMessage(OutputLanguage language)
    {
        var english = language == OutputLanguage.English;
        string Name(string id) => id == "controlStop" ? (english ? "Ctrl speech stop" : "Strg-Sprachstopp")
            : HotkeyConfiguration.Definitions.FirstOrDefault(d => d.Id == id)?.Name(language) ?? id;
        var reason = Kind switch
        {
            HotkeyFailureKind.ControlInputFailed => english
                ? $"Windows could not enable passive Ctrl detection. Windows error: {NativeError}."
                : $"Windows konnte die passive Strg-Erkennung nicht aktivieren. Windows-Fehler: {NativeError}.",
            HotkeyFailureKind.Duplicate => english
                ? $"The combination is also assigned to {Name(ConflictingCommandId ?? "?")}."
                : $"Die Kombination ist auch für {Name(ConflictingCommandId ?? "?")} vorgesehen.",
            HotkeyFailureKind.RegistrationFailed => english
                ? $"Windows could not register this combination. It may already be in use. Windows error: {NativeError}."
                : $"Windows konnte diese Kombination nicht registrieren. Sie ist möglicherweise bereits belegt. Windows-Fehler: {NativeError}.",
            HotkeyFailureKind.InvalidChord => english
                ? "Use modifiers Ctrl, Shift, Windows or Alt and one letter, digit or F key (except F12)."
                : "Verwenden Sie Strg, Umschalt, Windows oder Alt und einen Buchstaben, eine Ziffer oder eine F-Taste (außer F12).",
            _ => english ? "Invalid hotkey JSON configuration." : "Ungültige JSON-Hotkey-Konfiguration.",
        };
        var detail = english ? Combination : Combination switch
        {
            "Expected an object" => "Ein JSON-Objekt wird erwartet",
            "Duplicate property" => "Doppeltes Feld",
            "Unknown, duplicate or non-string command" => "Unbekannter oder doppelter Befehl, oder der Wert ist kein Text",
            "Unknown or duplicate command" => "Unbekannter oder doppelter Befehl",
            "Missing commands" => "Befehle fehlen",
            _ => Combination,
        };
        if (detail.Length > 128) detail = detail[..128] + "…";
        return $"{Name(CommandId)}: {detail}. {reason}";
    }
}

public readonly record struct HotkeyChord(uint Modifiers, uint VirtualKey)
{
    public bool IsValid => Modifiers is > 0 and <= 15
        && (VirtualKey is >= 'A' and <= 'Z' or >= '0' and <= '9'
            || (VirtualKey is >= 0x70 and <= 0x87 && VirtualKey != 0x7B));

    // The file format; TryParse also reads the German names of Describe.
    public override string ToString() => Format("Ctrl", "Shift");

    public string Describe(OutputLanguage language) => language == OutputLanguage.English ? ToString() : Format("Strg", "Umschalt");

    private string Format(string control, string shift)
    {
        var parts = new List<string>();
        if ((Modifiers & 2) != 0) parts.Add(control);
        if ((Modifiers & 4) != 0) parts.Add(shift);
        if ((Modifiers & 8) != 0) parts.Add("Windows");
        if ((Modifiers & 1) != 0) parts.Add("Alt");
        parts.Add(VirtualKey is >= 0x70 and <= 0x87
            ? "F" + (VirtualKey - 0x6F).ToString(CultureInfo.InvariantCulture)
            : ((char)VirtualKey).ToString());
        return string.Join("+", parts);
    }

    public static bool TryParse(string text, out HotkeyChord chord)
    {
        chord = default;
        if (text.Length > 128) return false;
        var tokens = text.Split('+', StringSplitOptions.TrimEntries);
        uint modifiers = 0;
        uint key = 0;
        foreach (var raw in tokens)
        {
            var token = raw.ToUpperInvariant();
            uint modifier = token switch
            {
                "CTRL" or "CONTROL" or "STRG" => 2,
                "SHIFT" or "UMSCHALT" => 4,
                "WIN" or "WINDOWS" => 8,
                "ALT" => 1,
                _ => 0,
            };
            if (modifier != 0)
            {
                if ((modifiers & modifier) != 0) return false;
                modifiers |= modifier;
                continue;
            }

            if (key != 0) return false;
            if (token.Length == 1 && token[0] is >= 'A' and <= 'Z' or >= '0' and <= '9')
                key = token[0];
            else if (token.StartsWith('F')
                && int.TryParse(token.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number is >= 1 and <= 24)
                key = (uint)(0x6F + number);
            else
                return false;
        }

        chord = new HotkeyChord(modifiers, key);
        return chord.IsValid;
    }
}

public sealed record HotkeyBinding(HotkeyCommand Command, HotkeyChord Chord);

public sealed record HotkeyDefinition(
    string Id, HotkeyCommand Command, char DefaultKey, string GermanName, string EnglishName)
{
    public string Name(OutputLanguage language) => language == OutputLanguage.English ? EnglishName : GermanName;
}

public static class HotkeyConfiguration
{
    public static IReadOnlyList<HotkeyDefinition> Definitions { get; } = Array.AsReadOnly<HotkeyDefinition>(
    [
        new("shortStatus", HotkeyCommand.ShortStatus, 'S', "Kurzer Status", "Short status"),
        new("fullStatus", HotkeyCommand.FullStatus, 'U', "Vollständiger Status", "Full status"),
        new("speed", HotkeyCommand.Speed, 'G', "Fahrt", "Driving"),
        new("navigation", HotkeyCommand.Navigation, 'N', "Navigation", "Navigation"),
        new("job", HotkeyCommand.Job, 'J', "Auftrag", "Job"),
        new("fuel", HotkeyCommand.Fuel, 'F', "Kraftstoff", "Fuel"),
        new("damage", HotkeyCommand.Damage, 'D', "Schäden und Verschleiß", "Damage and wear"),
        new("vehicle", HotkeyCommand.Vehicle, 'V', "Licht und Fahrzeugzustände", "Lights and vehicle states"),
        new("trailers", HotkeyCommand.Trailers, 'A', "Anhänger und Fracht", "Trailers and cargo"),
        new("distance", HotkeyCommand.Distance, 'K', "Kilometerstände", "Odometers"),
        new("servicesAhead", HotkeyCommand.ServicesAhead, 'R', "Tanken und Schlafen voraus", "Fuel and rest ahead"),
        new("nearestRoad", HotkeyCommand.NearestRoad, 'Z', "Nächste Straße", "Nearest road"),
    ]);

    public static IReadOnlyList<HotkeyBinding> Defaults { get; } = Array.AsReadOnly(
        Definitions.Select(d => new HotkeyBinding(d.Command, new HotkeyChord(14, d.DefaultKey))).ToArray());

    public static IReadOnlyList<HotkeyBinding> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var chords = Defaults.ToDictionary(b => b.Command, b => b.Chord);
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                throw Invalid("$", "Expected an object");
            var sections = document.RootElement.EnumerateObject().Where(p => p.Name == "hotkeys").ToArray();
            if (sections.Length > 1) throw Invalid("hotkeys", "Duplicate property");
            if (sections.Length == 1)
            {
                if (sections[0].Value.ValueKind != JsonValueKind.Object)
                    throw Invalid("hotkeys", "Expected an object");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in sections[0].Value.EnumerateObject())
                {
                    var definition = Definitions.FirstOrDefault(d => d.Id == property.Name);
                    if (definition is null || !seen.Add(property.Name) || property.Value.ValueKind != JsonValueKind.String)
                        throw Invalid(property.Name, "Unknown, duplicate or non-string command");
                    var text = property.Value.GetString()!;
                    if (!HotkeyChord.TryParse(text, out var chord))
                        throw new HotkeyConfigurationException(HotkeyFailureKind.InvalidChord, property.Name, text);
                    chords[definition.Command] = chord;
                }
            }

            var result = Definitions.Select(d => new HotkeyBinding(d.Command, chords[d.Command])).ToArray();
            Validate(result);
            return Array.AsReadOnly(result);
        }
        catch (JsonException exception)
        {
            throw new HotkeyConfigurationException(HotkeyFailureKind.InvalidConfiguration, "$",
                $"JSON: {exception.LineNumber + 1}:{exception.BytePositionInLine + 1}", innerException: exception)
            { JsonPath = exception.Path ?? "$", LineNumber = exception.LineNumber + 1 };
        }
        catch (HotkeyConfigurationException exception)
        {
            LocateFailure(json, exception);
            throw;
        }
    }

    private static void LocateFailure(string json, HotkeyConfigurationException failure)
    {
        // Only reached after a successful JSON parse. Keep positions out of the normal registration path.
        var bytes = Encoding.UTF8.GetBytes(json);
        var reader = new Utf8JsonReader(bytes);
        var positions = new Dictionary<string, (string Path, long Line)>(StringComparer.Ordinal);
        var inHotkeys = false;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.PropertyName) continue;
            var name = reader.GetString()!;
            if (reader.CurrentDepth == 1) inHotkeys = name == "hotkeys";
            if ((reader.CurrentDepth == 1 && name == "hotkeys") || (reader.CurrentDepth == 2 && inHotkeys))
            {
                var path = reader.CurrentDepth == 1 ? "$.hotkeys" : "$.hotkeys." + name;
                positions[name] = (path, bytes.AsSpan(0, checked((int)reader.TokenStartIndex)).Count((byte)'\n') + 1);
            }
        }
        if (positions.TryGetValue(failure.CommandId, out var position)
            || (failure.ConflictingCommandId is { } other && positions.TryGetValue(other, out position)))
        {
            failure.JsonPath = position.Path;
            failure.LineNumber = position.Line;
        }
        else
        {
            failure.JsonPath = "$";
            failure.LineNumber = 1;
        }
    }

    public static void Validate(IReadOnlyList<HotkeyBinding> bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        var commands = new HashSet<HotkeyCommand>();
        var chords = new Dictionary<HotkeyChord, string>();
        foreach (var binding in bindings)
        {
            var definition = Definitions.FirstOrDefault(d => d.Command == binding.Command);
            var id = definition?.Id ?? binding.Command.ToString();
            if (definition is null || !commands.Add(binding.Command)) throw Invalid(id, "Unknown or duplicate command");
            if (!binding.Chord.IsValid)
                throw new HotkeyConfigurationException(HotkeyFailureKind.InvalidChord, id, binding.Chord.ToString());
            if (!chords.TryAdd(binding.Chord, id))
                throw new HotkeyConfigurationException(HotkeyFailureKind.Duplicate, chords[binding.Chord],
                    binding.Chord.ToString(), id);
        }
        if (commands.Count != Definitions.Count) throw Invalid("hotkeys", "Missing commands");
    }

    private static HotkeyConfigurationException Invalid(string id, string detail) =>
        new(HotkeyFailureKind.InvalidConfiguration, id, detail);
}
