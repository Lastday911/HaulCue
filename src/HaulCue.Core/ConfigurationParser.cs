using System.Text;
using System.Text.Json;

namespace HaulCue.Core;

public enum UnitSystem { Metric, Imperial }
public enum ConfiguredLanguage { Auto, German, English }
public sealed record DiagnosticSettings(bool IncludeNames = false, bool IncludePosition = false);
public sealed record EffectiveSettings(ConfiguredLanguage Language, UnitSystem Units)
{
    public int SchemaVersion => 1;
    public IReadOnlyList<HotkeyBinding> Hotkeys { get; init; } = HotkeyConfiguration.Defaults;
    public DiagnosticSettings Diagnostics { get; init; } = new();
    public ServiceAnnouncementSettings ServiceAnnouncements { get; init; } = new();
    public string NvdaPortablePath { get; init; } = "NVDA/nvda.exe";
    public string MapImportPath { get; init; } = "MapImport/HaulCue.MapImport.exe";
    public bool OpenWindowAtStart { get; init; } = true;
}

public sealed record ConfigurationError(string Field, string Reason, long LineNumber = 1, string? GermanReason = null)
{
    public string Describe(OutputLanguage language) => language == OutputLanguage.English ? Reason : GermanReason ?? Reason;
}

public sealed record ConfigurationResult(EffectiveSettings Settings, IReadOnlyList<ConfigurationError> Errors, bool IsFatal = false);

public static class WarningThresholds
{
    public static IReadOnlyList<int> FuelPercent { get; } = Array.AsReadOnly<int>([20, 10, 5]);
    public static IReadOnlyList<int> WearPercent { get; } = Array.AsReadOnly<int>([5, 10, 25, 50]);
}

public static class ConfigurationParser
{
    // Users edit this file by hand, often with a screen reader. The default encoder
    // would escape every plus sign in a hotkey and every umlaut in a path.
    public static JsonSerializerOptions WriteOptions { get; } = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string DefaultJson => Write(new(ConfiguredLanguage.Auto, UnitSystem.Metric));

    /// <summary>The complete document for these settings; parsing it returns the same settings.</summary>
    public static string Write(EffectiveSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return JsonSerializer.Serialize(new
        {
            schemaVersion = settings.SchemaVersion,
            language = settings.Language switch { ConfiguredLanguage.German => "de", ConfiguredLanguage.English => "en", _ => "auto" },
            units = settings.Units == UnitSystem.Imperial ? "imperial" : "metric",
            openWindowAtStart = settings.OpenWindowAtStart,
            nvdaPortablePath = settings.NvdaPortablePath,
            mapImportPath = settings.MapImportPath,
            hotkeys = HotkeyConfiguration.Definitions.ToDictionary(x => x.Id,
                x => settings.Hotkeys.Single(b => b.Command == x.Command).Chord.ToString()),
            diagnostics = new { includeNames = settings.Diagnostics.IncludeNames, includePosition = settings.Diagnostics.IncludePosition },
            serviceAnnouncements = new { fuel = Mode(settings.ServiceAnnouncements.Fuel), rest = Mode(settings.ServiceAnnouncements.Rest) },
            thresholds = new { fuelPercent = WarningThresholds.FuelPercent, wearPercent = WarningThresholds.WearPercent },
        }, WriteOptions) + Environment.NewLine;

        static string Mode(ServiceAnnouncementMode mode) => mode switch
        {
            ServiceAnnouncementMode.Always => "always",
            ServiceAnnouncementMode.WhenNeeded => "whenNeeded",
            _ => "off",
        };
    }

