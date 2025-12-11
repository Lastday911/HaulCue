using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using HaulCue.Core;

namespace HaulCue.App;

internal sealed record LoadedConfiguration(string Path, ConfigurationResult Result, bool Created = false);

internal static class ConfigurationFile
{
    internal const int MaximumBytes = 1024 * 1024;

    public static LoadedConfiguration Load(string directory)
    {
        var path = Path.Combine(directory, "config.json");
        try
        {
            if (File.Exists(path + ".migration-original"))
                return Failure(path, "Interrupted migration. Preserve both files and recover config.json.migration-original before restarting.",
                    "Unterbrochene Migration. Beide Dateien sichern und config.json.migration-original vor dem Neustart wiederherstellen.", true);
            if (!File.Exists(path))
            {
                Directory.CreateDirectory(directory);
                FileStream? created = null;
                try
                {
                    // Never replace a file created by the user or another process during startup.
                    created = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                }
                catch (IOException) when (File.Exists(path))
                {
                    // Only an OPEN collision may fall back to reading an existing file.
                }
                if (created is not null)
                {
                    using var ownedFile = created;
                    var bytes = Encoding.UTF8.GetBytes(ConfigurationParser.DefaultJson);
                    ownedFile.Write(bytes);
                    ownedFile.Flush(flushToDisk: true);
                    return new(path, ConfigurationParser.Parse(ConfigurationParser.DefaultJson), true);
                }
            }
            byte[] data;
            using (var stream = File.OpenRead(path))
            {
                if (stream.Length > MaximumBytes)
                    return Failure(path, "Configuration exceeds 1 MB; defaults used.", "Konfiguration überschreitet 1 MB; Standards werden verwendet.");
                data = new byte[checked((int)stream.Length)];
                stream.ReadExactly(data);
            }
            var json = new UTF8Encoding(false, true).GetString(data);
            if (json.StartsWith('\uFEFF')) json = json[1..];
            var result = ConfigurationParser.Parse(json);
            if (result.Errors.Count == 0 && !result.IsFatal)
            {
                var root = JsonNode.Parse(json)!.AsObject();
                if (!root.ContainsKey("schemaVersion"))
                {
                    root["schemaVersion"] = 1;
                    var migrated = root.ToJsonString(ConfigurationParser.WriteOptions) + Environment.NewLine;
                    var validated = ConfigurationParser.Parse(migrated);
                    if (validated.Errors.Count == 0 && !validated.IsFatal)
                        ConfigurationMigration.Commit(path, data, migrated);
                }
            }
            return new(path, result);
        }
        catch (DecoderFallbackException)
        {
            return Failure(path, "Invalid UTF-8; defaults used.", "Ungültiges UTF-8; Standards werden verwendet.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Failure(path, "Configuration could not be read or created. Check access permissions.",
                "Konfiguration konnte nicht gelesen oder angelegt werden. Prüfen Sie die Zugriffsrechte.", true);
        }
    }

    private static LoadedConfiguration Failure(string path, string english, string german, bool fatal = false) =>
        new(path, new(new(ConfiguredLanguage.Auto, UnitSystem.Metric), [new("$", english, 1, german)], fatal));
}
