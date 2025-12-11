using HaulCue.Core;

namespace HaulCue.App;

internal sealed class MessageWindow : Form
{
    private readonly TextBox content;
    private readonly System.Windows.Forms.Timer protection = new() { Interval = 100 };

    public MessageWindow(OutputLanguage language, IOutputGuard guard, Func<string> read)
    {
        var english = language == OutputLanguage.English;
        var generation = (guard as IContinuouslyMonitoredOutputGuard)?.SuppressionGeneration ?? 0;
        Text = english ? "HaulCue — Messages" : "HaulCue — Meldungen";
        AccessibleName = Text;
        Size = new System.Drawing.Size(720, 420);
        StartPosition = FormStartPosition.CenterScreen;
        content = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            Dock = DockStyle.Fill,
            AccessibleName = english ? "Message text" : "Meldungstext",
            MaxLength = 500000,
            TabIndex = 0,
        };
        var refresh = new Button { Text = english ? "&Refresh" : "&Aktualisieren", AutoSize = true, TabIndex = 1 };
        var close = new Button { Text = english ? "&Close" : "&Schließen", AutoSize = true, TabIndex = 2, DialogResult = DialogResult.Cancel };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        actions.Controls.AddRange([refresh, close]);
        Controls.Add(content);
        Controls.Add(actions);
        CancelButton = close;
        close.Click += (_, _) => Close();
        refresh.Click += (_, _) => SetText(guard.IsOutputAllowed ? read() : "");
        protection.Tick += (_, _) =>
        {
            if (!guard.IsOutputAllowed || (guard is IContinuouslyMonitoredOutputGuard monitored && monitored.SuppressionGeneration != generation))
            {
                _ = read(); // Clear the session history on a protected desktop.
                content.Clear();
                Close();
            }
        };
        SetText(guard.IsOutputAllowed ? read() : "");
        protection.Start();
    }

    public void SetText(string text)
    {
        content.Text = text;
        content.SelectionStart = 0;
        content.SelectionLength = 0;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) protection.Dispose();
        base.Dispose(disposing);
    }
}
