using System.ComponentModel;
using System.Diagnostics;
using HaulCue.Core;

namespace HaulCue.App;

/// <summary>Connects the window to the running application; every member is called on the window's thread.</summary>
internal sealed class MainWindowActions : IMainWindowActions
{
    public required Func<ApplicationState> State { get; init; }
    public required Action<HotkeyCommand> Queries { get; init; }
    public required Action<TrayCommand> Commands { get; init; }
    public required MessageHistory History { get; init; }
    public required SettingsStore Settings { get; init; }
    public required OutputLanguage Language { get; init; }

    public ApplicationState ReadState() => State();
    public void Query(HotkeyCommand command) => Queries(command);
    public void Run(TrayCommand command) => Commands(command);
    public string ReadMessages() => History.Read();
    public (long Version, string Text) LatestMessage() => History.Latest();
    public SettingsProblem? Save(EffectiveSettings settings) => Settings.Save(settings);

    public void OpenGuide(string name)
    {
        var suffix = Language == OutputLanguage.English ? ".en.md" : ".de.md";
        var path = Path.Combine(AppContext.BaseDirectory, "docs", name + suffix);
        try
        {
            // Windows has no default program for .md files; Notepad is always there and accessible.
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe")) { UseShellExecute = false };
            start.ArgumentList.Add(path);
            using var viewer = File.Exists(path) ? Process.Start(start) : throw new FileNotFoundException(null, path);
        }
        catch (Exception error) when (error is Win32Exception or IOException)
        {
            MessageBox.Show(Language == OutputLanguage.English
                ? "The guide could not be opened: " + path : "Die Anleitung konnte nicht geöffnet werden: " + path,
                "HaulCue", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
