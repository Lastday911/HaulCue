using HaulCue.Core;

namespace HaulCue.App;

/// <summary>What works right now, each line next to the one action that belongs to it.</summary>
internal sealed class OverviewPage : TableLayoutPanel
{
    private readonly WindowText text;
    private readonly StatusLine game, nvda, map, recording;

    public OverviewPage(WindowText text, IMainWindowActions actions)
    {
        this.text = text;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // The first question is always whether the game is connected, so it gets the most room.
        game = new(text["Telemetrie", "Telemetry"], Command(text["Status &ansagen", "&Speak status"], TrayCommand.ConnectionStatus), headline: true);
        nvda = new("NVDA", Command(text["NVDA &testen", "&Test NVDA"], TrayCommand.TestNvda));
        map = new(text["Kartendaten", "Map data"], Command(text["&Karte importieren", "&Import map"], TrayCommand.ImportMap));
        recording = new(text["Diagnoseaufzeichnung", "Diagnostic recording"], Command(text["Aufzeichnung &starten", "Sta&rt recording"], TrayCommand.ToggleRecording));
        AddRow(Group(game), SizeType.AutoSize);
        AddRow(Group(nvda, map, recording), SizeType.AutoSize);

        AddRow(new Panel { Size = Size.Empty, Margin = Padding.Empty }, SizeType.Percent);
        AddRow(WindowParts.Note(text[
            "Das Schließen des Fensters beendet HaulCue nicht. Kürzel und Ansagen laufen im Infobereich weiter.",
            "Closing this window does not exit HaulCue. Shortcuts and announcements keep running."]), SizeType.AutoSize);
        AddRow(WindowParts.Row(
            Command(text["HaulCue &neu starten", "Restart &HaulCue"], TrayCommand.Restart),
            Command(text["HaulCue &beenden", "E&xit HaulCue"], TrayCommand.Exit)), SizeType.AutoSize);
        ShowState(new(TelemetryStatus.Disconnected, true, ServiceMapState.Loading));

        ActionButton Command(string caption, TrayCommand command)
        {
            var button = new ActionButton { Text = caption };
            button.Click += (_, _) => actions.Run(command);
            return button;
        }

        void AddRow(Control control, SizeType size)
        {
            RowStyles.Add(new RowStyle(size, 100));
            Controls.Add(control, 0, RowCount++);
        }

        static SurfacePanel Group(params StatusLine[] lines)
        {
            var surface = new SurfacePanel { ColumnCount = 3, RowCount = lines.Length, Margin = new Padding(0, 0, 0, 16) };
            surface.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            surface.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            surface.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            foreach (var line in lines)
            {
                surface.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                surface.Controls.Add(line.Badge);
                surface.Controls.Add(line.Text);
                surface.Controls.Add(line.Action);
            }
            return surface;
        }
    }

