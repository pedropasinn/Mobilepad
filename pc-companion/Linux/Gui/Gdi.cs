using System.Drawing;
using A = Avalonia;
using AM = Avalonia.Media;

namespace Mobilepad.Companion.Gui;

// A small stand-in for the parts of GDI+ and TextRenderer the Windows companion paints with, drawn
// through Avalonia. It lets the Linux window keep the Windows paint code almost line for line, so the
// two companions look the same and a change to one is easy to carry to the other.

[Flags]
public enum TextFormatFlags
{
    Default = 0,
    HorizontalCenter = 1,
    Right = 2,
    VerticalCenter = 4,
    SingleLine = 8,
    WordBreak = 16,
    EndEllipsis = 32,
    NoPadding = 0,
    NoPrefix = 0,
    PreserveGraphicsClipping = 0,
}

public enum Weight { Regular, Bold }

public enum DashStyle { Solid, Dash }

public enum LineJoin { Miter, Round }

public sealed class Font(string family, float px, Weight style = Weight.Regular) : IDisposable
{
    public string Family { get; } = family;
    public float Size { get; } = px;
    public Weight Style { get; } = style;

    private AM.Typeface? _typeface;
    internal AM.Typeface Typeface => _typeface ??= new AM.Typeface(new AM.FontFamily(Family), AM.FontStyle.Normal,
        Style == Weight.Bold ? AM.FontWeight.Bold : AM.FontWeight.Normal);

    public void Dispose() { }
}

public abstract class Brush : IDisposable
{
    internal abstract AM.IBrush ToAvalonia();
    public void Dispose() { }
}

public sealed class SolidBrush(Color color) : Brush
{
    internal override AM.IBrush ToAvalonia() => new AM.SolidColorBrush(Gdi.C(color));
}

/// <summary>Two-colour gradient across a rectangle; 90° runs top to bottom, 0° left to right (as in GDI+).</summary>
public sealed class LinearGradientBrush(RectangleF rect, Color from, Color to, float angle) : Brush
{
    public LinearGradientBrush(Rectangle rect, Color from, Color to, float angle) : this((RectangleF)rect, from, to, angle) { }

    internal override AM.IBrush ToAvalonia()
    {
        bool vertical = Math.Abs(angle - 90) < 45;
        var start = new A.Point(rect.X, rect.Y);
        var end = vertical ? new A.Point(rect.X, rect.Bottom) : new A.Point(rect.Right, rect.Y);
        return new AM.LinearGradientBrush
        {
            StartPoint = new A.RelativePoint(start, A.RelativeUnit.Absolute),
            EndPoint = new A.RelativePoint(end, A.RelativeUnit.Absolute),
            GradientStops = { new AM.GradientStop(Gdi.C(from), 0), new AM.GradientStop(Gdi.C(to), 1) },
        };
    }
}

public sealed class Pen : IDisposable
{
    private readonly Brush _brush;
    public float Width { get; }
    public DashStyle DashStyle { get; set; }
    public LineJoin LineJoin { get; set; }

    public Pen(Color color, float width = 1f) : this(new SolidBrush(color), width) { }

    public Pen(Brush brush, float width = 1f)
    {
        _brush = brush;
        Width = width;
    }

    internal AM.IPen ToAvalonia() => new AM.Pen(_brush.ToAvalonia(), Width,
        DashStyle == DashStyle.Dash ? new AM.DashStyle([3, 3], 0) : null,
        AM.PenLineCap.Flat, LineJoin == LineJoin.Round ? AM.PenLineJoin.Round : AM.PenLineJoin.Miter);

    public void Dispose() { }
}

/// <summary>Figures made of straight lines, rounded rectangles and ellipses: all the companion draws.</summary>
public sealed class GraphicsPath : IDisposable
{
    private readonly List<Action<AM.StreamGeometryContext>> _ops = [];
    private bool _open;
    private PointF _last;

    private void LineTo(AM.StreamGeometryContext c, PointF p) => c.LineTo(new A.Point(p.X, p.Y));

