using HaulCue.Core;
using System.Windows.Forms;

namespace HaulCue.App.Tests;

[Collection(DesktopFocusCollection.Name)]
public sealed class MainWindowTests
{
    private static readonly EffectiveSettings Defaults = ConfigurationParser.Parse(ConfigurationParser.DefaultJson).Settings;

    [Fact]
    public void Every_query_has_a_button_with_its_shortcut_and_runs_that_query() => Run((window, actions, _) =>
    {
        Go(window, WindowPage.Queries);
        var buttons = All(window).OfType<ActionButton>().Where(x => x.Tag is HotkeyCommand).ToArray();
        Assert.Equal(HotkeyConfiguration.Definitions.Select(x => x.Command).Order(), buttons.Select(x => (HotkeyCommand)x.Tag!).Order());
        foreach (var button in buttons)
        {
            var command = (HotkeyCommand)button.Tag!;
            Assert.Equal(HotkeyConfiguration.Definitions.Single(x => x.Command == command).GermanName, button.Text);
            Assert.Equal(Defaults.Hotkeys.Single(x => x.Command == command).Chord.Describe(OutputLanguage.German), button.AccessibleDescription);
            button.PerformClick();
            Assert.Equal(command, actions.Queries[^1]);
        }
        Button(window, "Sprache stoppen").PerformClick();
        Assert.Equal(HotkeyCommand.StopSpeech, actions.Queries[^1]);
    });

    [Fact]
    public void Application_commands_are_reachable_by_button() => Run((window, actions, _) =>
    {
        foreach (var page in Enum.GetValues<WindowPage>())
        {
            Go(window, page);
            foreach (var button in Visible(window).OfType<ActionButton>().Where(x => page is WindowPage.Overview or WindowPage.Help)) button.PerformClick();
        }
        TrayCommand[] expected = [TrayCommand.ConnectionStatus, TrayCommand.TestNvda, TrayCommand.ImportMap, TrayCommand.ToggleRecording,
            TrayCommand.Restart, TrayCommand.Exit, TrayCommand.OpenRecordings, TrayCommand.OpenLogs, TrayCommand.OpenConfiguration];
        Assert.Equal(expected.Order(), actions.Commands.Order());
        Assert.Equal(["configuration", "diagnostics", "hotkeys", "installation"], actions.Guides.Order());
    });

    [Theory]
    [InlineData(OutputLanguage.German)]
    [InlineData(OutputLanguage.English)]
    public void Every_control_in_the_tab_order_has_a_name_and_no_page_repeats_an_access_key(OutputLanguage language) => Run((window, _, _) =>
    {
        foreach (var page in Enum.GetValues<WindowPage>())
        {
            Go(window, page);
            var visible = Visible(window).ToArray();
            Assert.All(visible.Where(x => x.TabStop && x.CanSelect), x =>
                Assert.False(string.IsNullOrWhiteSpace(x.AccessibilityObject.Name), $"{page}: {x.GetType().Name} has no name"));
            var keys = visible.Where(x => x is Label { UseMnemonic: true } or ButtonBase { UseMnemonic: true })
                .Select(x => System.Text.RegularExpressions.Regex.Match(x.Text, "&(.)"))
                .Where(x => x.Success).Select(x => char.ToUpperInvariant(x.Groups[1].Value[0])).ToArray();
            Assert.True(keys.Length == keys.Distinct().Count(), $"{language} {page}: {string.Concat(keys.Order())}");
        }
    }, language);

