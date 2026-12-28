namespace HaulCue.App;

/// <summary>The bounded in-memory history. It changes only on request, never while somebody reads.</summary>
internal sealed class MessagesPage : TableLayoutPanel
{
    private readonly ReadingBox content;

    public MessagesPage(WindowText text, IMainWindowActions actions)
    {
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Controls.Add(WindowParts.Note(text["Die letzten 100 Meldungen. Beim Sperren von Windows oder Beenden werden sie gelöscht.",
            "The last 100 messages. They are cleared when Windows locks or HaulCue exits."]));
        content = new ReadingBox { AccessibleName = text["Meldungstext", "Message text"], Hint = text["Noch keine Meldungen.", "No messages yet."] };
        Controls.Add(new FieldFrame(content) { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 14) });
        var refresh = new ActionButton { Text = text["&Aktualisieren", "&Refresh"], Symbol = "arrows-clockwise" };
        refresh.Click += (_, _) => ShowText(actions.ReadMessages());
        Controls.Add(WindowParts.Row(refresh));
    }

    public string Content => content.Text;

    public void FocusText() => content.Select();

    public void ShowText(string value)
    {
        content.Text = value;
        // Newest last: put the cursor where the latest announcement starts.
        var last = value.LastIndexOf(Environment.NewLine + Environment.NewLine, StringComparison.Ordinal);
        content.Select(last < 0 ? 0 : last + Environment.NewLine.Length * 2, 0);
        content.ScrollToCaret();
    }
}
