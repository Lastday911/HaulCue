using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace HaulCue.App;

/// <summary>Draws the outline of a borderless text box. The text box itself stays a native control.</summary>
internal sealed class FieldFrame : Panel
{
    private readonly TextBox box;

    public FieldFrame(TextBox box)
    {
        this.box = box;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = WindowTheme.Field;
        box.BorderStyle = BorderStyle.None;
        box.BackColor = WindowTheme.Field;
        box.ForeColor = WindowTheme.Ink;
        box.Dock = DockStyle.Fill;
        box.Margin = Padding.Empty;
        Padding = box.Multiline ? new Padding(14, 11, 6, 8) : new Padding(10, 7, 8, 4);
        Height = 32;
        Controls.Add(box);
        box.GotFocus += (_, _) => Invalidate();
        box.LostFocus += (_, _) => Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); box.Select(); }

    protected override void OnPaintBackground(PaintEventArgs e) =>
        FieldShape.Paint(e.Graphics, this, ClientRectangle, WindowTheme.Field, box.Focused);
}

internal static class FieldShape
{
    public static void Paint(Graphics graphics, Control owner, Rectangle bounds, Color back, bool focused)
    {
        graphics.Clear(owner.Parent?.BackColor ?? WindowTheme.Page);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var inset = focused ? 1F : 0.5F;
        using var shape = RoundedShape.Create(new RectangleF(bounds.X + inset, bounds.Y + inset, bounds.Width - inset * 2 - 0.5F, bounds.Height - inset * 2 - 0.5F), owner.LogicalToDeviceUnits(5));
        using var fill = new SolidBrush(back);
        using var pen = new Pen(focused ? WindowTheme.Accent : WindowTheme.Edge, focused ? owner.LogicalToDeviceUnits(2) : 1);
        graphics.FillPath(fill, shape);
        graphics.DrawPath(pen, shape);
    }
}

/// <summary>A read-only text that shows its scroll bar only when there is something to scroll.</summary>
internal sealed class ReadingBox : TextBox
{
    private bool updating;

    /// <summary>Says what will appear here while the text is still empty.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Hint { get; init; } = "";

    public ReadingBox()
    {
        Multiline = true;
        ReadOnly = true;
        ScrollBars = ScrollBars.Vertical;
        MaxLength = 500000;
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); UpdateScrollBar(); }
    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        AccessibleDescription = Text.Length == 0 ? Hint : null;
        UpdateScrollBar();
    }
    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); UpdateScrollBar(); }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != 0x000F || Hint.Length == 0 || TextLength > 0) return;
        using var graphics = CreateGraphics();
        TextRenderer.DrawText(graphics, Hint, Font, ClientRectangle, WindowTheme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }

    private void UpdateScrollBar()
    {
        if (!IsHandleCreated || updating) return;
        updating = true;
        // Changing ScrollBars would recreate the control and lose the reader's place.
        ShowScrollBar(Handle, Vertical, false);
        var lines = SendMessage(Handle, GetLineCount, 0, 0);
        ShowScrollBar(Handle, Vertical, lines * Font.Height > ClientSize.Height);
        updating = false;
    }

    private const int Vertical = 1, GetLineCount = 0x00BA;
    [DllImport("user32.dll")] private static extern bool ShowScrollBar(nint window, int bar, [MarshalAs(UnmanagedType.Bool)] bool show);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint window, int message, nint first, nint second);
}