    public void AddLines(PointF[] points)
    {
        foreach (var p in points) AddPoint(p);
    }

    public void AddLine(PointF a, PointF b)
    {
        AddPoint(a);
        AddPoint(b);
    }

    private void AddPoint(PointF p)
    {
        if (!_open)
        {
            _ops.Add(c => c.BeginFigure(new A.Point(p.X, p.Y), true));
            _open = true;
        }
        else if (p != _last)
        {
            _ops.Add(c => LineTo(c, p));
        }
        _last = p;
    }

    /// <summary>Cubic Bézier from the current point (or from <paramref name="start"/> on a new figure).</summary>
    public void AddBezier(PointF start, PointF c1, PointF c2, PointF end)
    {
        AddPoint(start);
        _ops.Add(c => c.CubicBezierTo(new A.Point(c1.X, c1.Y), new A.Point(c2.X, c2.Y), new A.Point(end.X, end.Y)));
        _last = end;
    }

    public void CloseFigure()
    {
        if (!_open) return;
        _ops.Add(c => c.EndFigure(true));
        _open = false;
    }

    public void AddRectangle(RectangleF r)
    {
        CloseFigure();
        AddLines([new(r.X, r.Y), new(r.Right, r.Y), new(r.Right, r.Bottom), new(r.X, r.Bottom)]);
        CloseFigure();
    }

    /// <summary>Rectangle with circular corners of the given radius.</summary>
    public void AddRoundedRectangle(RectangleF r, float radius)
    {
        CloseFigure();
        radius = Math.Max(0, Math.Min(radius, Math.Min(r.Width, r.Height) / 2));
        if (radius < 0.5f)
        {
            AddRectangle(r);
            return;
        }
        var size = new A.Size(radius, radius);
        _ops.Add(c =>
        {
            c.BeginFigure(new A.Point(r.X + radius, r.Y), true);
            c.LineTo(new A.Point(r.Right - radius, r.Y));
            c.ArcTo(new A.Point(r.Right, r.Y + radius), size, 0, false, AM.SweepDirection.Clockwise);
            c.LineTo(new A.Point(r.Right, r.Bottom - radius));
            c.ArcTo(new A.Point(r.Right - radius, r.Bottom), size, 0, false, AM.SweepDirection.Clockwise);
            c.LineTo(new A.Point(r.X + radius, r.Bottom));
            c.ArcTo(new A.Point(r.X, r.Bottom - radius), size, 0, false, AM.SweepDirection.Clockwise);
            c.LineTo(new A.Point(r.X, r.Y + radius));
            c.ArcTo(new A.Point(r.X + radius, r.Y), size, 0, false, AM.SweepDirection.Clockwise);
            c.EndFigure(true);
        });
    }

    public void AddEllipse(float x, float y, float w, float h)
    {
        CloseFigure();
        var size = new A.Size(w / 2, h / 2);
        _ops.Add(c =>
        {
            c.BeginFigure(new A.Point(x, y + h / 2), true);
            c.ArcTo(new A.Point(x + w, y + h / 2), size, 0, false, AM.SweepDirection.Clockwise);
            c.ArcTo(new A.Point(x, y + h / 2), size, 0, false, AM.SweepDirection.Clockwise);
            c.EndFigure(true);
        });
    }

    internal AM.Geometry ToGeometry()
    {
        var g = new AM.StreamGeometry();
        using (var c = g.Open())
        {
            foreach (var op in _ops) op(c);
            if (_open) c.EndFigure(false);
        }
        return g;
    }

    public void Dispose() { }
}

/// <summary>GDI+-like drawing on an Avalonia DrawingContext, in device-independent pixels.</summary>
public sealed class Graphics(AM.DrawingContext context)
{
    internal AM.DrawingContext Context => context;

    public void FillPath(Brush brush, GraphicsPath path) => context.DrawGeometry(brush.ToAvalonia(), null, path.ToGeometry());

    public void DrawPath(Pen pen, GraphicsPath path) => context.DrawGeometry(null, pen.ToAvalonia(), path.ToGeometry());

