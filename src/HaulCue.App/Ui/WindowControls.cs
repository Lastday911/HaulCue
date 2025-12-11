using System.Drawing.Drawing2D;

namespace HaulCue.App;

internal static class RoundedShape
{
    public static GraphicsPath Create(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        var size = radius * 2;
        path.AddArc(bounds.X, bounds.Y, size, size, 180, 90);
        path.AddArc(bounds.Right - size, bounds.Y, size, size, 270, 90);
        path.AddArc(bounds.Right - size, bounds.Bottom - size, size, size, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - size, size, size, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>A label whose text starts exactly at its edge, so it lines up with buttons and surfaces.</summary>
internal sealed class Caption : Label
{
    public Caption()
    {
        AutoSize = true;
        UseMnemonic = false;
        ForeColor = WindowTheme.Ink;
        Margin = Padding.Empty;
    }

    /// <summary>An icon in front of the text.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Symbol { get; init; } = "";

    /// <summary>The field this label names. Its access key goes there, however deep the two are nested.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Control? Target { get; init; }

    protected override bool ProcessMnemonic(char charCode)
    {
        if (Target is null) return base.ProcessMnemonic(charCode);
        if (!UseMnemonic || !IsMnemonic(charCode, Text) || !Visible || !Target.CanSelect) return false;
        Target.Select();
        return true;
    }

    private int Indent => Symbol.Length == 0 ? 0 : LogicalToDeviceUnits(28);

    // TextBoxControl also breaks a single long word, such as a path.
    private TextFormatFlags Flags => TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl
        | (!UseMnemonic ? TextFormatFlags.NoPrefix : ShowKeyboardCues ? TextFormatFlags.Default : TextFormatFlags.HidePrefix);

    public override Size GetPreferredSize(Size proposedSize)
    {
        if (Text.Length == 0) return new(0, Font.Height);
        var width = proposedSize.Width <= 1 ? int.MaxValue : proposedSize.Width;
        if (MaximumSize.Width > 0) width = Math.Min(width, MaximumSize.Width);
        var size = TextRenderer.MeasureText(Text, Font, new Size(width, int.MaxValue), Flags);
        return new(size.Width + 1 + Indent, size.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Symbol.Length > 0) Phosphor.Draw(e.Graphics, Symbol, Phosphor.Place(0, LogicalToDeviceUnits(20), Height), WindowTheme.Symbol);
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(Indent, 0, Width - Indent, Height), ForeColor, Flags);
    }
}

/// <summary>A light area that groups related rows, with hairlines between them.</summary>
internal sealed class SurfacePanel : TableLayoutPanel
{
    public SurfacePanel()
    {
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Dock = DockStyle.Top;
        BackColor = WindowTheme.Field;
        Margin = Padding.Empty;
        Padding = new Padding(16, 4, 16, 4);
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? WindowTheme.Page);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var shape = RoundedShape.Create(new RectangleF(0.5F, 0.5F, Width - 1.5F, Height - 1.5F), LogicalToDeviceUnits(8));
        using var fill = new SolidBrush(BackColor);
        using var line = new Pen(WindowTheme.Line);
        e.Graphics.FillPath(fill, shape);
        e.Graphics.DrawPath(line, shape);
        e.Graphics.SmoothingMode = SmoothingMode.None;
        var y = Padding.Top;
        var heights = GetRowHeights();
        for (var i = 0; i < heights.Length - 1; i++)
        {
            y += heights[i];
            if (heights[i] > 0 && heights[i + 1] > 0) e.Graphics.DrawLine(line, Padding.Left, y, Width - Padding.Right, y);
        }
    }
}

internal enum Mood { Good, Waiting, Attention, Bad, Off, Recording }

/// <summary>State as colour and shape; the text next to it says the same.</summary>
internal sealed class StatusBadge : Control
{
    public StatusBadge()
    {
        TabStop = false;
        AccessibleRole = AccessibleRole.Graphic;
        SetStyle(ControlStyles.Selectable, false);
        DoubleBuffered = true;
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Mood Mood { get; set { if (field == value) return; field = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var (color, icon) = Mood switch
        {
            Mood.Good => (WindowTheme.Good, "check-circle-fill"),
            Mood.Waiting => (WindowTheme.Waiting, "clock-fill"),
            Mood.Attention => (WindowTheme.Waiting, "warning-fill"),
            Mood.Bad => (WindowTheme.Bad, "warning-circle-fill"),
            Mood.Recording => (WindowTheme.Bad, "record-fill"),
            _ => (WindowTheme.Muted, "minus-circle-fill"),
        };
        Phosphor.DrawFitted(e.Graphics, icon, ClientRectangle, color);
    }
}

/// <summary>A key drawn like the key on the keyboard.</summary>
internal static class KeyShape
{
    public static Size Measure(string key, Control owner) => new(
        Math.Max(owner.LogicalToDeviceUnits(26), TextRenderer.MeasureText(key, WindowTheme.Small, Size.Empty, TextFormatFlags.NoPadding).Width + owner.LogicalToDeviceUnits(14)),
        owner.LogicalToDeviceUnits(24));

    public static void Draw(Graphics graphics, string key, Rectangle bounds, Control owner, Color back, Color ink, Color edge)
    {
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var radius = owner.LogicalToDeviceUnits(4);
        // The darker lower edge is the side of the key cap.
        using (var side = RoundedShape.Create(new RectangleF(bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1), radius))
        using (var brush = new SolidBrush(edge)) graphics.FillPath(brush, side);
        using (var top = RoundedShape.Create(new RectangleF(bounds.X + 1, bounds.Y + 1, bounds.Width - 3, bounds.Height - 3 - owner.LogicalToDeviceUnits(1)), radius - 1))
        using (var brush = new SolidBrush(back)) graphics.FillPath(brush, top);
        TextRenderer.DrawText(graphics, key, WindowTheme.Small, new Rectangle(bounds.X, bounds.Y - 1, bounds.Width, bounds.Height), ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}

/// <summary>A native button with its own painting, so screen readers and the keyboard see an ordinary button.</summary>
internal sealed class ActionButton : Button
{
    private bool hovered;
    private bool pressed;

    public ActionButton()
    {
        Font = WindowTheme.Body;
        Margin = new Padding(0, 0, 8, 8);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        // Any other style hands the painting back to Windows in dark mode.
        FlatStyle = FlatStyle.Flat;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    /// <summary>The one main action of a page.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Primary { get; init; }

    /// <summary>A second, quieter line, also given to screen readers as the description.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Detail
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            AccessibleDescription = value;
            Invalidate();
        }
    } = "";

    /// <summary>A key drawn at the right edge. The spoken description has the full combination.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string KeyText { get; init; } = "";

    /// <summary>An icon in front of the text.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Symbol { get; init; } = "";

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.HidePrefix | (KeyText.Length > 0 ? TextFormatFlags.NoPadding : 0));
        var detail = Detail.Length == 0 ? Size.Empty : TextRenderer.MeasureText(Detail, WindowTheme.Small);
        var width = KeyText.Length > 0
            ? text.Width + KeyShape.Measure(KeyText, this).Width + LogicalToDeviceUnits(24)
            : Math.Max(text.Width, detail.Width) + LogicalToDeviceUnits(28);
        var height = KeyText.Length > 0 ? LogicalToDeviceUnits(42)
            : Detail.Length > 0 ? text.Height + detail.Height + LogicalToDeviceUnits(12) : LogicalToDeviceUnits(32);
        if (Symbol.Length > 0) width += LogicalToDeviceUnits(Large ? 30 : 24);
        return new(Math.Max(width, MinimumSize.Width), Math.Max(height, MinimumSize.Height));
    }

    // The large buttons start at the left edge, the plain ones are centred.
    private bool Large => KeyText.Length > 0 || Detail.Length > 0;

    protected override void OnMouseEnter(EventArgs e) { hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hovered = pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics;
        graphics.Clear(Parent?.BackColor ?? WindowTheme.Page);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var filled = Primary && Enabled;
        var back = filled ? pressed ? WindowTheme.AccentPressed : hovered ? WindowTheme.AccentHover : WindowTheme.Accent
            : !Enabled ? Parent?.BackColor ?? WindowTheme.Page
            : pressed ? WindowTheme.Pressed : hovered ? WindowTheme.Hover : WindowTheme.Field;
        var ink = filled ? WindowTheme.AccentText
            : Enabled ? WindowTheme.Ink : WindowTheme.UsesSystemColors ? SystemColors.GrayText : WindowTheme.Muted;
        var focused = Focused && Enabled;
        using (var shape = RoundedShape.Create(new RectangleF(focused ? 1 : 0.5F, focused ? 1 : 0.5F, Width - (focused ? 3 : 1.5F), Height - (focused ? 3 : 1.5F)), LogicalToDeviceUnits(5)))
        using (var fill = new SolidBrush(back))
        using (var border = new Pen(filled && !focused ? back : focused || pressed ? WindowTheme.Accent : Enabled ? WindowTheme.Edge : WindowTheme.Line, focused ? LogicalToDeviceUnits(2) : 1))
        {
            graphics.FillPath(fill, shape);
            graphics.DrawPath(border, shape);
        }
        if (focused && filled)
        {
            // On a filled button the ring needs its own contrast.
            using var ring = RoundedShape.Create(new RectangleF(4, 4, Width - 9, Height - 9), LogicalToDeviceUnits(3));
            using var pen = new Pen(WindowTheme.AccentText, LogicalToDeviceUnits(1));
            graphics.DrawPath(pen, ring);
        }

        var prefix = ShowKeyboardCues ? TextFormatFlags.Default : TextFormatFlags.HidePrefix;
        var tint = !Enabled || Primary || WindowTheme.UsesSystemColors ? ink : WindowTheme.Symbol;
        if (!Large)
        {
            var bounds = ClientRectangle;
            if (Symbol.Length > 0)
            {
                var (icon, gap) = (LogicalToDeviceUnits(18), LogicalToDeviceUnits(6));
                var width = icon + gap + TextRenderer.MeasureText(graphics, Text, Font, Size.Empty, TextFormatFlags.HidePrefix | TextFormatFlags.NoPadding).Width;
                var start = Math.Max(LogicalToDeviceUnits(10), (Width - width) / 2);
                Phosphor.Draw(graphics, Symbol, Phosphor.Place(start, icon, Height), tint);
                bounds = new Rectangle(start + icon + gap, 0, Width - start - icon - gap, Height);
            }
            TextRenderer.DrawText(graphics, Text, Font, bounds, ink, prefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
                | (Symbol.Length > 0 ? TextFormatFlags.Left | TextFormatFlags.NoPadding : TextFormatFlags.HorizontalCenter));
            return;
        }
        var pad = LogicalToDeviceUnits(10);
        var left = pad;
        if (Symbol.Length > 0)
        {
            var icon = LogicalToDeviceUnits(22);
            Phosphor.Draw(graphics, Symbol, Phosphor.Place(left, icon, Height), tint);
            left += icon + LogicalToDeviceUnits(8);
        }
        if (KeyText.Length > 0)
        {
            var size = KeyShape.Measure(KeyText, this);
            var cap = new Rectangle(new Point(Width - pad - size.Width, (Height - size.Height) / 2), size);
            KeyShape.Draw(graphics, KeyText, cap, this, WindowTheme.Page, WindowTheme.Ink, WindowTheme.Edge);
            TextRenderer.DrawText(graphics, Text, Font, new Rectangle(left, 0, cap.X - left, Height), ink,
                prefix | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            return;
        }
        var height = TextRenderer.MeasureText(Text, Font).Height;
        var top = (Height - height - TextRenderer.MeasureText(Detail, WindowTheme.Small).Height) / 2;
        TextRenderer.DrawText(graphics, Text, Font, new Rectangle(left, top, Width - left - pad, height), ink,
            prefix | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(graphics, Detail, WindowTheme.Small, new Rectangle(left, top + height, Width - left - pad, Height - top - height),
            Enabled && !WindowTheme.UsesSystemColors ? WindowTheme.Muted : ink, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
    }
}

/// <summary>The page list, painted as a road sign. It stays a native list box: arrow keys change the page.</summary>
internal sealed class NavigationList : ListBox
{
    /// <summary>One icon per entry; screen readers only get the text.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public IReadOnlyList<string> Icons { get; init; } = [];

    public NavigationList()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        BorderStyle = BorderStyle.None;
        Font = WindowTheme.Navigation;
        BackColor = WindowTheme.Sign;
        ForeColor = WindowTheme.SignText;
        IntegralHeight = false;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ItemHeight = LogicalToDeviceUnits(42);
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var selected = (e.State & DrawItemState.Selected) != 0;
        using (var back = new SolidBrush(WindowTheme.Sign)) e.Graphics.FillRectangle(back, e.Bounds);
        var plate = Rectangle.Inflate(e.Bounds, 0, -LogicalToDeviceUnits(2));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (selected)
        {
            using var shape = RoundedShape.Create(new RectangleF(plate.X, plate.Y, plate.Width - 1, plate.Height - 1), LogicalToDeviceUnits(5));
            using var fill = new SolidBrush(WindowTheme.SignSelected);
            e.Graphics.FillPath(fill, shape);
            if (Focused)
            {
                using var inner = RoundedShape.Create(new RectangleF(plate.X + 3, plate.Y + 3, plate.Width - 7, plate.Height - 7), LogicalToDeviceUnits(3));
                using var pen = new Pen(WindowTheme.SignSelectedText, LogicalToDeviceUnits(2));
                e.Graphics.DrawPath(pen, inner);
            }
        }
        var ink = selected ? WindowTheme.SignSelectedText : WindowTheme.SignText;
        var indent = LogicalToDeviceUnits(44);
        if (e.Index < Icons.Count)
        {
            // The filled form marks the open page a second time, without relying on colour.
            var size = LogicalToDeviceUnits(22);
            Phosphor.Draw(e.Graphics, selected ? Icons[e.Index] + "-fill" : Icons[e.Index],
                new RectangleF(plate.X + (indent - size) / 2, plate.Y + (plate.Height - size) / 2, size, size), ink);
        }
        plate.X += indent;
        plate.Width -= indent;
        TextRenderer.DrawText(e.Graphics, Items[e.Index]!.ToString(), Font, plate, ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
}

/// <summary>The blue panel with the thin white inner border of a German motorway sign.</summary>
internal sealed class SignPanel : Panel
{
    public SignPanel()
    {
        BackColor = WindowTheme.Sign;
        DoubleBuffered = true;
        ResizeRedraw = true;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var inset = LogicalToDeviceUnits(8);
        using var shape = RoundedShape.Create(new RectangleF(inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1), LogicalToDeviceUnits(9));
        using var pen = new Pen(WindowTheme.SignText, LogicalToDeviceUnits(2));
        e.Graphics.DrawPath(pen, shape);
    }
}

/// <summary>A titled group. Screen readers announce its name when focus enters it.</summary>
internal sealed class SectionPanel : TableLayoutPanel
{
    public SectionPanel(string title, string symbol = "")
    {
        AccessibleName = title;
        AccessibleRole = AccessibleRole.Grouping;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        ColumnCount = 1;
        ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Dock = DockStyle.Top;
        Margin = new Padding(0, 0, 0, 24);
        Controls.Add(new Caption { Text = title, Symbol = symbol, Font = WindowTheme.Section, Margin = new Padding(0, 0, 0, 8) });
    }
}

internal static class WindowParts
{
    public static Caption Note(string text) => new() { Text = text, ForeColor = WindowTheme.Muted, Margin = new Padding(0, 0, 0, 10) };

    // The window is never narrower than the longest row, so nothing has to wrap.
    public static TableLayoutPanel Row(params Control[] controls)
    {
        var row = new TableLayoutPanel { AutoSize = true, ColumnCount = controls.Length, RowCount = 1, Margin = Padding.Empty };
        foreach (var control in controls)
        {
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(control);
        }
        return row;
    }

    /// <summary>Equal columns that end flush with everything else on the page.</summary>
    public static TableLayoutPanel Grid(int columns, params Control[] controls)
    {
        const int gap = 12;
        var grid = new TableLayoutPanel { ColumnCount = columns, AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
        for (var i = 0; i < columns; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
        for (var i = 0; i < controls.Length; i++)
        {
            var column = i % columns;
            controls[i].Dock = DockStyle.Fill;
            controls[i].Margin = new Padding(gap * column / columns, i < columns ? 0 : gap, gap * (columns - 1 - column) / columns, 0);
            grid.Controls.Add(controls[i]);
        }
        return grid;
    }
}
