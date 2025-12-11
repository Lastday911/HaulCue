using HaulCue.Core;
using Xunit;

namespace HaulCue.App.Tests;

public sealed class StartupProblemNoticeTests
{
    [Fact]
    public void Problems_that_prevent_the_start_are_kept_for_the_repair_window()
    {
        var dialogs = new Dialogs();
        var notice = new StartupProblemNotice(dialogs, dialogs);

        notice.ShowNvdaUnavailable(new("title", "copy missing"));
        Assert.Equal("copy missing", notice.Message);

        notice.StartIsPrevented = true;
        notice.ShowHotkeyError("hotkey taken", OutputLanguage.English);
        Assert.Equal("hotkey taken", notice.Message);
        Assert.Empty(dialogs.Shown);
    }

    [Fact]
    public void A_replaced_setting_that_does_not_prevent_the_start_is_shown_at_once()
    {
        var dialogs = new Dialogs();
        var notice = new StartupProblemNotice(dialogs, dialogs);

        notice.ShowHotkeyError("unit replaced", OutputLanguage.English);

        Assert.Equal(["unit replaced"], dialogs.Shown);
        Assert.Null(notice.Message);
    }

    private sealed class Dialogs : INvdaStartupInteraction, IHotkeyStartupInteraction
    {
        public List<string> Shown { get; } = [];
        public bool IsEts2Foreground => false;
        public void ShowNvdaUnavailable(NvdaStartupErrorText text) => Shown.Add(text.Message);
        public void ShowHotkeyError(string message, OutputLanguage language) => Shown.Add(message);
    }
}
