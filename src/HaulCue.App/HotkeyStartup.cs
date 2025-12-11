using System.Text;
using HaulCue.Core;

namespace HaulCue.App;

internal interface IHotkeyStartupInteraction
{
    bool IsEts2Foreground { get; }
    void ShowHotkeyError(string message, OutputLanguage language);
}

internal sealed class HotkeyStartup(
    string directory,
    IAnnouncementOutput output,
    IOutputGuard guard,
    IHotkeyStartupInteraction interaction,
    OutputLanguage language)
{
    private string PendingPath => Path.Combine(directory, "pending-hotkey-error.txt");

    public bool TryStart(Action<IReadOnlyList<HotkeyBinding>> register) =>
        TryStart(ConfigurationFile.Load(directory), register);

    public bool TryStart(LoadedConfiguration configuration, Action<IReadOnlyList<HotkeyBinding>> register,
        Action<Exception>? onSpeechFailure = null)
    {
        ArgumentNullException.ThrowIfNull(register);
        if (configuration.Result.Errors.Count > 0)
        {
            var heading = configuration.Result.IsFatal
                ? (language == OutputLanguage.English ? "Configuration error; startup stopped." : "Konfigurationsfehler; Start abgebrochen.")
                : (language == OutputLanguage.English ? "Invalid settings replaced with safe defaults. Original file unchanged." : "Ungültige Einstellungen durch sichere Standards ersetzt. Originaldatei unverändert.");
            var details = configuration.Result.Errors.Select(error => language == OutputLanguage.English
                ? $"File {configuration.Path}, field {error.Field}, line {error.LineNumber}: {error.Describe(language)}"
                : $"Datei {configuration.Path}, Feld {error.Field}, Zeile {error.LineNumber}: {error.Describe(language)}");
            Report(heading + Environment.NewLine + string.Join(Environment.NewLine, details), configuration.Result.IsFatal);
        }
        if (configuration.Result.IsFatal) return false;
        if (configuration.Created && guard.IsOutputAllowed)
        {
            var message = language == OutputLanguage.English
                ? $"Default configuration created: {configuration.Path}. Changes apply after restarting HaulCue."
                : $"Standardkonfiguration angelegt: {configuration.Path}. Änderungen gelten nach einem HaulCue-Neustart.";
            try
            {
                output.AnnounceAsync(new Announcement(MessagePriority.Manual, message)).AsTask().GetAwaiter().GetResult();
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                if (onSpeechFailure is not null) onSpeechFailure(exception);
                else Report(language == OutputLanguage.English ? "NVDA output failed; startup stopped." : "NVDA-Ausgabe fehlgeschlagen; Start abgebrochen.");
                return false;
            }
        }
        try
        {
            register(configuration.Result.Settings.Hotkeys);
        }
        catch (HotkeyConfigurationException exception)
        {
            Report(exception.FormatMessage(language));
            return false;
        }
        return true;
    }

    public void PresentPending()
    {
        if (!guard.IsOutputAllowed || interaction.IsEts2Foreground) return;
        try
        {
            if (File.Exists(PendingPath)) Present(File.ReadAllText(PendingPath));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A previously recorded error does not prevent a corrected configuration from starting.
        }
    }

    private void Report(string message, bool completeSpeech = true)
    {
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(PendingPath, message, Encoding.UTF8);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Reporting remains possible even if this bounded pending record cannot be saved.
        }
        Present(message, completeSpeech);
    }

    private void Present(string message, bool completeSpeech = false)
    {
        if (!guard.IsOutputAllowed) return;
        try
        {
            // Fatal startup errors must finish before Program disposes the queue. Critical uses
            // completion-tracked NVDA SSML with the existing 30-second watchdog and desktop guard.
            var speechLimit = completeSpeech ? 400 : 2048;
            var spoken = message.Length <= speechLimit ? message : message[..Math.Min(160, message.Length)]
                + (language == OutputLanguage.English ? $" Full error list: {PendingPath}." : $" Vollständige Fehlerliste: {PendingPath}.");
            output.AnnounceAsync(new Announcement(completeSpeech ? MessagePriority.Critical : MessagePriority.Manual, spoken))
                .AsTask().GetAwaiter().GetResult();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            // Speech can fail; a safe dialog or the pending record still provides the error.
        }
        if (!guard.IsOutputAllowed || interaction.IsEts2Foreground) return;
        interaction.ShowHotkeyError(message, language);
        if (message.Length > (completeSpeech ? 400 : 2048)) return;
        try { File.Delete(PendingPath); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
    }
}