    public void FillRectangle(Brush brush, float x, float y, float w, float h) =>
        context.DrawRectangle(brush.ToAvalonia(), null, new A.Rect(x, y, Math.Max(0, w), Math.Max(0, h)));

    public void FillRectangle(Brush brush, Rectangle r) => FillRectangle(brush, r.X, r.Y, r.Width, r.Height);

    public void FillEllipse(Brush brush, float x, float y, float w, float h) =>
        context.DrawEllipse(brush.ToAvalonia(), null, new A.Rect(x, y, Math.Max(0, w), Math.Max(0, h)));

    public void DrawLine(Pen pen, float x1, float y1, float x2, float y2) =>
        context.DrawLine(pen.ToAvalonia(), new A.Point(x1, y1), new A.Point(x2, y2));

    public void DrawLines(Pen pen, PointF[] points)
    {
        if (points.Length < 2) return;
        var path = new GraphicsPath();
        path.AddLines(points);
        context.DrawGeometry(null, pen.ToAvalonia(), path.ToGeometry());
    }

    /// <summary>Clips everything drawn until the returned handle is disposed.</summary>
    /// <summary>Everything drawn until disposed is this opaque (0..1).</summary>
    public IDisposable Opacity(double value) => context.PushOpacity(value);

    /// <summary>Clip that lets the last <paramref name="fade"/> pixels at the bottom fade out.</summary>
    public IDisposable ClipFading(Rectangle r, int fade)
    {
        var mask = new AM.LinearGradientBrush { StartPoint = new A.RelativePoint(0, 0, A.RelativeUnit.Relative), EndPoint = new A.RelativePoint(0, 1, A.RelativeUnit.Relative) };
        mask.GradientStops.Add(new AM.GradientStop(AM.Colors.White, Math.Max(0, 1 - (double)fade / Math.Max(1, r.Height))));
        mask.GradientStops.Add(new AM.GradientStop(AM.Colors.Transparent, 1));
        return context.PushOpacityMask(mask, new A.Rect(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height)));
    }

    /// <summary>What <paramref name="paint"/> draws, kept as an image at the screen's scale.</summary>
    public AM.Imaging.RenderTargetBitmap Picture(SizeF size, double scaling, Action<Graphics> paint)
    {
        var pixels = new A.PixelSize(Math.Max(1, (int)Math.Ceiling(size.Width * scaling)), Math.Max(1, (int)Math.Ceiling(size.Height * scaling)));
        // At 96 dpi, with the scale applied here: a picture with its own dpi was drawn enlarged on screens not at 100%.
        var picture = new AM.Imaging.RenderTargetBitmap(pixels);
        using var drawing = picture.CreateDrawingContext();
        using var scaled = drawing.PushTransform(A.Matrix.CreateScale(scaling, scaling));
        paint(new Graphics(drawing));
        return picture;
    }

    /// <summary>Draws what <see cref="Picture"/> kept, made for the same <paramref name="scaling"/>.</summary>
    public void DrawPicture(AM.Imaging.RenderTargetBitmap picture, double scaling) =>
        context.DrawImage(picture, new A.Rect(picture.Size), new A.Rect(0, 0, picture.Size.Width / scaling, picture.Size.Height / scaling));

    public IDisposable Clip(GraphicsPath path) => context.PushGeometryClip(path.ToGeometry());

    public IDisposable Clip(Rectangle r) => context.PushClip(new A.Rect(r.X, r.Y, Math.Max(0, r.Width), Math.Max(0, r.Height)));

    public IDisposable ClipTo(Rectangle r) => Clip(r);

    /// <summary>Radial glow, fading from the centre with GDI+'s soft blend curve of the Windows backdrop.</summary>
    public void Glow(PointF center, float radius, Color color, int alpha)
    {
        // Blend factors 1, .75, .38, .12, 0 at 0, ¼, ½, ¾ and the full radius.
        (double Offset, double Factor)[] stops = [(0, 1), (0.25, 0.75), (0.5, 0.38), (0.75, 0.12), (1, 0)];
        var brush = new AM.RadialGradientBrush
        {
            Center = new A.RelativePoint(0.5, 0.5, A.RelativeUnit.Relative),
            GradientOrigin = new A.RelativePoint(0.5, 0.5, A.RelativeUnit.Relative),
            RadiusX = new A.RelativeScalar(0.5, A.RelativeUnit.Relative),
            RadiusY = new A.RelativeScalar(0.5, A.RelativeUnit.Relative),
        };
        foreach (var (offset, factor) in stops)
            brush.GradientStops.Add(new AM.GradientStop(AM.Color.FromArgb((byte)Math.Round(alpha * factor), color.R, color.G, color.B), offset));
        context.DrawEllipse(brush, null, new A.Rect(center.X - radius, center.Y - radius, radius * 2, radius * 2));
    }
}