    public static ConfigurationResult Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            return new Validation(json).Read(document.RootElement);
        }
        catch (JsonException error)
        {
            return new(new(ConfiguredLanguage.Auto, UnitSystem.Metric),
                [new(error.Path ?? "$", "Invalid JSON. Comments and trailing commas are not allowed.",
                    (error.LineNumber ?? 0) + 1, "Ungültiges JSON. Kommentare und abschließende Kommas sind nicht erlaubt.")]);
        }
        catch (InvalidUnicodeException error)
        {
            return new(new(ConfiguredLanguage.Auto, UnitSystem.Metric),
                [new(error.Field, "Invalid Unicode escape; defaults used.", error.Line,
                    "Ungültiger Unicode-Escape; Standards werden verwendet.")]);
        }
    }

    private sealed class InvalidUnicodeException(string field, long line) : Exception
    {
        public string Field { get; } = field;
        public long Line { get; } = line;
    }

    private sealed class Validation
    {
        private readonly Dictionary<string, long> lines = new(StringComparer.Ordinal);
        private readonly List<ConfigurationError> errors = [];
        private bool fatal;

        public Validation(string json)
        {
            var bytes = Encoding.UTF8.GetBytes(json);
            var reader = new Utf8JsonReader(bytes);
            string section = "";
            var currentField = "$";
            var previous = 0;
            long line = 1;
            while (reader.Read())
            {
                var position = checked((int)reader.TokenStartIndex);
                line += bytes.AsSpan(previous, position - previous).Count((byte)'\n');
                previous = position;
                if (reader.TokenType is not (JsonTokenType.PropertyName or JsonTokenType.String)) continue;
                string text;
                try { text = reader.GetString()!; }
                catch (InvalidOperationException)
                {
                    throw new InvalidUnicodeException(reader.TokenType == JsonTokenType.PropertyName ? "$" : currentField, line);
                }
                if (reader.TokenType != JsonTokenType.PropertyName) continue;
                if (reader.CurrentDepth == 1) section = text;
                currentField = reader.CurrentDepth == 1 ? "$." + section : "$." + section + "." + text;
                if (reader.CurrentDepth <= 2) lines[currentField] = line;
            }
        }

        public ConfigurationResult Read(JsonElement root)
        {
            var fields = Object(root, "$", ["schemaVersion", "language", "units", "hotkeys", "diagnostics", "thresholds", "nvdaPortablePath", "mapImportPath", "openWindowAtStart", "serviceAnnouncements"]);
            var language = ConfiguredLanguage.Auto;
            var units = UnitSystem.Metric;
            var nvdaPath = "NVDA/nvda.exe";
            if (fields.TryGetValue("nvdaPortablePath", out var portablePath))
            {
                if (Text(portablePath) is { Length: > 0 and <= 1024 } path && !string.IsNullOrWhiteSpace(path)) nvdaPath = path;
                else Error("$.nvdaPortablePath", "Expected a local path to portable nvda.exe; startup stopped.",
                    "Ein lokaler Pfad zur portablen nvda.exe wird erwartet; Start abgebrochen.", true);
            }
            var mapImportPath = "MapImport/HaulCue.MapImport.exe";
            if (fields.TryGetValue("mapImportPath", out var importPath))
            {
                if (Text(importPath) is { Length: > 0 and <= 1024 } path && !string.IsNullOrWhiteSpace(path)) mapImportPath = path;
                else Error("$.mapImportPath", "Expected the path of the map import program; default used.",
                    "Erwartet wird der Pfad des Kartenimportprogramms; der Standard wird verwendet.");
            }
            var openWindow = true;
            if (fields.TryGetValue("openWindowAtStart", out var open))
            {
                openWindow = open.ValueKind != JsonValueKind.False;
                if (open.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    Error("$.openWindowAtStart", "Expected true or false; the window opens at startup.", "Erwartet wird true oder false; das Fenster öffnet sich beim Start.");
            }
            if (fields.TryGetValue("schemaVersion", out var version)
                && (version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != 1))
                Error("$.schemaVersion", "Only schema version 1 is supported; startup stopped.", "Nur Schema-Version 1 wird unterstützt; Start abgebrochen.", true);
            if (fields.TryGetValue("language", out var lang))
            {
                language = Text(lang) switch { "de" => ConfiguredLanguage.German, "en" => ConfiguredLanguage.English, _ => ConfiguredLanguage.Auto };
                if (Text(lang) is not ("auto" or "de" or "en"))
                    Error("$.language", "Expected 'auto', 'de' or 'en'.", "Erwartet wird 'auto', 'de' oder 'en'.");
            }
            if (fields.TryGetValue("units", out var unit))
            {
                units = Text(unit) == "imperial" ? UnitSystem.Imperial : UnitSystem.Metric;
                if (Text(unit) is not ("metric" or "imperial"))
                    Error("$.units", "Expected 'metric' or 'imperial'.", "Erwartet wird 'metric' oder 'imperial'.");
            }
            var includeNames = false;
            var includePosition = false;
            if (fields.TryGetValue("diagnostics", out var diagnostics))
            {
                var options = Object(diagnostics, "$.diagnostics", ["includeNames", "includePosition"]);
                if (options.TryGetValue("includeNames", out var names))
                {
                    includeNames = names.ValueKind == JsonValueKind.True;
                    if (names.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        Error("$.diagnostics.includeNames", "Expected true or false; names remain redacted.", "Erwartet wird true oder false; Namen bleiben redigiert.");
                }
                if (options.TryGetValue("includePosition", out var position))
                {
                    includePosition = position.ValueKind == JsonValueKind.True;
                    if (position.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                        Error("$.diagnostics.includePosition", "Expected true or false; the position is not recorded.", "Erwartet wird true oder false; die Position wird nicht aufgezeichnet.");
                }
            }
            if (fields.TryGetValue("thresholds", out var thresholds))
            {
                var values = Object(thresholds, "$.thresholds", ["fuelPercent", "wearPercent"]);
                CheckThresholds(values, "fuelPercent", WarningThresholds.FuelPercent);
                CheckThresholds(values, "wearPercent", WarningThresholds.WearPercent);
            }
            var serviceAnnouncements = new ServiceAnnouncementSettings();
            if (fields.TryGetValue("serviceAnnouncements", out var serviceValues))
            {
                var options = Object(serviceValues, "$.serviceAnnouncements", ["fuel", "rest"]);
                serviceAnnouncements = new(ServiceMode(options, "fuel"), ServiceMode(options, "rest"));
            }
            var hotkeys = fields.TryGetValue("hotkeys", out var hotkeyValues) ? ReadHotkeys(hotkeyValues) : HotkeyConfiguration.Defaults;
            return new(new(language, units) { Hotkeys = hotkeys, Diagnostics = new(includeNames, includePosition), NvdaPortablePath = nvdaPath, MapImportPath = mapImportPath, OpenWindowAtStart = openWindow, ServiceAnnouncements = serviceAnnouncements }, errors.AsReadOnly(), fatal);
        }

        // A value that cannot be understood must not start talking: that kind stays off.
        private ServiceAnnouncementMode ServiceMode(Dictionary<string, JsonElement> fields, string name)
        {
            if (!fields.TryGetValue(name, out var value)) return ServiceAnnouncementMode.Always;
            switch (Text(value))
            {
                case "always": return ServiceAnnouncementMode.Always;
                case "whenNeeded": return ServiceAnnouncementMode.WhenNeeded;
                case "off": return ServiceAnnouncementMode.Off;
                default:
                    Error("$.serviceAnnouncements." + name, "Expected 'always', 'whenNeeded' or 'off'; these announcements stay off.",
                        "Erwartet wird 'always', 'whenNeeded' oder 'off'; diese Ansagen bleiben aus.");
                    return ServiceAnnouncementMode.Off;
            }
        }

        private IReadOnlyList<HotkeyBinding> ReadHotkeys(JsonElement element)
        {
            var fields = Object(element, "$.hotkeys", HotkeyConfiguration.Definitions.Select(x => x.Id).ToArray(), true);
            var result = HotkeyConfiguration.Defaults.ToDictionary(x => x.Command);
            foreach (var definition in HotkeyConfiguration.Definitions)
            {
                if (!fields.TryGetValue(definition.Id, out var value)) continue;
                if (Text(value) is { } text && HotkeyChord.TryParse(text, out var chord))
                    result[definition.Command] = new(definition.Command, chord);
                else
                {
                    var failure = new HotkeyConfigurationException(HotkeyFailureKind.InvalidChord, definition.Id, Text(value) ?? "?");
                    Error("$.hotkeys." + definition.Id, failure.FormatMessage(OutputLanguage.English), failure.FormatMessage(OutputLanguage.German), true);
                }
            }
            foreach (var group in result.Values.GroupBy(x => x.Chord).Where(g => g.Count() > 1))
            {
                foreach (var binding in group)
                {
                    var id = HotkeyConfiguration.Definitions.Single(x => x.Command == binding.Command).Id;
                    Error("$.hotkeys." + id, $"Duplicate combination: {group.Key}.", $"Doppelte Kombination: {group.Key}.", true);
                }
            }
            return Array.AsReadOnly(HotkeyConfiguration.Definitions.Select(x => result[x.Command]).ToArray());
        }

        private Dictionary<string, JsonElement> Object(JsonElement element, string path, string[] allowed, bool isFatal = false)
        {
            var result = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            if (element.ValueKind != JsonValueKind.Object)
            {
                Error(path, "Expected a JSON object.", "Ein JSON-Objekt wird erwartet.", isFatal);
                return result;
            }
            foreach (var group in element.EnumerateObject().GroupBy(x => x.Name, StringComparer.Ordinal))
            {
                var field = path + "." + group.Key;
                var critical = isFatal || field is "$.schemaVersion" or "$.hotkeys" or "$.nvdaPortablePath";
                if (!allowed.Contains(group.Key, StringComparer.Ordinal))
                    Error(field, "Unknown field; ignored.", "Unbekanntes Feld; wird ignoriert.", isFatal);
                else if (group.Count() != 1)
                    Error(field, "Duplicate field; default used.", "Doppeltes Feld; Standard wird verwendet.", critical);
                else result.Add(group.Key, group.Single().Value);
            }
            return result;
        }

        private void CheckThresholds(Dictionary<string, JsonElement> fields, string name, IReadOnlyList<int> expected)
        {
            if (!fields.TryGetValue(name, out var value)) return;
            if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == expected.Count
                && value.EnumerateArray().Select((x, i) => x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var n) && n == expected[i]).All(x => x)) return;
            var text = "[" + string.Join(", ", expected) + "]";
            Error("$.thresholds." + name, $"Version 0.1 uses fixed percent thresholds {text}.", $"Version 0.1 verwendet feste Prozentschwellen {text}.");
        }

        private void Error(string field, string reason, string german, bool isFatal = false)
        {
            errors.Add(new(field, reason, lines.GetValueOrDefault(field, 1), german));
            fatal |= isFatal;
        }

        private static string? Text(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