/// <summary>A native drop-down list whose closed state matches the other fields.</summary>
internal sealed class SelectBox : ComboBox
{
    public SelectBox()
    {
        DropDownStyle = ComboBoxStyle.DropDownList;
        DrawMode = DrawMode.OwnerDrawFixed;
        FlatStyle = FlatStyle.Flat;
        BackColor = WindowTheme.Field;
        ForeColor = WindowTheme.Ink;
        ItemHeight = 26;
        MaxDropDownItems = 14;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnDropDownClosed(EventArgs e) { base.OnDropDownClosed(e); Invalidate(); }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || (e.State & DrawItemState.ComboBoxEdit) != 0) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using var back = new SolidBrush(selected ? WindowTheme.Accent : WindowTheme.Field);
        e.Graphics.FillRectangle(back, e.Bounds);
        DrawText(e.Graphics, Items[e.Index]!.ToString()!, e.Bounds, selected ? WindowTheme.AccentText : WindowTheme.Ink);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg != 0x000F) { base.WndProc(ref m); return; }
        var target = BeginPaint(Handle, out var paint);
        try
        {
            using var buffer = BufferedGraphicsManager.Current.Allocate(target, ClientRectangle);
            FieldShape.Paint(buffer.Graphics, this, ClientRectangle, WindowTheme.Field, Focused);
            var button = LogicalToDeviceUnits(30);
            DrawText(buffer.Graphics, SelectedItem?.ToString() ?? "", new Rectangle(0, 0, Width - button, Height), WindowTheme.Ink);
            var arrow = LogicalToDeviceUnits(13);
            Phosphor.Draw(buffer.Graphics, "caret-down-bold", Phosphor.Place(Width - arrow - LogicalToDeviceUnits(10), arrow, Height), WindowTheme.Muted);
            buffer.Render();
        }
        finally { EndPaint(Handle, ref paint); }
        m.Result = 0;
    }

    private void DrawText(Graphics graphics, string text, Rectangle bounds, Color color)
    {
        var pad = LogicalToDeviceUnits(10);
        TextRenderer.DrawText(graphics, text, Font, new Rectangle(bounds.X + pad, bounds.Y, bounds.Width - pad, bounds.Height), color,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PaintInfo
    {
        public nint Context;
        public int Erase, Left, Top, Right, Bottom, Restore, Update;
        public long Reserved1, Reserved2, Reserved3, Reserved4;
    }

    [DllImport("user32.dll")] private static extern nint BeginPaint(nint window, out PaintInfo paint);
    [DllImport("user32.dll")] private static extern bool EndPaint(nint window, ref PaintInfo paint);
}

/// <summary>A check box that looks like the key it stands for: filled with a tick while it is part of the combination.</summary>
internal sealed class KeyToggle : CheckBox
{
    private bool hovered;

    public KeyToggle(string caption)
    {
        Text = caption;
        AutoSize = true;
        FlatStyle = FlatStyle.Flat;
        Margin = new Padding(0, 0, 8, 0);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    public override Size GetPreferredSize(Size proposedSize) =>
        new(TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.HidePrefix | TextFormatFlags.NoPadding).Width + LogicalToDeviceUnits(42), LogicalToDeviceUnits(32));

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var back = Checked ? hovered ? WindowTheme.AccentHover : WindowTheme.Accent : hovered ? WindowTheme.Hover : WindowTheme.Field;
        var ink = Checked ? WindowTheme.AccentText : WindowTheme.Ink;
        FieldShape.Paint(e.Graphics, this, ClientRectangle, back, Focused);
        if (Focused && Checked)
        {
            using var ring = RoundedShape.Create(new RectangleF(3.5F, 3.5F, Width - 8, Height - 8), LogicalToDeviceUnits(3));
            using var pen = new Pen(WindowTheme.AccentText);
            e.Graphics.DrawPath(pen, ring);
        }
        var mark = LogicalToDeviceUnits(28);
        // The width leaves room for the tick in both states, so nothing next to it moves.
        if (Checked) Phosphor.Draw(e.Graphics, "check-bold", Phosphor.Place(LogicalToDeviceUnits(9), LogicalToDeviceUnits(14), Height), ink);
        TextRenderer.DrawText(e.Graphics, Text, Font, Checked ? new Rectangle(mark, 0, Width - mark, Height) : ClientRectangle, ink,
            (Checked ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | (ShowKeyboardCues ? TextFormatFlags.Default : TextFormatFlags.HidePrefix));
    }
}

/// <summary>The native list of shortcuts with every combination drawn as keys.</summary>
internal sealed class ShortcutList : ListView
{
    public ShortcutList()
    {
        View = View.Details;
        FullRowSelect = true;
        MultiSelect = false;
        HideSelection = false;
        HeaderStyle = ColumnHeaderStyle.None;
        BorderStyle = BorderStyle.None;
        BackColor = WindowTheme.Field;
        ForeColor = WindowTheme.Ink;
        OwnerDraw = true;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        // The image list is the only way to give native rows more height.
        SmallImageList ??= new ImageList { ImageSize = new Size(1, LogicalToDeviceUnits(31)) };
        base.OnHandleCreated(e);
        // Every row is visible, so the page scrolls and the list does not.
        if (Items.Count > 0) Height = GetItemRect(Items.Count - 1).Bottom;
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Columns.Count != 2) return;
        Columns[0].Width = Width * 45 / 100;
        Columns[1].Width = Width - Columns[0].Width;
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override void OnDrawItem(DrawListViewItemEventArgs e) { }

    protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e)
    {
        var item = e.Item!;
        var system = WindowTheme.UsesSystemColors;
        var row = item.Bounds with { Width = ClientSize.Width };
        var selected = item.Selected;
        var ink = selected && system ? SystemColors.HighlightText : WindowTheme.Ink;
        if (e.ColumnIndex == 0)
        {
            using var clear = new SolidBrush(WindowTheme.Field);
            e.Graphics!.FillRectangle(clear, row);
        }
        if (selected)
        {
            e.Graphics!.SmoothingMode = SmoothingMode.AntiAlias;
            using var shape = RoundedShape.Create(new RectangleF(row.X + 1, row.Y + 1, row.Width - 3, row.Height - 3), LogicalToDeviceUnits(5));
            using var fill = new SolidBrush(system ? SystemColors.Highlight : WindowTheme.Hover);
            using var pen = new Pen(Focused ? WindowTheme.Accent : WindowTheme.Edge, Focused ? LogicalToDeviceUnits(2) : 1);
            var state = e.Graphics.Save();
            e.Graphics.SetClip(e.Bounds with { X = e.ColumnIndex == 0 ? row.X : e.Bounds.X });
            e.Graphics.FillPath(fill, shape);
            e.Graphics.DrawPath(pen, shape);
            e.Graphics.Restore(state);
        }
        var pad = LogicalToDeviceUnits(12);
        if (e.ColumnIndex == 0)
        {
            TextRenderer.DrawText(e.Graphics!, item.Text, Font, new Rectangle(e.Bounds.X + pad, row.Y, Columns[0].Width - pad, row.Height), ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            return;
        }
        var x = e.Bounds.X;
        foreach (var key in e.SubItem!.Text.Split('+'))
        {
            var size = KeyShape.Measure(key, this);
            KeyShape.Draw(e.Graphics!, key, new Rectangle(new Point(x, row.Y + (row.Height - size.Height) / 2), size), this,
                system ? WindowTheme.Field : WindowTheme.Page, WindowTheme.Ink, WindowTheme.Edge);
            x += size.Width + LogicalToDeviceUnits(5);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) SmallImageList?.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>The fixed bar under a scrolling page, set off by a hairline.</summary>
internal sealed class FooterPanel : TableLayoutPanel
{
    public FooterPanel()
    {
        ColumnCount = 1;
        // A fixed share of the width makes a long message wrap instead of running out of the window.
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        AutoSize = true;
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        ResizeRedraw = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        base.OnPaintBackground(e);
        using var pen = new Pen(WindowTheme.Line);
        e.Graphics.DrawLine(pen, 0, 0, Width, 0);
    }
}