    [Theory]
    [InlineData(OutputLanguage.German)]
    [InlineData(OutputLanguage.English)]
    public void Every_access_key_of_a_setting_leads_to_its_own_field(OutputLanguage language) => Run((window, _, _) =>
    {
        Go(window, WindowPage.Settings);
        var press = typeof(Control).GetMethod("ProcessMnemonic", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var labels = Visible(window).OfType<Label>().Where(x => x.UseMnemonic && x.Text.Contains('&', StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(labels);
        Assert.All(labels, label =>
        {
            window.ActiveControl = All(window).OfType<NavigationList>().Single();
            press.Invoke(label, [label.Text[label.Text.IndexOf('&', StringComparison.Ordinal) + 1]]);
            var target = window.ActiveControl;
            while (target is ContainerControl { ActiveControl: { } inner }) target = inner;
            Assert.Same(((Caption)label).Target, target);
        });
    }, language);

    [Theory]
    [InlineData(OutputLanguage.German)]
    [InlineData(OutputLanguage.English)]
    public void Button_texts_fit_on_a_screen_1024_pixels_wide(OutputLanguage language) => Run((window, _, _) =>
    {
        // Windows also shrinks a window to this width when its minimum size is larger than the screen.
        Assert.True(window.MinimumSize.Width <= window.LogicalToDeviceUnits(1024));
        window.MinimumSize = System.Drawing.Size.Empty;
        window.Size = new(window.LogicalToDeviceUnits(1020), window.LogicalToDeviceUnits(640));
        foreach (var page in Enum.GetValues<WindowPage>())
        {
            Go(window, page);
            foreach (var button in Visible(window).OfType<ActionButton>())
            {
                var needed = button.GetPreferredSize(System.Drawing.Size.Empty);
                Assert.True(button.Width >= needed.Width && button.Height >= needed.Height, $"{page}: {button.Text} {button.Size} < {needed}");
                if (page != WindowPage.Settings)
                    Assert.True(window.RectangleToScreen(window.ClientRectangle).Contains(button.Parent!.RectangleToScreen(button.Bounds)), $"{page}: {button.Text} is cut off");
            }
        }
    }, language);

    [Fact]
    public void Editing_a_shortcut_changes_only_the_selected_query_and_saves_it() => Run((window, actions, _) =>
    {
        Go(window, WindowPage.Settings);
        window.FocusSetting(SettingsField.Hotkey);
        var list = All(window).OfType<ListView>().Single();
        list.Items.Cast<ListViewItem>().Single(x => x.Tag is HotkeyCommand.Fuel).Selected = true;
        All(window).OfType<CheckBox>().Single(x => x.Text == "&Windows").Checked = false;
        All(window).OfType<ComboBox>().Single(x => x.AccessibleName == "Taste").SelectedItem = "F8";
        Assert.Equal("Strg+Umschalt+F8", list.SelectedItems[0].SubItems[1].Text);
        Assert.Null(actions.Saved);

        Button(window, "Nur speichern").PerformClick();

        HotkeyChord.TryParse("Ctrl+Shift+F8", out var expected);
        Assert.Equal(expected, actions.Saved!.Hotkeys.Single(x => x.Command == HotkeyCommand.Fuel).Chord);
        Assert.Equal(Defaults.Hotkeys.Where(x => x.Command != HotkeyCommand.Fuel), actions.Saved.Hotkeys.Where(x => x.Command != HotkeyCommand.Fuel));
        Assert.Empty(actions.Commands);
    });

    [Fact]
    public void Unchanged_settings_are_saved_exactly_as_loaded()
    {
        var settings = Defaults with
        {
            Language = ConfiguredLanguage.English,
            Units = UnitSystem.Imperial,
            OpenWindowAtStart = false,
            ServiceAnnouncements = new(ServiceAnnouncementMode.Off, ServiceAnnouncementMode.WhenNeeded),
            Diagnostics = new(true, false),
            MapImportPath = "D:/import.exe",
        };
        Run((window, actions, _) =>
        {
            Go(window, WindowPage.Settings);
            Button(window, "Speichern und neu starten").PerformClick();
            Assert.Equal(ConfigurationParser.Write(settings), ConfigurationParser.Write(actions.Saved!));
            Assert.Equal([TrayCommand.Restart], actions.Commands);
        }, settings: settings);
    }

    [Fact]
    public void A_refused_save_does_not_restart_and_explains_why() => Run((window, actions, _) =>
    {
        actions.Problem = new(SettingsField.NvdaPath, "Pfad fehlt.");
        Go(window, WindowPage.Settings);
        Button(window, "Speichern und neu starten").PerformClick();
        Assert.Empty(actions.Commands);
        Assert.Contains(All(window).OfType<Label>(), x => x.Text == "Nicht gespeichert. Pfad fehlt.");
    });

    [Fact]
    public void A_long_problem_wraps_inside_the_smallest_window() => Run((window, actions, _) =>
    {
        window.Size = window.MinimumSize;
        actions.Problem = new(SettingsField.NvdaPath, string.Join(' ', Enumerable.Repeat("Unter diesem Pfad liegt keine portable NVDA-Kopie.", 5)));
        Go(window, WindowPage.Settings);
        Button(window, "Nur speichern").PerformClick();
        var status = All(window).OfType<Label>().Single(x => x.Text.StartsWith("Nicht gespeichert.", StringComparison.Ordinal));
        Assert.True(status.Width <= status.Parent!.ClientSize.Width, $"{status.Width} > {status.Parent.ClientSize.Width}");
        Assert.True(status.Height >= status.Font.Height * 2);
        Assert.True(window.RectangleToScreen(window.ClientRectangle).Contains(Button(window, "Nur speichern").RectangleToScreen(Button(window, "Nur speichern").ClientRectangle)));
    });

    [Fact]
    public void The_settings_page_scrolls_to_the_field_that_gets_the_focus() => Run((window, _, _) =>
    {
        window.Size = window.MinimumSize;
        Go(window, WindowPage.Settings);
        var scroll = All(window).OfType<Panel>().Single(x => x.GetType() == typeof(Panel) && x.AutoScroll);
        window.FocusSetting(SettingsField.NvdaPath);
        AssertVisible(window.ActiveControl!);
        window.FocusSetting(SettingsField.Hotkey);
        Assert.IsAssignableFrom<ListView>(window.ActiveControl);
        Assert.True(scroll.AutoScrollPosition.Y < 0);
        foreach (var control in All(scroll).Where(x => x.TabStop && x.CanSelect && x is not ListView).ToArray())
        {
            scroll.AutoScrollPosition = System.Drawing.Point.Empty;
            window.ActiveControl = null;
            control.Select();
            AssertVisible(control);
        }

        void AssertVisible(Control control) => Assert.True(
            scroll.RectangleToScreen(scroll.ClientRectangle).Contains(control.RectangleToScreen(control.ClientRectangle)), $"{control.AccessibleName} {control.Text} is out of view");
    });

    [Fact]
    public void Every_embedded_icon_can_be_read_and_stays_inside_its_square()
    {
        var names = typeof(MainWindow).Assembly.GetManifestResourceNames().Where(x => x.StartsWith("Icons.", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(names);
        foreach (var name in names)
        {
            using var shape = Phosphor.Load(name["Icons.".Length..^".svg".Length]);
            using var flat = (System.Drawing.Drawing2D.GraphicsPath)shape.Clone();
            flat.Flatten();
            var bounds = flat.GetBounds();
            Assert.True(bounds is { Left: >= -0.5F, Top: >= -0.5F, Right: <= 256.5F, Bottom: <= 256.5F, Width: > 60, Height: > 20 }, $"{name}: {bounds}");
        }
    }

    [Fact]
    public void Defaults_keep_the_paths_of_this_computer() => Run((window, actions, _) =>
    {
        Go(window, WindowPage.Settings);
        Button(window, "Standardwerte").PerformClick();
        Button(window, "Nur speichern").PerformClick();
        Assert.Equal(ConfigurationParser.Write(Defaults with { NvdaPortablePath = "D:/nvda.exe" }), ConfigurationParser.Write(actions.Saved!));
    }, settings: Defaults with { NvdaPortablePath = "D:/nvda.exe", Units = UnitSystem.Imperial });

    [Fact]
    public void Closing_hides_the_window_but_ends_the_repair_window()
    {
        Run((window, _, _) => { window.Close(); Assert.False(window.IsDisposed); Assert.False(window.Visible); });
        Run((window, _, _) =>
        {
            Assert.Equal(WindowPage.Settings, window.CurrentPage);
            Assert.Single(All(window).OfType<NavigationList>().Single().Items);
            window.Close();
            Assert.True(window.IsDisposed);
        }, repair: "Kürzel belegt.");
    }

    [Fact]
    public void Escape_hides_the_window_from_every_page_but_never_ends_the_repair_window()
    {
        Run((window, _, _) =>
        {
            foreach (var page in Enum.GetValues<WindowPage>())
            {
                window.Visible = true;
                Go(window, page);
                Assert.True(PressEscape(window));
                Assert.False(window.Visible);
                Assert.False(window.IsDisposed);
            }
        });
        Run((window, _, _) =>
        {
            PressEscape(window);
            Assert.True(window.Visible);
        }, repair: "Kürzel belegt.");

        static bool PressEscape(MainWindow window)
        {
            var control = Visible(window).First(x => x.CanSelect && x.TabStop && x is not NavigationList);
            var message = System.Windows.Forms.Message.Create(control.Handle, 0x0100, (nint)Keys.Escape, 0);
            return control.PreProcessMessage(ref message);
        }
    }

    [Fact]
    public void Locked_desktop_clears_shown_messages() => Run((window, actions, guard) =>
    {
        actions.Messages = "Fracht nach Kassel";
        Go(window, WindowPage.Messages);
        var text = All(window).OfType<TextBox>().Single(x => x.AccessibleName == "Meldungstext");
        Assert.Equal("Fracht nach Kassel", text.Text);
        guard.Allowed = false;
        actions.Messages = "";
        var timeout = System.Diagnostics.Stopwatch.StartNew();
        while (text.Text.Length > 0 && timeout.Elapsed < TimeSpan.FromSeconds(3)) { Application.DoEvents(); Thread.Sleep(10); }
        Assert.Equal("", text.Text);
    });

    private static void Go(MainWindow window, WindowPage page) =>
        All(window).OfType<NavigationList>().Single().SelectedIndex = (int)page;

    private static ActionButton Button(MainWindow window, string text) =>
        Assert.Single(Visible(window).OfType<ActionButton>(), x => x.Text.Replace("&", "", StringComparison.Ordinal) == text);

    private static IEnumerable<Control> Visible(Control root) => All(root).Where(x => x.Visible);

    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(x => All(x).Prepend(x));

    private static void Run(Action<MainWindow, Actions, Guard> test, OutputLanguage language = OutputLanguage.German,
        EffectiveSettings? settings = null, string? repair = null)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var actions = new Actions();
                var guard = new Guard();
                using var window = new MainWindow(language, guard, actions, settings ?? Defaults, repairNotice: repair)
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new System.Drawing.Point(-5000, -5000),
                };
                window.Show(); // Shows without activation; the user's focus stays where it is.
                test(window, actions, guard);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
    }

    private sealed class Guard : IOutputGuard
    {
        public bool Allowed { get; set; } = true;
        public bool IsOutputAllowed => Allowed;
    }

    private sealed class Actions : IMainWindowActions
    {
        public List<HotkeyCommand> Queries { get; } = [];
        public List<TrayCommand> Commands { get; } = [];
        public List<string> Guides { get; } = [];
        public EffectiveSettings? Saved { get; private set; }
        public SettingsProblem? Problem { get; set; }
        public string Messages { get; set; } = "";

        public ApplicationState ReadState() => new(TelemetryStatus.Live, true, ServiceMapState.Ready);
        public void Query(HotkeyCommand command) => Queries.Add(command);
        public void Run(TrayCommand command) => Commands.Add(command);
        public void OpenGuide(string name) => Guides.Add(name);
        public string ReadMessages() => Messages;
        public (long Version, string Text) LatestMessage() => (1, Messages);
        public SettingsProblem? Save(EffectiveSettings settings)
        {
            if (Problem is null) Saved = settings;
            return Problem;
        }
    }
}
