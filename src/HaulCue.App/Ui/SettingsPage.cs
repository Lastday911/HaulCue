using HaulCue.Core;

namespace HaulCue.App;

/// <summary>All settings on one page, edited as a draft and written only by the save buttons.</summary>
internal sealed class SettingsPage : TableLayoutPanel
{
    private readonly Panel scroll;
    private bool following;
    private readonly WindowText text;
    private readonly IMainWindowActions actions;
    private readonly bool repair;
    private readonly SelectBox language;
    private readonly SelectBox units;
    private readonly CheckBox openWindow;
    private readonly SelectBox fuel;
    private readonly SelectBox rest;
    private readonly ShortcutList hotkeys;
    private readonly (KeyToggle Box, uint Modifier)[] modifiers;
    private readonly SelectBox key;
    private readonly Caption editorTitle;
    private readonly Caption hotkeyNote;
    private readonly TextBox nvdaPath;
    private readonly TextBox mapImportPath;
    private readonly CheckBox includeNames;
    private readonly CheckBox includePosition;
    private readonly Label status;
    private readonly Label? warning;
    private readonly Dictionary<HotkeyCommand, HotkeyChord> chords = [];
    private EffectiveSettings saved;
    private bool loading;
    private bool savedSinceStart;

    public SettingsPage(WindowText text, IMainWindowActions actions, EffectiveSettings settings, string? notice, bool repair)
    {
        this.text = text;
        this.actions = actions;
        this.repair = repair;
        saved = settings;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (notice is not null) RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));

        // Added bottom up: docked controls stack in reverse order.
        scroll = new Panel { AutoScroll = true, Dock = DockStyle.Fill, Margin = Padding.Empty };
        var body = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Padding = new Padding(0, 0, 18, 0) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        scroll.Controls.Add(body);

        if (notice is not null)
        {
            warning = new Caption { Text = notice, Margin = new Padding(0, 14, 0, 14) };
            var surface = new SurfacePanel { ColumnCount = 2, Margin = new Padding(0, 0, 0, 16) };
            surface.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            surface.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            surface.Controls.Add(new StatusBadge { Mood = Mood.Bad, Size = new Size(24, 24), Margin = new Padding(0, 14, 14, 0) });
            surface.Controls.Add(warning);
            // Above the scrolling part: the reason stays readable while the setting is corrected.
            Controls.Add(surface);
        }
        Controls.Add(scroll);

        language = Choice(text["Wie Windows", "Same as Windows"], "Deutsch", "English");
        units = Choice(text["Metrisch: Kilometer, Liter", "Metric: kilometres, litres"], text["Imperial: Meilen, US-Gallonen", "Imperial: miles, US gallons"]);
        openWindow = Check(text["Dieses &Fenster beim Start öffnen", "Op&en this window at startup"]);
        var general = Section(text["Allgemein", "General"], "sliders-horizontal");
        general.Controls.Add(Rows(
            Field(text["Spr&ache", "Lan&guage"], language), Field(text["&Einheiten", "&Units"], units), openWindow));

        string[] modes = [text["Immer", "Always"], text["Nur bei Bedarf", "Only when needed"], text["Aus", "Off"]];
        fuel = Choice(modes);
        rest = Choice(modes);
        var announcements = Section(text["Automatische Ansagen", "Automatic announcements"], "megaphone");
        announcements.Controls.Add(Rows(
            Field(text["&Tankstellen voraus", "&Fuel stations ahead"], fuel, text["Bei Bedarf: Tank bei höchstens 25 Prozent.", "When needed: tank at 25 percent or less."]),
            Field(text["S&chlafplätze voraus", "&Rest places ahead"], rest, text["Bei Bedarf: Pause in höchstens 120 Spielminuten fällig.", "When needed: rest due within 120 game minutes."])));
        announcements.Controls.Add(Below(text[
            $"Warnungen kommen fest bei {string.Join(", ", WarningThresholds.FuelPercent)} Prozent Kraftstoff und {string.Join(", ", WarningThresholds.WearPercent)} Prozent Schaden.",
            $"Warnings are fixed at {string.Join(", ", WarningThresholds.FuelPercent)} percent fuel and {string.Join(", ", WarningThresholds.WearPercent)} percent damage."]));

        hotkeys = new ShortcutList { Dock = DockStyle.Top, Margin = new Padding(0, 6, 0, 6), AccessibleName = text["Tastenkürzel", "Shortcuts"] };
        hotkeys.Columns.Add(text["Abfrage", "Query"]);
        hotkeys.Columns.Add(text["Kürzel", "Shortcut"]);
        foreach (var definition in HotkeyConfiguration.Definitions)
            hotkeys.Items.Add(new ListViewItem([definition.Name(text.Language), ""]) { Tag = definition.Command });
        modifiers =
        [
            (new(text["St&rg", "C&trl"]), 2),
            (new(text["&Umschalt", "S&hift"]), 4),
            (new("&Windows"), 8),
            (new("A&lt"), 1),
        ];
        key = Choice([.. KeyNames]);
        key.AccessibleName = text["Taste", "Key"];
        key.Width = 84;
        var useDefault = new ActionButton { Text = text["Sta&ndardkürzel", "&Default shortcut"], Margin = new Padding(8, 0, 0, 0) };
        useDefault.Click += (_, _) =>
        {
            chords[SelectedCommand] = HotkeyConfiguration.Defaults.Single(x => x.Command == SelectedCommand).Chord;
            ShowSelectedHotkey();
            Edited();
        };
        editorTitle = new Caption { Font = WindowTheme.Strong, Margin = new Padding(0, 0, 0, 8) };
        hotkeyNote = new Caption { ForeColor = WindowTheme.Bad, Margin = new Padding(0, 8, 0, 0), Visible = false };
        var keys = WindowParts.Row([.. modifiers.Select(x => x.Box), key, useDefault]);
        keys.AccessibleRole = AccessibleRole.Grouping;
        keys.AccessibleName = text["Kombination", "Combination"];
        foreach (var (box, _) in modifiers) box.CheckedChanged += (_, _) => EditHotkey();
        key.Margin = Padding.Empty;
        key.SelectedIndexChanged += (_, _) => EditHotkey();
        var hotkeySection = Section(text["Tastenkürzel", "Shortcuts"], "keyboard");
        hotkeySection.Controls.Add(WindowParts.Note(text[
            "Eine Abfrage auswählen und darunter die Kombination festlegen. Strg allein stoppt immer die Sprache.",
            "Select a query and set its combination below. Ctrl alone always stops speech."]));
        hotkeySection.Controls.Add(Rows(hotkeys, Stack(editorTitle, keys, hotkeyNote)));
        hotkeys.SelectedIndexChanged += (_, _) => { if (hotkeys.SelectedItems.Count > 0) ShowSelectedHotkey(); };

        nvdaPath = PathBox(text["Pfad zur portablen nvda.exe", "Path to portable nvda.exe"]);
        mapImportPath = PathBox(text["Pfad zum Kartenimportprogramm", "Path to the map import program"]);
        var programs = Section(text["Programme", "Programs"], "app-window");
        programs.Controls.Add(Rows(
            PathRow(text["Portable N&VDA-Kopie mit HaulCue-Erweiterung", "Portable N&VDA copy with the HaulCue add-on"], nvdaPath,
                text["NVDA-Kopie auswählen", "Choose NVDA copy"], "nvda.exe|nvda.exe"),
            PathRow(text["&Kartenimportprogramm", "&Map import program"], mapImportPath,
                text["Kartenimportprogramm auswählen", "Choose map import program"], text["Programme", "Programs"] + "|*.exe")));

        includeNames = Check(text["Echte Na&men von Fracht, Orten und Firmen aufzeichnen", "Record real &names of cargo, places and companies"]);
        includePosition = Check(text["P&osition des LKW aufzeichnen", "Record the truck's &position"]);
        var diagnostics = Section(text["Diagnoseaufzeichnung", "Diagnostic recording"], "record");
        diagnostics.Controls.Add(Rows(includeNames, includePosition));
        diagnostics.Controls.Add(Below(text["Beides gilt nur für Aufzeichnungen, die Sie selbst starten.", "Both apply only to recordings you start yourself."]));

        status = WindowParts.Note("");
        status.Margin = new Padding(0, 14, 0, 10);
        var restart = new ActionButton { Primary = true, Text = repair ? text["Speichern und &starten", "Save and &start"] : text["Speichern und neu &starten", "Save and re&start"] };
        restart.Click += (_, _) => { if (TrySave()) actions.Run(TrayCommand.Restart); };
        var save = new ActionButton { Text = text["Nur s&peichern", "Save &only"], Visible = !repair };
        save.Click += (_, _) => TrySave();
        var discard = new ActionButton { Text = text["Änderungen verwerfen", "Discard changes"], UseMnemonic = false };
        discard.Click += (_, _) => { Load(saved); Say(text["Änderungen verworfen.", "Changes discarded."]); };
        var defaults = new ActionButton { Text = text["Standardwerte", "Restore defaults"], UseMnemonic = false };
        defaults.Click += (_, _) =>
        {
            // The two paths belong to this computer; no default could be right for them.
            Load(new(ConfiguredLanguage.Auto, UnitSystem.Metric) { NvdaPortablePath = nvdaPath.Text, MapImportPath = mapImportPath.Text });
            Say(text["Standardwerte eingetragen, noch nicht gespeichert.", "Defaults filled in, not saved yet."]);
        };
        var footer = new FooterPanel();
        footer.Controls.Add(status);
        footer.Controls.Add(WindowParts.Row(restart, save, discard, defaults));
        Controls.Add(footer);

        Load(settings);
        foreach (var choice in new[] { language, units, fuel, rest }) choice.SelectedIndexChanged += (_, _) => Edited();
        foreach (var box in new[] { openWindow, includeNames, includePosition }) box.CheckedChanged += (_, _) => Edited();
        foreach (var box in new[] { nvdaPath, mapImportPath }) box.TextChanged += (_, _) => Edited();
        hotkeys.Items[0].Selected = true;
        hotkeys.Items[0].Focused = true;
        ShowSelectedHotkey();

        SectionPanel Section(string title, string symbol)
        {
            var section = new SectionPanel(title, symbol);
            body.Controls.Add(section);
            return section;
        }
    }

    public string StatusText => status.Text;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (following) return;
        following = true;
        Follow(scroll);

        // Whatever gets the focus comes into view, by Tab, by a problem or by a jump from another page.
        void Follow(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                child.Enter += (_, _) => Reveal(child);
                Follow(child);
            }
        }
    }

    private void Reveal(Control control)
    {
        if (control.HasChildren) return;
        scroll.PerformLayout();
        // The frame belongs to its text field; without it the border would stay cut off.
        scroll.ScrollControlIntoView(control.Parent is FieldFrame frame ? frame : control);
    }

    public void FocusField(SettingsField field, HotkeyCommand? command = null)
    {
        switch (field)
        {
            case SettingsField.NvdaPath:
                nvdaPath.Select();
                Reveal(nvdaPath);
                break;
            case SettingsField.Hotkey:
                if (command is { } wanted && hotkeys.Items.Cast<ListViewItem>().FirstOrDefault(x => x.Tag is HotkeyCommand c && c == wanted) is { } item)
                {
                    item.Selected = true;
                    item.Focused = true;
                    item.EnsureVisible();
                }
                hotkeys.Select();
                Reveal(hotkeys);
                break;
        }
    }

    public void AnnounceNotice() { if (warning is not null) Announce(warning); }

    public void FocusMapImportPath()
    {
        mapImportPath.Select();
        Reveal(mapImportPath);
    }

    public EffectiveSettings Draft => new(
        (ConfiguredLanguage)language.SelectedIndex, (UnitSystem)units.SelectedIndex)
    {
        OpenWindowAtStart = openWindow.Checked,
        ServiceAnnouncements = new((ServiceAnnouncementMode)fuel.SelectedIndex, (ServiceAnnouncementMode)rest.SelectedIndex),
        Hotkeys = [.. HotkeyConfiguration.Definitions.Select(x => new HotkeyBinding(x.Command, chords[x.Command]))],
        NvdaPortablePath = nvdaPath.Text.Trim(),
        MapImportPath = string.IsNullOrWhiteSpace(mapImportPath.Text) ? new EffectiveSettings(default, default).MapImportPath : mapImportPath.Text.Trim(),
        Diagnostics = new(includeNames.Checked, includePosition.Checked),
    };

    private HotkeyCommand SelectedCommand => (HotkeyCommand)(hotkeys.SelectedItems.Count > 0 ? hotkeys.SelectedItems[0] : hotkeys.Items[0]).Tag!;

    private bool HasChanges => ConfigurationParser.Write(Draft) != ConfigurationParser.Write(saved);

    private static IEnumerable<string> KeyNames =>
        Enumerable.Range('A', 26).Concat(Enumerable.Range('0', 10)).Select(x => ((char)x).ToString())
            .Concat(Enumerable.Range(1, 24).Where(x => x != 12).Select(x => "F" + x));

    private void Load(EffectiveSettings settings)
    {
        loading = true;
        language.SelectedIndex = (int)settings.Language;
        units.SelectedIndex = (int)settings.Units;
        openWindow.Checked = settings.OpenWindowAtStart;
        fuel.SelectedIndex = (int)settings.ServiceAnnouncements.Fuel;
        rest.SelectedIndex = (int)settings.ServiceAnnouncements.Rest;
        nvdaPath.Text = settings.NvdaPortablePath;
        mapImportPath.Text = settings.MapImportPath;
        includeNames.Checked = settings.Diagnostics.IncludeNames;
        includePosition.Checked = settings.Diagnostics.IncludePosition;
        foreach (var binding in settings.Hotkeys) chords[binding.Command] = binding.Chord;
        loading = false;
        ShowSelectedHotkey();
        Edited();
    }

    private void ShowSelectedHotkey()
    {
        var chord = chords[SelectedCommand];
        loading = true;
        foreach (var (box, modifier) in modifiers) box.Checked = (chord.Modifiers & modifier) != 0;
        key.SelectedItem = (chord with { Modifiers = 0 }).ToString();
        loading = false;
        ShowHotkeys();
    }

    private void EditHotkey()
    {
        if (loading) return;
        var pressed = modifiers.Where(x => x.Box.Checked).Aggregate(0u, (sum, x) => sum | x.Modifier);
        // Any one modifier makes the text parseable; the real modifiers are set afterwards.
        HotkeyChord.TryParse("Ctrl+" + key.SelectedItem, out var parsed);
        chords[SelectedCommand] = parsed with { Modifiers = pressed };
        ShowHotkeys();
        Edited();
        if (hotkeyNote.Text.Length > 0) Announce(hotkeyNote);
    }

    private void ShowHotkeys()
    {
        foreach (ListViewItem item in hotkeys.Items)
        {
            var shown = chords[(HotkeyCommand)item.Tag!].Describe(text.Language);
            if (item.SubItems[1].Text != shown) item.SubItems[1].Text = shown;
        }
        var selected = SelectedCommand;
        var other = HotkeyConfiguration.Definitions.FirstOrDefault(x => x.Command != selected && chords[x.Command] == chords[selected]);
        var name = HotkeyConfiguration.Definitions.Single(x => x.Command == selected).Name(text.Language);
        editorTitle.Text = text[$"Kombination für „{name}“", $"Combination for “{name}”"];
        hotkeyNote.Text = !chords[selected].IsValid
            ? text["Mindestens eine Zusatztaste auswählen.", "Select at least one modifier key."]
            : other is null ? "" : text[$"Diese Kombination gehört schon zu „{other.Name(text.Language)}“.", $"This combination already belongs to “{other.Name(text.Language)}”."];
        hotkeyNote.Visible = hotkeyNote.Text.Length > 0;
    }

    private void Edited()
    {
        if (loading) return;
        status.ForeColor = WindowTheme.Muted;
        status.Text = HasChanges
            ? text["Es gibt Änderungen, die noch nicht gespeichert sind.", "There are unsaved changes."]
            : savedSinceStart ? text["Gespeichert. Gilt nach dem nächsten Start von HaulCue.", "Saved. Applies the next time HaulCue starts."]
            : text["Änderungen gelten nach einem Neustart von HaulCue.", "Changes apply after restarting HaulCue."];
    }

    private bool TrySave()
    {
        var draft = Draft;
        if (actions.Save(draft) is { } problem)
        {
            status.ForeColor = WindowTheme.Bad;
            status.Text = text["Nicht gespeichert. ", "Not saved. "] + problem.Message;
            FocusField(problem.Field, problem.Command);
            Announce(status);
            return false;
        }
        saved = draft;
        savedSinceStart = true;
        Edited();
        if (!repair) Announce(status);
        return true;
    }

    private void Say(string message)
    {
        status.ForeColor = WindowTheme.Muted;
        status.Text = message;
        Announce(status);
    }

    // A screen reader hears the result without losing its place in the page.
    private static void Announce(Label label) => label.AccessibilityObject.RaiseAutomationNotification(
        System.Windows.Forms.Automation.AutomationNotificationKind.ActionCompleted,
        System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent, label.Text);

    private static SelectBox Choice(params string[] items)
    {
        var box = new SelectBox { Width = 250, Anchor = AnchorStyles.Right, Margin = new Padding(16, 0, 0, 0) };
        box.Items.AddRange(items);
        return box;
    }

    private static CheckBox Check(string caption) => new() { Text = caption, AutoSize = true, ForeColor = WindowTheme.Ink, Margin = new Padding(0, 11, 0, 11) };

    private static TextBox PathBox(string name) => new() { AccessibleName = name, MaxLength = 1024 };

    private static Caption Below(string value)
    {
        var note = WindowParts.Note(value);
        note.Margin = new Padding(0, 10, 0, 0);
        return note;
    }

    private static SurfacePanel Rows(params Control[] rows)
    {
        var surface = new SurfacePanel { ColumnCount = 1 };
        surface.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var row in rows)
        {
            surface.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            surface.Controls.Add(row);
        }
        return surface;
    }

    private static TableLayoutPanel Stack(params Control[] controls)
    {
        var stack = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 12, 0, 12) };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (var control in controls) stack.Controls.Add(control);
        return stack;
    }

    // Name on the left, control on the right, an explanation where it is needed.
    private static TableLayoutPanel Field(string caption, SelectBox control, string? note = null)
    {
        var grid = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 8, 0, 8) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var name = caption.Replace("&", "", StringComparison.Ordinal);
        control.AccessibleName = name;
        var label = new Caption { Text = caption, UseMnemonic = true, Target = control };
        if (note is null)
        {
            label.Anchor = AnchorStyles.Left;
            grid.Controls.Add(label);
        }
        else
        {
            control.AccessibleDescription = note;
            var words = Stack(label, new Caption { Text = note, ForeColor = WindowTheme.Muted, Margin = new Padding(0, 1, 0, 0) });
            words.Margin = Padding.Empty;
            words.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            grid.Controls.Add(words);
        }
        grid.Controls.Add(control);
        return grid;
    }

    private TableLayoutPanel PathRow(string caption, TextBox box, string dialogTitle, string filter)
    {
        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Margin = new Padding(0, 10, 0, 12) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var label = new Caption { Text = caption, UseMnemonic = true, Target = box, Margin = new Padding(0, 0, 0, 6) };
        grid.Controls.Add(label);
        grid.SetColumnSpan(label, 2);
        grid.Controls.Add(new FieldFrame(box) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 8, 0) });
        var browse = new ActionButton { Text = text["Auswählen …", "Choose …"], AccessibleName = dialogTitle, UseMnemonic = false, Margin = Padding.Empty };
        browse.Click += (_, _) =>
        {
            using var dialog = new OpenFileDialog { Title = dialogTitle, Filter = filter, CheckFileExists = true };
            if (dialog.ShowDialog(FindForm()) == DialogResult.OK) box.Text = dialog.FileName;
        };
        grid.Controls.Add(browse);
        return grid;
    }
}
