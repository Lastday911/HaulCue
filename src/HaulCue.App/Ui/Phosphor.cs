using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace HaulCue.App;

/// <summary>
/// The Phosphor icons in Ui/Icons, embedded as the unchanged original files. They only decorate:
/// every icon stands next to a text that says the same, and screen readers never get to know them.
/// </summary>
internal static partial class Phosphor
{
    private static readonly ConcurrentDictionary<string, PathData> Shapes = new(StringComparer.Ordinal);

    /// <summary>Draws the icon in its own square, so different icons keep their balance to each other.</summary>
    public static void Draw(Graphics graphics, string name, RectangleF bounds, Color color)
    {
        using var shape = Load(name);
        Fill(graphics, shape, new RectangleF(0, 0, 256, 256), bounds, color);
    }

    /// <summary>Draws the icon as large as the bounds allow, for icons that stand alone as a badge.</summary>
    public static void DrawFitted(Graphics graphics, string name, RectangleF bounds, Color color)
    {
        using var shape = Load(name);
        Fill(graphics, shape, shape.GetBounds(), bounds, color);
    }

    /// <summary>A square of the given size at the left edge, centred vertically.</summary>
    public static RectangleF Place(int left, int size, int height) => new(left, (height - size) / 2, size, size);

    internal static GraphicsPath Load(string name)
    {
        var data = Shapes.GetOrAdd(name, static key =>
        {
            using var stream = typeof(Phosphor).Assembly.GetManifestResourceStream($"Icons.{key}.svg")
                ?? throw new InvalidOperationException($"Icon '{key}' is not embedded.");
            using var path = Read(XDocument.Load(stream));
            return path.PathData;
        });
        return new GraphicsPath(data.Points!, data.Types!, FillMode.Winding);
    }

    private static void Fill(Graphics graphics, GraphicsPath shape, RectangleF source, RectangleF bounds, Color color)
    {
        var scale = Math.Min(bounds.Width / source.Width, bounds.Height / source.Height);
        using var matrix = new Matrix(scale, 0, 0, scale,
            bounds.X + (bounds.Width - source.Width * scale) / 2 - source.X * scale,
            bounds.Y + (bounds.Height - source.Height * scale) / 2 - source.Y * scale);
        shape.Transform(matrix);
        var (smoothing, offset) = (graphics.SmoothingMode, graphics.PixelOffsetMode);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.Half;
        using var brush = new SolidBrush(color);
        graphics.FillPath(brush, shape);
        (graphics.SmoothingMode, graphics.PixelOffsetMode) = (smoothing, offset);
    }

    private static GraphicsPath Read(XDocument image)
    {
        var result = new GraphicsPath(FillMode.Winding);
        foreach (var element in image.Root!.Elements())
        {
            switch (element.Name.LocalName)
            {
                case "path": AddPath(result, element.Attribute("d")!.Value); break;
                case "circle":
                    float Value(string name) => float.Parse(element.Attribute(name)!.Value, CultureInfo.InvariantCulture);
                    var radius = Value("r");
                    result.StartFigure();
                    result.AddEllipse(Value("cx") - radius, Value("cy") - radius, radius * 2, radius * 2);
                    break;
                default: throw new NotSupportedException($"SVG element '{element.Name.LocalName}'.");
            }
        }
        return result;
    }

    // The part of the SVG path language that the icons use. Anything else fails in the tests, not silently.
    private static void AddPath(GraphicsPath target, string text)
    {
        PointF current = default, start = default, control = default;
        foreach (Match part in Command().Matches(text))
        {
            var command = part.Value[0];
            var relative = char.IsLower(command);
            var numbers = Number().Matches(part.Value[1..]).Select(x => float.Parse(x.Value, CultureInfo.InvariantCulture)).ToArray();
            PointF At(int i) => relative ? new(current.X + numbers[i], current.Y + numbers[i + 1]) : new(numbers[i], numbers[i + 1]);
            var kind = char.ToUpperInvariant(command);
            var step = kind switch { 'M' or 'L' => 2, 'H' or 'V' => 1, 'C' => 6, 'S' => 4, 'A' => 7, 'Z' => 0, _ => throw new NotSupportedException($"SVG path command '{command}'.") };
            if (step == 0 ? numbers.Length != 0 : numbers.Length == 0 || numbers.Length % step != 0) throw new FormatException($"SVG path command '{part.Value}'.");
            if (kind == 'Z')
            {
                target.CloseFigure();
                control = current = start;
                continue;
            }
            for (var i = 0; i < numbers.Length; i += step)
            {
                var from = current;
                switch (kind)
                {
                    case 'M' when i == 0:
                        target.StartFigure();
                        start = control = current = At(0);
                        continue;
                    case 'M' or 'L': current = At(i); break;
                    case 'H': current = current with { X = numbers[i] + (relative ? current.X : 0) }; break;
                    case 'V': current = current with { Y = numbers[i] + (relative ? current.Y : 0) }; break;
                    case 'A':
                        var end = At(i + 5);
                        AddArc(target, from, end, numbers[i], numbers[i + 1], numbers[i + 2], numbers[i + 3] != 0, numbers[i + 4] != 0);
                        control = current = end;
                        continue;
                    default:
                        var first = kind == 'C' ? At(i) : new PointF(2 * from.X - control.X, 2 * from.Y - control.Y);
                        var second = At(i + step - 4);
                        var last = At(i + step - 2);
                        target.AddBezier(from, first, second, last);
                        (control, current) = (second, last);
                        continue;
                }
                target.AddLine(from, current);
                control = current;
            }
        }
    }

    // SVG 2, appendix B.2.4: from the two end points to the centre of the ellipse.
    private static void AddArc(GraphicsPath target, PointF from, PointF to, float radiusX, float radiusY, float rotation, bool large, bool sweep)
    {
        if (from == to) return;
        if (rotation != 0 && radiusX != radiusY) throw new NotSupportedException("Rotated ellipses.");
        double rx = Math.Abs(radiusX), ry = Math.Abs(radiusY);
        if (rx == 0 || ry == 0) { target.AddLine(from, to); return; }
        double x = (from.X - to.X) / 2.0, y = (from.Y - to.Y) / 2.0;
        var stretch = x * x / (rx * rx) + y * y / (ry * ry);
        if (stretch > 1) { rx *= Math.Sqrt(stretch); ry *= Math.Sqrt(stretch); }
        var below = rx * rx * y * y + ry * ry * x * x;
        var factor = Math.Sqrt(Math.Max(0, (rx * rx * ry * ry - below) / below)) * (large == sweep ? -1 : 1);
        double cx = factor * rx * y / ry, cy = -factor * ry * x / rx;
        var begin = Math.Atan2((y - cy) / ry, (x - cx) / rx);
        var angle = Math.Atan2((-y - cy) / ry, (-x - cx) / rx) - begin;
        if (sweep && angle < 0) angle += 2 * Math.PI;
        if (!sweep && angle > 0) angle -= 2 * Math.PI;
        const double degrees = 180 / Math.PI;
        target.AddArc((float)(cx + (from.X + to.X) / 2.0 - rx), (float)(cy + (from.Y + to.Y) / 2.0 - ry), (float)(rx * 2), (float)(ry * 2),
            (float)(begin * degrees), (float)(angle * degrees));
    }

    [GeneratedRegex("[A-Za-z][^A-Za-z]*")] private static partial Regex Command();
    [GeneratedRegex(@"-?(?:\d+\.?\d*|\.\d+)")] private static partial Regex Number();
}
