using HaulCue.Core;
using System.Windows.Forms;

namespace HaulCue.App.Tests;

[Collection(DesktopFocusCollection.Name)]
public sealed class ApplicationTrayTests
{
    [Fact]
    public void Visible_menu_is_closed_before_the_selected_action_runs()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                bool? visibleAtDispatch = null;
                ContextMenuStrip? current = null;
                using var menu = ApplicationTray.CreateMenu(OutputLanguage.German, _ => visibleAtDispatch = current!.Visible);
                current = menu;
                menu.Show(new System.Drawing.Point(0, 0));
                Assert.Single(menu.Items.OfType<ToolStripMenuItem>(), i => i.Tag is TrayCommand.TestNvda).PerformClick();
                var timeout = System.Diagnostics.Stopwatch.StartNew();
                while (visibleAtDispatch is null && timeout.Elapsed < TimeSpan.FromSeconds(2))
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                Assert.Equal(false, visibleAtDispatch);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(5)));
        if (failure is not null) throw failure;
    }

    [Fact]
    public void Refresh_changes_accessible_state_without_dispatching_or_selecting_any_command()
    {
        var selected = new List<TrayCommand>();
        using var menu = ApplicationTray.CreateMenu(OutputLanguage.German, selected.Add);
        ApplicationTray.RefreshMenu(menu, OutputLanguage.German, TelemetryStatus.Paused, true);
        Assert.Contains(menu.Items.OfType<ToolStripMenuItem>(), i => i.AccessibleName == "Verbindungsstatus: Spiel pausiert");
        Assert.Contains(menu.Items.OfType<ToolStripMenuItem>(), i => i.AccessibleName == "Diagnoseaufzeichnung stoppen");
        Assert.Empty(selected);
        Assert.All(menu.Items.OfType<ToolStripMenuItem>(), i => Assert.False(i.Selected));
    }

    [Theory]
    [InlineData(OutputLanguage.German, "NVDA testen", "Über HaulCue", "Diagnoseaufzeichnung starten")]
    [InlineData(OutputLanguage.English, "Test NVDA", "About HaulCue", "Start diagnostic recording")]
    public void Full_menu_exposes_test_about_and_recording_commands(OutputLanguage language, string test, string about, string recording)
    {
        var selected = new List<TrayCommand>();
        using var menu = ApplicationTray.CreateMenu(language, selected.Add);
        foreach (var name in new[] { test, about, recording })
            Assert.Single(menu.Items.OfType<ToolStripMenuItem>(), item => item.AccessibleName == name).PerformClick();
        Assert.Equal([TrayCommand.TestNvda, TrayCommand.About, TrayCommand.ToggleRecording], selected);
    }

    [Fact]
    public void Locked_desktop_blocks_actions_without_consuming_the_later_user_restart()
    {
        var allowed = false;
        var selected = new List<TrayCommand>();
        using var menu = ApplicationTray.CreateMenu(OutputLanguage.English, selected.Add, () => allowed);
        var restart = Assert.Single(menu.Items.OfType<ToolStripMenuItem>(), i => i.AccessibleName == "Restart HaulCue");
        restart.PerformClick();
        Assert.Empty(selected);
        allowed = true;
        restart.PerformClick();
        Assert.Equal([TrayCommand.Restart], selected);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "Konfigurationsdatei öffnen", "HaulCue neu starten")]
    [InlineData(OutputLanguage.English, "Open configuration file", "Restart HaulCue")]
    public void Tray_commands_have_accessible_names_and_restart_is_requested_only_once(OutputLanguage language, string config, string restart)
    {
        var selected = new List<TrayCommand>();
        using var menu = ApplicationTray.CreateMenu(language, selected.Add);
        var items = menu.Items.OfType<ToolStripMenuItem>().ToArray();
        Assert.Contains(items, item => item.AccessibleName == config);
        var restartItem = Assert.Single(items, item => item.AccessibleName == restart);
        Assert.All(items, item => Assert.False(string.IsNullOrWhiteSpace(item.AccessibleName)));
        restartItem.PerformClick();
        restartItem.PerformClick();
        Assert.Equal([TrayCommand.Restart], selected);
    }

    [Theory]
    [InlineData(OutputLanguage.German, "HaulCue öffnen", "Einstellungen")]
    [InlineData(OutputLanguage.English, "Open HaulCue", "Settings")]
    public void Window_and_settings_come_first_and_access_keys_are_unique(OutputLanguage language, string open, string settings)
    {
        var selected = new List<TrayCommand>();
        using var menu = ApplicationTray.CreateMenu(language, selected.Add);
        var items = menu.Items.OfType<ToolStripMenuItem>().ToArray();
        Assert.Equal([open, settings], items.Take(2).Select(x => x.AccessibleName));
        items[0].PerformClick();
        items[1].PerformClick();
        Assert.Equal([TrayCommand.OpenWindow, TrayCommand.OpenSettings], selected);
        var keys = items.Where(x => x.Text!.Contains('&')).Select(x => char.ToUpperInvariant(x.Text![x.Text!.IndexOf('&') + 1])).ToArray();
        Assert.Equal(keys.Length, keys.Distinct().Count());
    }
}