    public void ShowState(ApplicationState state)
    {
        var connected = text["Mit dem Spiel verbunden", "Connected to the game"];
        switch (state.Telemetry)
        {
            case TelemetryStatus.Live: game.Set(Mood.Good, text["Fahrdaten kommen an.", "Receiving driving data."], connected); break;
            case TelemetryStatus.Paused: game.Set(Mood.Good, text["Das Spiel ist pausiert.", "The game is paused."], connected); break;
            case TelemetryStatus.Stale: game.Set(Mood.Waiting, text["Das Spiel liefert gerade keine aktuellen Daten.", "The game is not sending current data."], text["Keine aktuellen Fahrdaten", "No current driving data"]); break;
            case TelemetryStatus.Incompatible: game.Set(Mood.Bad, text["Das Plugin im Spielordner passt nicht zu dieser HaulCue-Version. Siehe Hilfe, Installation.", "The plug-in in the game folder does not match this HaulCue version. See Help, installation."], text["Falsche Plugin-Version", "Wrong plug-in version"]); break;
            case TelemetryStatus.Failed: game.Set(Mood.Bad, text["Die Telemetrie konnte nicht gelesen werden.", "Telemetry could not be read."], text["Keine Verbindung zum Spiel", "No connection to the game"]); break;
            default: game.Set(Mood.Waiting, text["ETS2 starten und eine Fahrt laden.", "Start ETS2 and load a drive."], text["Wartet auf das Spiel", "Waiting for the game"]); break;
        }
        if (state.SpeechAvailable) nvda.Set(Mood.Good, text["Nimmt Ansagen an.", "Accepts announcements."]);
        else nvda.Set(Mood.Bad, text["Antwortet nicht. HaulCue spricht weiter, sobald es wieder geht.", "Does not answer. HaulCue speaks again as soon as NVDA does."]);
        if (state.MapImportRunning) map.Set(Mood.Waiting, text["Der Import läuft. Das dauert etwa eine Minute.", "The import is running. This takes about a minute."]);
        else switch (state.Map)
            {
                case ServiceMapState.Ready: map.Set(Mood.Good, text["Geladen.", "Loaded."]); break;
                case ServiceMapState.Loading: map.Set(Mood.Waiting, text["Werden geladen.", "Loading."]); break;
                case ServiceMapState.Outdated: map.Set(Mood.Attention, text["Gehören zu einer anderen Spielversion. Karte neu importieren.", "Made for another game version. Import the map again."]); break;
                case ServiceMapState.Invalid: map.Set(Mood.Bad, text["Beschädigt. Karte neu importieren.", "Damaged. Import the map again."]); break;
                default: map.Set(Mood.Attention, text["Fehlen. Nötig für Tankstellen, Schlafplätze und die nächste Straße.", "Missing. Needed for fuel stations, rest places and the nearest road."]); break;
            }
        map.Action.Enabled = !state.MapImportRunning || map.Action.Focused;
        if (state.Recording) recording.Set(Mood.Recording, text["Läuft. Endet spätestens nach zwei Stunden.", "Running. Ends after two hours at the latest."]);
        else recording.Set(Mood.Off, text["Aus. Nur für die Fehlersuche nötig, bleibt auf diesem Rechner.", "Off. Only needed for troubleshooting, stays on this computer."]);
        recording.Action.Text = state.Recording ? text["Aufzeichnung &stoppen", "Stop &recording"] : text["Aufzeichnung &starten", "Sta&rt recording"];
    }

    private sealed class StatusLine
    {
        private readonly string name;
        private readonly Caption title;
        private readonly Caption detail;

        public StatusLine(string name, ActionButton action, bool headline = false)
        {
            this.name = name;
            Action = action;
            action.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            action.Margin = new Padding(16, 12, 0, 12);
            action.MinimumSize = new Size(176, 0);
            var gap = headline ? 18 : 12;
            Badge = new StatusBadge { Anchor = AnchorStyles.None, Margin = new Padding(0, 0, headline ? 16 : 14, 0), Size = headline ? new Size(44, 44) : new Size(24, 24) };
            title = new Caption { Text = name, Font = headline ? WindowTheme.Headline : WindowTheme.Strong, Margin = new Padding(0, 0, 0, headline ? 3 : 1) };
            detail = new Caption { ForeColor = WindowTheme.Muted };
            var caption = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, gap, 0, gap) };
            caption.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            caption.Controls.Add(title);
            caption.Controls.Add(detail);
            Text = caption;
        }

        public StatusBadge Badge { get; }
        public Control Text { get; }
        public ActionButton Action { get; }

        public void Set(Mood mood, string value, string? headline = null)
        {
            Badge.Mood = mood;
            if (headline is not null && title.Text != headline) title.Text = headline;
            if (detail.Text != value) detail.Text = value;
            // Tabbing through the buttons is enough to hear every state.
            var spoken = name + ": " + (headline is null ? "" : headline + ". ") + value;
            if (Action.AccessibleDescription != spoken) Action.AccessibleDescription = spoken;
        }
    }
}
