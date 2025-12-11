using HaulCue.Core;

namespace HaulCue.App;

internal sealed record ApplicationState(TelemetryStatus Telemetry, bool SpeechAvailable, ServiceMapState Map,
    bool MapImportRunning = false, bool Recording = false);

/// <summary>Everything the main window can ask the running application to do.</summary>
internal interface IMainWindowActions
{
    ApplicationState ReadState();
    void Query(HotkeyCommand command);
    void Run(TrayCommand command);
    void OpenGuide(string name);
    string ReadMessages();
    (long Version, string Text) LatestMessage();
    SettingsProblem? Save(EffectiveSettings settings);
}
