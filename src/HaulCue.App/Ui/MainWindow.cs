using HaulCue.Core;

namespace HaulCue.App;

internal enum WindowPage { Overview, Queries, Messages, Settings, Help }

/// <summary>
/// The main window. It opens only at startup outside ETS2 or on the user's
/// request, uses standard Windows controls, and closing it only hides it.
/// </summary>
internal sealed class MainWindow : Form
{
    private readonly IOutputGuard guard;
    private readonly IMainWindowActions actions;
    private readonly NavigationList navigation;
    private readonly Label title;
    private readonly Panel host;
    private readonly WindowPage[] order;
    private readonly Dictionary<WindowPage, Control> pages = [];
    private readonly OverviewPage? overview;
    private readonly QueriesPage? queries;
    private readonly MessagesPage? messages;
    private readonly SettingsPage settingsPage;
    private readonly System.Windows.Forms.Timer refresh = new() { Interval = 250 };
    private readonly bool repair;
    private long suppression;

    /// <param name="repairNotice">Set when HaulCue could not start: only the settings are offered, and closing ends HaulCue.</param>
    public MainWindow(OutputLanguage language, IOutputGuard guard, IMainWindowActions actions, EffectiveSettings settings,
        string? notice = null, string? repairNotice = null)
    {
        this.guard = guard;
        this.actions = actions;
        repair = repairNotice is not null;
        var text = new WindowText(language);
        suppression = Suppression;

        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = WindowTheme.Body;
        BackColor = WindowTheme.Page;
        ForeColor = WindowTheme.Ink;
        Text = "HaulCue";
        Icon = ApplicationIcon.Value;
        ClientSize = new Size(1080, 720);
        MinimumSize = new Size(1024, 640);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        settingsPage = new SettingsPage(text, actions, settings, repairNotice ?? notice, repair);
        pages.Add(WindowPage.Settings, settingsPage);
        if (repair) order = [WindowPage.Settings];
        else
        {
            order = [WindowPage.Overview, WindowPage.Queries, WindowPage.Messages, WindowPage.Settings, WindowPage.Help];
            pages.Add(WindowPage.Overview, overview = new OverviewPage(text, actions));
            pages.Add(WindowPage.Queries, queries = new QueriesPage(text, actions, settings.Hotkeys));
            pages.Add(WindowPage.Messages, messages = new MessagesPage(text, actions));
            pages.Add(WindowPage.Help, new HelpPage(text, actions));
        }

        var layout = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 216));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var sign = new SignPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(20, 22, 20, 20) };
        navigation = new NavigationList { Dock = DockStyle.Fill, AccessibleName = text["Bereiche", "Pages"], TabIndex = 0, Icons = [.. order.Select(IconFor)] };
        foreach (var page in order) navigation.Items.Add(Name(page));
        sign.Controls.Add(navigation);
        sign.Controls.Add(new Label
        {
            Text = "HaulCue",
            Font = WindowTheme.Title,
            ForeColor = WindowTheme.SignText,
            Dock = DockStyle.Top,
            Height = 62,
            Padding = new Padding(10, 4, 0, 0),
        });
        layout.Controls.Add(sign, 0, 0);

        var content = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(32, 28, 32, 24), TabIndex = 1 };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        title = new Caption { Font = WindowTheme.Title, Margin = new Padding(0, 0, 0, 20) };
        host = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        content.Controls.Add(title);
        content.Controls.Add(host);
        layout.Controls.Add(content, 1, 0);
        Controls.Add(layout);
        foreach (var page in order)
        {
            var control = pages[page];
            control.Dock = DockStyle.Fill;
            control.Margin = Padding.Empty;
            control.AccessibleName = Name(page);
            control.AccessibleRole = AccessibleRole.PropertyPage;
            control.Visible = false;
            host.Controls.Add(control);
        }
        ResumeLayout(performLayout: true);

        // Small or strongly scaled screens: the sign and the margins give way, not the button texts.
        var narrow = false;
        SizeChanged += (_, _) =>
        {
            var tight = ClientSize.Width < LogicalToDeviceUnits(1050);
            if (tight == narrow || WindowState == FormWindowState.Minimized) return;
            narrow = tight;
            layout.ColumnStyles[0].Width = LogicalToDeviceUnits(tight ? 184 : 216);
            sign.Padding = Scaled(tight ? 14 : 20, 22, 20);
            content.Padding = Scaled(tight ? 20 : 32, 28, 24);
        };

        navigation.SelectedIndexChanged += (_, _) => ShowSelectedPage();
        navigation.SelectedIndex = 0;
        refresh.Tick += (_, _) => RefreshState();
        VisibleChanged += (_, _) => { refresh.Enabled = Visible; if (Visible) RefreshState(); };

        Padding Scaled(int side, int top, int bottom) =>
            new(LogicalToDeviceUnits(side), LogicalToDeviceUnits(top), LogicalToDeviceUnits(side), LogicalToDeviceUnits(bottom));

        static string IconFor(WindowPage page) => page switch
        {
            WindowPage.Overview => "house",
            WindowPage.Queries => "speaker-high",
            WindowPage.Messages => "chat-text",
            WindowPage.Settings => "gear-six",
            _ => "question",
        };

        string Name(WindowPage page) => page switch
        {
            WindowPage.Overview => text["Übersicht", "Overview"],
            WindowPage.Queries => text["Abfragen", "Queries"],
            WindowPage.Messages => text["Meldungen", "Messages"],
            WindowPage.Settings => text["Einstellungen", "Settings"],
            _ => text["Hilfe", "Help"],
        };
    }

    public WindowPage CurrentPage => order[Math.Max(0, navigation.SelectedIndex)];

    /// <summary>Brings the window to the front. Only call this for something the user just asked for.</summary>
    public void Open(WindowPage? page = null)
    {
        if (!guard.IsOutputAllowed) return;
        if (page is { } wanted && Array.IndexOf(order, wanted) is >= 0 and var index) navigation.SelectedIndex = index;
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Show();
        Activate();
    }

    public void ShowMessages(string value)
    {
        Open(WindowPage.Messages);
        messages?.ShowText(value);
        messages?.FocusText();
    }

    public void ReplaceMessageText(string value) => messages?.ShowText(value);

    public void FocusSetting(SettingsField field) => settingsPage.FocusField(field);

    public void OpenMapImportSetting()
    {
        Open(WindowPage.Settings);
        settingsPage.FocusMapImportPath();
    }

    public void AnnounceNotice() => settingsPage.AnnounceNotice();

    // Showing never takes the focus by itself; Open activates on request.
    protected override bool ShowWithoutActivation => true;

    protected override bool ProcessCmdKey(ref Message message, Keys keyData)
    {
        // The usual shortcuts for tabbed windows, from anywhere in the window.
        if (keyData is (Keys.Control | Keys.Tab) or (Keys.Control | Keys.Shift | Keys.Tab))
        {
            var step = keyData.HasFlag(Keys.Shift) ? order.Length - 1 : 1;
            navigation.SelectedIndex = (navigation.SelectedIndex + step) % order.Length;
            navigation.Select();
            return true;
        }
        return base.ProcessCmdKey(ref message, keyData);
    }

    // Not a command key: an open drop-down list has to receive Escape first.
    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData != Keys.Escape || repair) return base.ProcessDialogKey(keyData);
        Close();
        return true;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (repair || e.Cancel || e.CloseReason != CloseReason.UserClosing) return;
        e.Cancel = true;
        Hide();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) refresh.Dispose();
        base.Dispose(disposing);
    }

    private long Suppression => (guard as IContinuouslyMonitoredOutputGuard)?.SuppressionGeneration ?? 0;

    private void ShowSelectedPage()
    {
        if (navigation.SelectedIndex < 0) return;
        var current = CurrentPage;
        title.Text = navigation.SelectedItem!.ToString();
        if (current == WindowPage.Messages) messages!.ShowText(actions.ReadMessages());
        // Creating a page's controls would otherwise lay out every nested panel again for each of them.
        Control[] panels = [host, .. Panels(pages[current])];
        foreach (var panel in panels) panel.SuspendLayout();
        pages[current].Visible = true;
        foreach (var (page, control) in pages) if (page != current) control.Visible = false;
        foreach (var panel in panels.Reverse()) panel.ResumeLayout(performLayout: false);
        host.PerformLayout();
        RefreshState();
    }

    private static IEnumerable<Control> Panels(Control root) =>
        root is Panel ? root.Controls.Cast<Control>().SelectMany(Panels).Prepend(root) : [];

    private void RefreshState()
    {
        if (repair) return;
        if (!guard.IsOutputAllowed || Suppression != suppression)
        {
            // A locked desktop ends the session history, including text already on screen.
            suppression = Suppression;
            messages!.ShowText(actions.ReadMessages());
        }
        if (CurrentPage == WindowPage.Overview) overview!.ShowState(actions.ReadState());
        if (CurrentPage == WindowPage.Queries) queries!.RefreshAnswer();
    }
}
