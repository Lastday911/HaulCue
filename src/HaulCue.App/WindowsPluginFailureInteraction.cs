using System.Diagnostics;
using System.Runtime.InteropServices;
using HaulCue.Core;

namespace HaulCue.App;

public sealed class WindowsPluginFailureInteraction :
    IPluginFailureInteraction,
    INvdaStartupInteraction,
    IHotkeyStartupInteraction,
    ILifecycleFailureInteraction
{
    private const string Ets2ProcessName = "eurotrucks2";
    private readonly string guideDirectory;

    public WindowsPluginFailureInteraction(string guideDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(guideDirectory);
        this.guideDirectory = guideDirectory;
    }

    public bool IsEts2Foreground
    {
        get
        {
            try
            {
                var foreground = NativeMethods.GetForegroundWindow();
                if (foreground == nint.Zero
                    || NativeMethods.GetWindowThreadProcessId(foreground, out var processId) == 0)
                {
                    return true;
                }

                using var process = Process.GetProcessById(checked((int)processId));
                return string.Equals(
                    process.ProcessName,
                    Ets2ProcessName,
                    StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                return true;
            }
        }
    }

    public bool ConfirmOpenInstallationGuide(PluginFailureText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var prompt = new NoActivatePluginFailureDialog(text);
        ShowWithoutActivation(prompt);

        return prompt.OpenGuideRequested;
    }

    void INvdaStartupInteraction.ShowNvdaUnavailable(NvdaStartupErrorText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var prompt = new NoActivateNvdaStartupDialog(text);
        ShowWithoutActivation(prompt);
    }

    public void OpenInstallationGuide(ConfiguredLanguage language)
    {
        var fileName = PluginFailureTextFormatter.GuideFileName(language);
        var path = Path.Combine(guideDirectory, fileName);
        try
        {
            using var viewer = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            // A missing guide or missing file association must not turn an already
            // explained plugin failure into a crash that repeats on every start.
        }
    }

    void IHotkeyStartupInteraction.ShowHotkeyError(string message, OutputLanguage language)
    {
        var title = language == OutputLanguage.English ? "HaulCue: configuration / hotkey error" : "HaulCue: Konfigurations- / Hotkeyfehler";
        using var prompt = new NoActivateNvdaStartupDialog(new NvdaStartupErrorText(title, message));
        ShowWithoutActivation(prompt);
    }

    private static void ShowWithoutActivation(Form prompt)
    {
        prompt.Show();
        while (prompt.Visible)
        {
            Application.DoEvents();
            if (prompt.Visible)
            {
                NativeMethods.WaitMessage();
            }
        }
    }

    void ILifecycleFailureInteraction.ShowLifecycleError(string message, OutputLanguage language)
    {
        using var prompt = new NoActivateNvdaStartupDialog(new NvdaStartupErrorText(
            language == OutputLanguage.English ? "HaulCue: application error" : "HaulCue: Anwendungsfehler", message));
        ShowWithoutActivation(prompt);
    }

    private static class NativeMethods
    {
        [DllImport("user32.dll")]
        internal static extern nint GetForegroundWindow();

        [DllImport("user32.dll")]
        internal static extern uint GetWindowThreadProcessId(
            nint window,
            out uint processId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool WaitMessage();
    }
}

internal sealed class NoActivateNvdaStartupDialog : Form
{
    public NoActivateNvdaStartupDialog(NvdaStartupErrorText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text.Title;
        AccessibleName = text.Title;
        AccessibleDescription = text.Message;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(620, 220);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;

        var message = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Text = text.Message,
            AccessibleName = text.Message,
            Padding = new Padding(12),
        };
        var close = new Button
        {
            AutoSize = true,
            Text = "OK",
        };
        close.Click += (_, _) => Close();

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8),
        };
        buttons.Controls.Add(close);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            RowCount = 2,
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(message, 0, 0);
        layout.Controls.Add(buttons, 0, 1);
        Controls.Add(layout);
        AcceptButton = close;
        CancelButton = close;
    }

    protected override bool ShowWithoutActivation => true;
}

internal sealed class NoActivatePluginFailureDialog : Form
{
    public NoActivatePluginFailureDialog(PluginFailureText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text.Title;
        AccessibleName = text.Title;
        AccessibleDescription = text.Message;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(620, 240);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = true;
        StartPosition = FormStartPosition.CenterScreen;

        var message = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Text = text.Message + Environment.NewLine + Environment.NewLine + text.OpenGuideQuestion,
            AccessibleName = text.Message,
            Padding = new Padding(12),
        };
        var openGuide = new Button
        {
            AutoSize = true,
            Text = text.OpenGuideButton,
        };
        var close = new Button
        {
            AutoSize = true,
            Text = text.CloseButton,
        };
        openGuide.Click += (_, _) =>
        {
            OpenGuideRequested = true;
            Close();
        };
        close.Click += (_, _) => Close();

        var buttons = new FlowLayoutPanel
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(8),
        };
        buttons.Controls.Add(close);
        buttons.Controls.Add(openGuide);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            RowCount = 2,
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.Controls.Add(message, 0, 0);
        layout.Controls.Add(buttons, 0, 1);
        Controls.Add(layout);
        AcceptButton = openGuide;
        CancelButton = close;
    }

    public bool OpenGuideRequested { get; private set; }

    protected override bool ShowWithoutActivation => true;
}
