namespace HaulCue.App;

internal sealed class HelpPage : TableLayoutPanel
{
    public HelpPage(WindowText text, IMainWindowActions actions)
    {
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Add(text["Anleitungen", "Guides"], WindowParts.Grid(2,
            Guide(text["&Tastenkürzel und Ansagen", "&Shortcuts and announcements"], text["Was jede Abfrage sagt", "What each query says"], "hotkeys", "keyboard"),
            Guide(text["&Installation", "&Installation"], text["HaulCue und das Plugin im Spiel einrichten", "Set up HaulCue and the game plug-in"], "installation", "download-simple"),
            Guide(text["&Konfiguration", "&Configuration"], text["Alle Einstellungen im Detail", "Every setting in detail"], "configuration", "sliders-horizontal"),
            Guide(text["&Diagnose", "&Diagnostics"], text["Wenn etwas nicht funktioniert", "When something does not work"], "diagnostics", "first-aid-kit")));
        Add(text["Dateien auf diesem Rechner", "Files on this computer"], WindowParts.Grid(3,
            Command(text["&Aufzeichnungen öffnen", "Open &recordings"], TrayCommand.OpenRecordings, "folder-open"),
            Command(text["&Logordner öffnen", "Open &log folder"], TrayCommand.OpenLogs, "folder-open"),
            Command(text["Kon&figurationsdatei öffnen", "Open configuration &file"], TrayCommand.OpenConfiguration, "file-text")));

        // The commit is only needed for error reports; its first characters identify it.
        var version = BuildIdentity.Version.Split('+', 2);
        var about = new ReadingBox { AccessibleName = text["Über HaulCue", "About HaulCue"] };
        about.Text = "HaulCue " + version[0] + (version.Length > 1 ? text[", Quellstand ", ", source "] + version[1][..Math.Min(10, version[1].Length)] : "") + Environment.NewLine + text[
            "Unsignierte Vorabversion. Unabhängig von SCS Software.\r\nAlle Daten bleiben auf diesem Rechner; es gibt keine automatischen Uploads.",
            "Unsigned pre-release build. Independent of SCS Software.\r\nAll data stays on this computer; there are no automatic uploads."];
        Add(text["Über HaulCue", "About HaulCue"], new FieldFrame(about) { Dock = DockStyle.Top, Height = 78, Margin = Padding.Empty });
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        void Add(string title, Control content)
        {
            var section = new SectionPanel(title);
            section.Controls.Add(content);
            RowStyles.Add(new RowStyle(SizeType.AutoSize));
            Controls.Add(section);
        }

        ActionButton Guide(string caption, string detail, string name, string symbol)
        {
            var button = new ActionButton { Text = caption, Detail = detail, Symbol = symbol };
            button.Click += (_, _) => actions.OpenGuide(name);
            return button;
        }

        ActionButton Command(string caption, TrayCommand command, string symbol)
        {
            var button = new ActionButton { Text = caption, Symbol = symbol };
            button.Click += (_, _) => actions.Run(command);
            return button;
        }
    }
}
