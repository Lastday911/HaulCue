using HaulCue.Core;

namespace HaulCue.App;

/// <summary>
/// Keeps the reason for a failed start for the repair window instead of showing it in a dialog first.
/// Problems that do not prevent the start still appear at once.
/// </summary>
internal sealed class StartupProblemNotice(INvdaStartupInteraction nvda, IHotkeyStartupInteraction hotkeys)
    : INvdaStartupInteraction, IHotkeyStartupInteraction
{
    public string? Message { get; private set; }

    /// <summary>Set once a configuration or hotkey problem is known to prevent the start.</summary>
    public bool StartIsPrevented { get; set; }

    public bool IsEts2Foreground => nvda.IsEts2Foreground;

    // Every NVDA failure during startup prevents the start.
    public void ShowNvdaUnavailable(NvdaStartupErrorText text) => Message = text.Message;

    public void ShowHotkeyError(string message, OutputLanguage language)
    {
        if (StartIsPrevented) Message = message;
        else hotkeys.ShowHotkeyError(message, language);
    }
}
