using HaulCue.Core;

namespace HaulCue.App;

internal enum TrayCommand { ConnectionStatus, TestNvda, OpenConfiguration, OpenLogs, ToggleRecording, About, Restart, Exit, ShowMessages, OpenWindow, OpenSettings, OpenRecordings, ImportMap }

internal sealed class ApplicationTray : IDisposable
{
    private readonly ContextMenuStrip menu;
    private readonly NotifyIcon icon;

    public ApplicationTray(OutputLanguage language, IOutputGuard guard, Action<TrayCommand> dispatch,
        Func<TelemetryStatus>? status = null, Func<bool>? recording = null)
    {
        menu = CreateMenu(language, dispatch, () => guard.IsOutputAllowed);
        menu.Opening += (_, e) =>
        {
            e.Cancel = !guard.IsOutputAllowed;
            if (!e.Cancel) RefreshMenu(menu, language, status?.Invoke() ?? TelemetryStatus.Disconnected, recording?.Invoke() ?? false);
        };
        icon = new NotifyIcon { Text = "HaulCue", Icon = ApplicationIcon.Value, ContextMenuStrip = menu, Visible = true };
        icon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && guard.IsOutputAllowed) dispatch(TrayCommand.OpenWindow);
        };
    }

    public static ContextMenuStrip CreateMenu(OutputLanguage language, Action<TrayCommand> dispatch, Func<bool>? canDispatch = null)
    {
        var menu = new ContextMenuStrip { AccessibleName = "HaulCue", RenderMode = ToolStripRenderMode.System };
        var english = language == OutputLanguage.English;
        bool closing = false;
        Add(TrayCommand.OpenWindow, english ? "&Open HaulCue" : "&HaulCue öffnen");
        menu.Items[0].Font = new Font(menu.Font, FontStyle.Bold); // What a click on the icon does.
        Add(TrayCommand.OpenSettings, english ? "S&ettings" : "&Einstellungen");
        menu.Items.Add(new ToolStripSeparator());
        Add(TrayCommand.ConnectionStatus, StatusText(language, TelemetryStatus.Disconnected));
        Add(TrayCommand.TestNvda, english ? "&Test NVDA" : "NVDA &testen");
        Add(TrayCommand.ShowMessages, english ? "Show &messages" : "&Meldungen anzeigen");
        Add(TrayCommand.OpenConfiguration, english ? "Open &configuration file" : "&Konfigurationsdatei öffnen");
        Add(TrayCommand.OpenLogs, english ? "Open &log folder" : "&Logordner öffnen");
        Add(TrayCommand.ToggleRecording, english ? "&Start diagnostic recording" : "&Diagnoseaufzeichnung starten");
        Add(TrayCommand.About, english ? "&About HaulCue" : "&Über HaulCue");
        menu.Items.Add(new ToolStripSeparator());
        Add(TrayCommand.Restart, english ? "&Restart HaulCue" : "HaulCue &neu starten");
        Add(TrayCommand.Exit, english ? "E&xit" : "&Beenden");
        return menu;

        void Add(TrayCommand command, string text)
        {
            var item = new ToolStripMenuItem(text) { Tag = command, AccessibleName = text.Replace("&", "", StringComparison.Ordinal) };
            item.Click += (_, _) =>
            {
                if (closing || canDispatch?.Invoke() == false) return;
                closing = command is TrayCommand.Restart or TrayCommand.Exit;
                dispatch(command);
            };
            menu.Items.Add(item);
        }
    }

    public static void RefreshMenu(ContextMenuStrip menu, OutputLanguage language, TelemetryStatus status, bool recording)
    {
        foreach (var item in menu.Items.OfType<ToolStripMenuItem>())
        {
            if (item.Tag is TrayCommand.ConnectionStatus) item.Text = StatusText(language, status);
            if (item.Tag is TrayCommand.ToggleRecording)
                item.Text = language == OutputLanguage.English
                    ? recording ? "&Stop diagnostic recording" : "&Start diagnostic recording"
                    : recording ? "&Diagnoseaufzeichnung stoppen" : "&Diagnoseaufzeichnung starten";
            item.AccessibleName = (item.Text ?? "").Replace("&", "", StringComparison.Ordinal);
        }
    }

    public static string StatusText(OutputLanguage language, TelemetryStatus status)
    {
        var english = language == OutputLanguage.English;
        var value = status switch
        {
            TelemetryStatus.Live => english ? "Connected" : "Verbunden",
            TelemetryStatus.Paused => english ? "Game paused" : "Spiel pausiert",
            TelemetryStatus.Stale => english ? "Telemetry unavailable" : "Telemetrie nicht verfügbar",
            TelemetryStatus.Incompatible => english ? "Incompatible plugin" : "Inkompatibles Plugin",
            TelemetryStatus.Failed => english ? "Telemetry error" : "Telemetriefehler",
            _ => english ? "Waiting for telemetry" : "Warten auf Telemetrie",
        };
        return (english ? "Connection status: " : "Verbindungsstatus: ") + value;
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        menu.Dispose();
    }
}
