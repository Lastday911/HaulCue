using System.Text;
using HaulCue.Core;

namespace HaulCue.App;

internal enum SettingsField { File, NvdaPath, Hotkey }

internal sealed record SettingsProblem(SettingsField Field, string Message, HotkeyCommand? Command = null);

/// <summary>
/// Writes the settings window's choices to config.json. It refuses values that
/// would keep HaulCue from starting, and never replaces a file that somebody
/// else changed since it was read. The previous file stays as config.json.bak.
/// </summary>
internal sealed class SettingsStore
{
    private readonly string path;
    private readonly OutputLanguage language;
    private readonly Func<HotkeyChord, bool> isHotkeyFree;
    private readonly Func<string, bool> isNvdaCopyPresent;
    private readonly HashSet<HotkeyChord> ownChords;
    private byte[]? expected;

    /// <param name="ownChords">Combinations this process holds itself; Windows reports those as taken.</param>
    public SettingsStore(string path, OutputLanguage language, IEnumerable<HotkeyChord> ownChords,
        Func<HotkeyChord, bool> isHotkeyFree, Func<string, bool> isNvdaCopyPresent)
    {
        this.path = path;
        this.language = language;
        this.isHotkeyFree = isHotkeyFree;
        this.isNvdaCopyPresent = isNvdaCopyPresent;
        this.ownChords = [.. ownChords];
        try { expected = ReadCurrent(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { expected = null; }
    }

    public SettingsProblem? Save(EffectiveSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (FindProblem(settings) is { } problem) return problem;
        try
        {
            if (File.Exists(path + ".migration-original"))
                return FileProblem("Eine unterbrochene Umstellung der Konfiguration liegt noch im Datenordner. Zuerst config.json.migration-original sichern und verschieben.",
                    "An interrupted configuration migration is still in the data folder. Back up and move config.json.migration-original first.");
            var current = ReadCurrent();
            if (!Same(current, expected))
                return FileProblem("Die Konfigurationsdatei wurde außerhalb dieses Fensters geändert. HaulCue neu starten, um den neuen Stand zu laden. Es wurde nichts überschrieben.",
                    "The configuration file was changed outside this window. Restart HaulCue to load it. Nothing was overwritten.");
            var bytes = Encoding.UTF8.GetBytes(ConfigurationParser.Write(settings));
            Replace(bytes);
            expected = bytes;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return FileProblem("Die Konfigurationsdatei konnte nicht geschrieben werden. Prüfen Sie die Zugriffsrechte auf " + path + ".",
                "The configuration file could not be written. Check the access permissions of " + path + ".");
        }
    }

    private SettingsProblem? FindProblem(EffectiveSettings settings)
    {
        foreach (var binding in settings.Hotkeys)
        {
            var definition = HotkeyConfiguration.Definitions.Single(x => x.Command == binding.Command);
            if (!binding.Chord.IsValid) return Hotkey(HotkeyFailureKind.InvalidChord, null);
            if (settings.Hotkeys.FirstOrDefault(x => x.Command != binding.Command && x.Chord == binding.Chord) is { } other)
                return Hotkey(HotkeyFailureKind.Duplicate, HotkeyConfiguration.Definitions.Single(x => x.Command == other.Command).Id);

            SettingsProblem Hotkey(HotkeyFailureKind kind, string? conflict) => new(SettingsField.Hotkey,
                new HotkeyConfigurationException(kind, definition.Id, binding.Chord.Describe(language), conflict).FormatMessage(language), binding.Command);
        }
        foreach (var binding in settings.Hotkeys)
        {
            if (ownChords.Contains(binding.Chord) || isHotkeyFree(binding.Chord)) continue;
            var name = HotkeyConfiguration.Definitions.Single(x => x.Command == binding.Command).Name(language);
            var chord = binding.Chord.Describe(language);
            return new(SettingsField.Hotkey, language == OutputLanguage.English
                ? $"{name}: {chord} is already used by Windows or another program. Choose another combination."
                : $"{name}: {chord} ist bereits von Windows oder einem anderen Programm belegt. Eine andere Kombination wählen.", binding.Command);
        }
        if (!isNvdaCopyPresent(settings.NvdaPortablePath))
            return new(SettingsField.NvdaPath, language == OutputLanguage.English
                ? "There is no portable NVDA copy with the HaulCue add-on at this path. HaulCue could not start with it. Choose the nvda.exe of the prepared copy."
                : "Unter diesem Pfad liegt keine portable NVDA-Kopie mit der HaulCue-Erweiterung. HaulCue könnte damit nicht starten. Die nvda.exe der vorbereiteten Kopie wählen.");
        return null;
    }

    private SettingsProblem FileProblem(string german, string english) =>
        new(SettingsField.File, language == OutputLanguage.English ? english : german);

    private byte[]? ReadCurrent() => File.Exists(path) ? File.ReadAllBytes(path) : null;

    private static bool Same(byte[]? left, byte[]? right) =>
        left is null ? right is null : right is not null && left.AsSpan().SequenceEqual(right);

    private void Replace(byte[] bytes)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, path + ".bak", ignoreMetadataErrors: true);
            else File.Move(temporary, path);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}