public static class TextRenderer
{
    private static AM.TextFormatting.TextLayout Layout(string text, Font font, float maxWidth, Color color, TextFormatFlags flags)
    {
        bool wrap = flags.HasFlag(TextFormatFlags.WordBreak) && !flags.HasFlag(TextFormatFlags.SingleLine);
        var alignment = flags.HasFlag(TextFormatFlags.Right) ? AM.TextAlignment.Right :
            flags.HasFlag(TextFormatFlags.HorizontalCenter) ? AM.TextAlignment.Center : AM.TextAlignment.Left;
        return new AM.TextFormatting.TextLayout(text, font.Typeface, font.Size, new AM.SolidColorBrush(Gdi.C(color)),
            alignment, wrap ? AM.TextWrapping.Wrap : AM.TextWrapping.NoWrap,
            flags.HasFlag(TextFormatFlags.EndEllipsis) ? AM.TextTrimming.CharacterEllipsis : AM.TextTrimming.None,
            maxWidth: float.IsInfinity(maxWidth) || maxWidth <= 0 ? double.PositiveInfinity : maxWidth);
    }

    public static void DrawText(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags flags = 0)
    {
        if (string.IsNullOrEmpty(text) || r.Width <= 0) return;
        bool aligned = (flags & (TextFormatFlags.Right | TextFormatFlags.HorizontalCenter)) != 0;
        bool limit = aligned || flags.HasFlag(TextFormatFlags.EndEllipsis) || flags.HasFlag(TextFormatFlags.WordBreak);
        using var layout = Layout(text, font, limit ? r.Width : float.PositiveInfinity, color, flags);
        double y = flags.HasFlag(TextFormatFlags.VerticalCenter) ? r.Y + (r.Height - layout.Height) / 2 : r.Y;
        // Wrapped text stays inside its box, as TextRenderer clips it there.
        using (flags.HasFlag(TextFormatFlags.WordBreak) ? g.Clip(r) : null)
            layout.Draw(g.Context, new A.Point(r.X, y));
    }

    public static Size MeasureText(string text, Font font, Size proposed, TextFormatFlags flags = 0)
    {
        if (string.IsNullOrEmpty(text)) text = " ";
        using var layout = Layout(text, font, proposed.Width >= int.MaxValue / 2 ? float.PositiveInfinity : proposed.Width, Color.White, flags);
        return new Size((int)Math.Ceiling(layout.WidthIncludingTrailingWhitespace), (int)Math.Ceiling(layout.Height));
    }
}

public static class ControlPaint
{
    public static Color Light(Color c, float amount) => Color.FromArgb(c.A,
        (int)(c.R + (255 - c.R) * amount), (int)(c.G + (255 - c.G) * amount), (int)(c.B + (255 - c.B) * amount));

    public static Color Dark(Color c, float amount) => Color.FromArgb(c.A,
        (int)(c.R * (1 - amount)), (int)(c.G * (1 - amount)), (int)(c.B * (1 - amount)));
}

public static class Gdi
{
    public static AM.Color C(Color c) => AM.Color.FromArgb(c.A, c.R, c.G, c.B);
}
