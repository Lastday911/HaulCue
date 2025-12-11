using HaulCue.Core;

namespace HaulCue.App;

/// <summary>Every hotkey query as a button, with the answer readable below.</summary>
internal sealed class QueriesPage : TableLayoutPanel
{
    private const int Columns = 3;
    private readonly ReadingBox answer;
    private readonly IMainWindowActions actions;
    private long shownVersion = -1;

    public QueriesPage(WindowText text, IMainWindowActions actions, IReadOnlyList<HotkeyBinding> hotkeys)
    {
        this.actions = actions;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        // Twelve times the same three keys is noise: say them once and show only the key that differs.
        var shared = hotkeys.CountBy(x => x.Chord.Modifiers).MaxBy(x => x.Value).Key;
        var prefix = (hotkeys.First(x => x.Chord.Modifiers == shared).Chord with { VirtualKey = 'A' }).Describe(text.Language)[..^2];
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(WindowParts.Note(text[$"Klicken oder {prefix.Replace("+", " + ")} und die gezeigte Taste drücken.", $"Click, or press {prefix.Replace("+", " + ")} and the key shown."]));
        Controls[0].Margin = new Padding(0, 0, 0, 14);
        AddGroup(text["Überblick", "At a glance"], HotkeyCommand.Speed, HotkeyCommand.ShortStatus, HotkeyCommand.FullStatus);
        AddGroup(text["Strecke", "Route"], HotkeyCommand.Navigation, HotkeyCommand.ServicesAhead, HotkeyCommand.NearestRoad);
        AddGroup(text["LKW", "Truck"], HotkeyCommand.Fuel, HotkeyCommand.Damage, HotkeyCommand.Vehicle);
        AddGroup(text["Auftrag und Kilometer", "Job and distance"], HotkeyCommand.Job, HotkeyCommand.Trailers, HotkeyCommand.Distance);

        // The button shares the line with the heading, so it stays in view in the smallest window.
        var stop = new ActionButton { Text = text["S&prache stoppen", "Sto&p speech"], Symbol = "speaker-slash", Margin = new Padding(0, 0, 0, 8), Anchor = AnchorStyles.Right };
        stop.Click += (_, _) => actions.Query(HotkeyCommand.StopSpeech);
        var last = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Dock = DockStyle.Fill, Margin = Padding.Empty };
        last.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        last.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        last.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        last.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        last.Controls.Add(new Caption { Text = text["Letzte Meldung", "Last message"], Font = WindowTheme.Section, Anchor = AnchorStyles.Left });
        last.Controls.Add(stop);
        answer = new ReadingBox { AccessibleName = text["Letzte Meldung", "Last message"], Hint = text["Noch keine Meldung. Eine Abfrage anklicken.", "No message yet. Click a query."] };
        var frame = new FieldFrame(answer) { Dock = DockStyle.Fill, Margin = Padding.Empty };
        last.Controls.Add(frame);
        last.SetColumnSpan(frame, 2);
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(last);

        void AddGroup(string title, params HotkeyCommand[] commands)
        {
            var section = new SectionPanel(title) { Margin = new Padding(0, 0, 0, 14) };
            var buttons = new List<Control>();
            foreach (var command in commands)
            {
                var chord = hotkeys.Single(x => x.Command == command).Chord;
                var usual = chord.Modifiers == shared;
                var button = new ActionButton
                {
                    Text = HotkeyConfiguration.Definitions.Single(x => x.Command == command).Name(text.Language),
                    KeyText = usual ? (chord with { Modifiers = 0 }).ToString() : "",
                    Detail = usual ? "" : chord.Describe(text.Language).Replace("Windows", "Win", StringComparison.Ordinal),
                    Symbol = SymbolFor(command),
                    AccessibleDescription = chord.Describe(text.Language),
                    UseMnemonic = false,
                    Tag = command,
                };
                button.Click += (_, _) => actions.Query(command);
                buttons.Add(button);
            }
            section.Controls.Add(WindowParts.Grid(Columns, [.. buttons]));
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(section);
        }
    }

    private static string SymbolFor(HotkeyCommand command) => command switch
    {
        HotkeyCommand.Speed => "gauge",
        HotkeyCommand.ShortStatus => "info",
        HotkeyCommand.FullStatus => "list-checks",
        HotkeyCommand.Navigation => "navigation-arrow",
        HotkeyCommand.ServicesAhead => "bed",
        HotkeyCommand.NearestRoad => "road-horizon",
        HotkeyCommand.Fuel => "gas-pump",
        HotkeyCommand.Damage => "wrench",
        HotkeyCommand.Vehicle => "headlights",
        HotkeyCommand.Job => "clipboard-text",
        HotkeyCommand.Trailers => "truck",
        HotkeyCommand.Distance => "path",
        _ => throw new ArgumentOutOfRangeException(nameof(command)),
    };

    public void RefreshAnswer()
    {
        var latest = actions.LatestMessage();
        // Never move the text under somebody who is reading it; a cleared history always clears it.
        if (latest.Version == shownVersion || (answer.Focused && latest.Text.Length > 0)) return;
        shownVersion = latest.Version;
        answer.Text = latest.Text;
        answer.Select(0, 0);
    }
}
