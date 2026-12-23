using System.Drawing;
using Avalonia.Input;
using A = Avalonia;
using AC = Avalonia.Controls;

namespace Mobilepad.Companion.Gui;

/// <summary>Palette of the redesigned Android app (deep indigo, glass panels, violet accent), as on Windows.</summary>
internal static class Palette
{
    public static readonly Color Background = Color.FromArgb(0x0C, 0x0A, 0x18);
    public static readonly Color BackgroundLow = Color.FromArgb(0x09, 0x07, 0x13);
    public static readonly Color GlowViolet = Color.FromArgb(0x7B, 0x3F, 0xF2);
    public static readonly Color GlowTeal = Color.FromArgb(0x00, 0xA3, 0xB8);

    public static readonly Color Text = Color.FromArgb(0xF4, 0xF2, 0xFA);
    public static readonly Color Muted = Color.FromArgb(0xB4, 0xAF, 0xC6);
    public static readonly Color Faint = Color.FromArgb(0x7D, 0x78, 0x92);

    public static readonly Color Accent = Color.FromArgb(0x8B, 0x5C, 0xF6);
    public static readonly Color AccentLight = Color.FromArgb(0xB9, 0x9C, 0xFF);
    public static readonly Color PrimaryTop = Color.FromArgb(0x9B, 0x6B, 0xFF);
    public static readonly Color PrimaryBottom = Color.FromArgb(0x6A, 0x2B, 0xE8);
    public static readonly Color Success = Color.FromArgb(0x34, 0xD3, 0x99);
    public static readonly Color Warning = Color.FromArgb(0xF5, 0xB9, 0x4A);
    public static readonly Color Danger = Color.FromArgb(0xF2, 0x6D, 0x6D);

    public static readonly Color Well = Color.FromArgb(0x0A, 0x08, 0x15);

    public static readonly (Color Top, Color Bottom) Violet = (Color.FromArgb(0xC8, 0xB1, 0xFF), Color.FromArgb(0x5B, 0x1B, 0xE0));
    public static readonly (Color Top, Color Bottom) Teal = (Color.FromArgb(0x8F, 0xFF, 0xC8), Color.FromArgb(0x00, 0x80, 0x9A));
    public static readonly (Color Top, Color Bottom) Blue = (Color.FromArgb(0x9C, 0xC8, 0xFF), Color.FromArgb(0x2A, 0x55, 0xE5));
    public static readonly (Color Top, Color Bottom) Orange = (Color.FromArgb(0xFF, 0xC0, 0x8A), Color.FromArgb(0xE2, 0x57, 0x1C));
}

/// <summary>Icon names; drawn as vectors by <see cref="Icons"/>, since Segoe's icon fonts are Windows-only.</summary>
internal static class Glyph
{
    public const string Game = "game";
    public const string Phone = "phone";
    public const string Usb = "usb";
    public const string Devices = "devices";
    public const string Document = "document";
    public const string Copy = "copy";
    public const string Check = "check";
    public const string Clear = "clear";
    public const string Play = "play";
    public const string Stop = "stop";
    public const string Folder = "folder";
    public const string Save = "save";
    public const string Show = "show";
    public const string Compare = "compare";
    public const string Refresh = "refresh";
    public const string Lab = "lab";
    public const string Help = "help";
    public const string Add = "add";
    public const string Language = "language";
}

internal static class Fonts
{
    // The app's own rounded font, bundled, with common Linux fonts behind it for missing characters.
    public const string Display = "avares://mobilepad-companion/Gui/Assets#Nunito, Noto Sans, DejaVu Sans";
    public const string Body = Display;
    public const string Mono = "JetBrainsMono Nerd Font, JetBrains Mono, DejaVu Sans Mono, Noto Sans Mono, monospace";

    public static Font Px(string family, float px, Weight style = Weight.Regular) => new(family, px, style);
}

/// <summary>Line icons on a 24-unit grid, in the spirit of Segoe Fluent Icons.</summary>
internal static class Icons
{
    public static void Draw(Graphics g, string name, RectangleF box, Color color)
    {
        float s = Math.Min(box.Width, box.Height) / 24f;
        float ox = box.X + (box.Width - 24 * s) / 2, oy = box.Y + (box.Height - 24 * s) / 2;
        PointF P(float x, float y) => new(ox + x * s, oy + y * s);
        RectangleF R(float x1, float y1, float x2, float y2) => new(ox + x1 * s, oy + y1 * s, (x2 - x1) * s, (y2 - y1) * s);
        using var pen = new Pen(color, Math.Max(1.2f, 1.9f * s)) { LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);
        void Lines(params PointF[] points) => g.DrawLines(pen, points);
        void Outline(RectangleF r, float radius)
        {
            using var path = new GraphicsPath();
            path.AddRoundedRectangle(r, radius * s);
            g.DrawPath(pen, path);
        }
        void Solid(RectangleF r, float radius)
        {
            using var path = new GraphicsPath();
            path.AddRoundedRectangle(r, radius * s);
            g.FillPath(fill, path);
        }
        void Polygon(params PointF[] points)
        {
            using var path = new GraphicsPath();
            path.AddLines(points);
            path.CloseFigure();
            g.FillPath(fill, path);
        }
        void Dot(float x, float y, float r) => g.FillEllipse(fill, ox + (x - r) * s, oy + (y - r) * s, 2 * r * s, 2 * r * s);

        switch (name)
        {
            case Glyph.Game: // the app icon: D-pad and two buttons
                Solid(R(3, 10, 13, 14), 1);
                Solid(R(6, 7, 10, 17), 1);
                Dot(18, 9.5f, 2.4f);
                Dot(15, 15, 2.4f);
                break;
            case Glyph.Phone:
                Outline(R(7, 2.5f, 17, 21.5f), 2.2f);
                Lines(P(11, 18.5f), P(13, 18.5f));
                break;
            case Glyph.Usb:
                Lines(P(12, 4), P(12, 19));
                Polygon(P(9.5f, 6), P(12, 2), P(14.5f, 6));
                Lines(P(12, 16), P(7, 12.5f), P(7, 9.5f));
                Lines(P(12, 13.5f), P(17, 10.5f), P(17, 8.5f));
                Dot(7, 8.3f, 1.7f);
                Solid(R(15.4f, 5.4f, 18.6f, 8.6f), 0.3f);
                Dot(12, 19.5f, 2.1f);
                break;
            case Glyph.Devices:
                Outline(R(2, 4, 16, 15), 1.5f);
                Lines(P(9, 15), P(9, 19));
                Lines(P(5.5f, 19.5f), P(12.5f, 19.5f));
                Outline(R(17.5f, 8, 22, 19.5f), 1.2f);
                break;
            case Glyph.Document:
                Outline(R(5.5f, 2.5f, 18.5f, 21.5f), 2);
                Lines(P(9, 8.5f), P(15, 8.5f));
                Lines(P(9, 12.5f), P(15, 12.5f));
                Lines(P(9, 16.5f), P(13, 16.5f));
                break;
            case Glyph.Copy:
                Outline(R(8.5f, 8.5f, 20.5f, 20.5f), 2);
                Lines(P(5, 15.5f), P(4.5f, 15.5f), P(4.5f, 4.5f), P(15.5f, 4.5f), P(15.5f, 5));
                break;
            case Glyph.Check:
                Lines(P(4.5f, 12.5f), P(9.5f, 17.5f), P(19.5f, 6.5f));
                break;
            case Glyph.Clear:
                Lines(P(6, 6), P(18, 18));
                Lines(P(18, 6), P(6, 18));
                break;
            case Glyph.Play:
                Polygon(P(7, 4), P(19.5f, 12), P(7, 20));
                break;
            case Glyph.Stop:
                Solid(R(6, 6, 18, 18), 2);
                break;
            case Glyph.Folder:
                Lines(P(2.5f, 19), P(2.5f, 5), P(9, 5), P(11, 7.5f), P(21.5f, 7.5f), P(21.5f, 19), P(2.5f, 19));
                Lines(P(2.5f, 10.5f), P(21.5f, 10.5f));
                break;
            case Glyph.Save:
                Lines(P(12, 3.5f), P(12, 15));
                Lines(P(7, 10), P(12, 15), P(17, 10));
                Lines(P(4.5f, 20), P(19.5f, 20));
                break;
            case Glyph.Show:
            {
                var eye = new List<PointF>();
                for (int i = 0; i <= 24; i++)
                {
                    double a = Math.PI * i / 12;
                    eye.Add(P(12 + 10 * (float)Math.Cos(a), 12 + 5.5f * (float)Math.Sin(a)));
                }
                Lines([.. eye]);
                Dot(12, 12, 3);
                break;
            }
            case Glyph.Compare:
                Lines(P(3.5f, 8), P(18.5f, 8));
                Lines(P(15, 4.5f), P(18.5f, 8), P(15, 11.5f));
                Lines(P(20.5f, 16), P(5.5f, 16));
                Lines(P(9, 12.5f), P(5.5f, 16), P(9, 19.5f));
                break;
            case Glyph.Refresh:
            {
                var arc = new List<PointF>();
                for (int i = 0; i <= 20; i++)
                {
                    double a = (-60 + 300.0 * i / 20) * Math.PI / 180;
                    arc.Add(P(12 + 8 * (float)Math.Cos(a), 12 + 8 * (float)Math.Sin(a)));
                }
                Lines([.. arc]);
                Lines(P(20.5f, 3.5f), P(16, 5.1f), P(19.6f, 8.8f));
                break;
            }
            case Glyph.Lab:
                Lines(P(9.5f, 3), P(9.5f, 9), P(4, 19), P(5.5f, 21), P(18.5f, 21), P(20, 19), P(14.5f, 9), P(14.5f, 3));
                Lines(P(8, 3), P(16, 3));
                Lines(P(6.5f, 15), P(17.5f, 15));
                break;
            case Glyph.Add:
                Lines(P(12, 5), P(12, 19));
                Lines(P(5, 12), P(19, 12));
                break;
            case Glyph.Language: // globe
            {
                foreach (var width in new[] { 9.5f, 4.2f })
                {
                    var ring = new List<PointF>();
                    for (int i = 0; i <= 32; i++)
                    {
                        double a = Math.PI * i / 16;
                        ring.Add(P(12 + width * (float)Math.Cos(a), 12 + 9.5f * (float)Math.Sin(a)));
                    }
                    Lines([.. ring]);
                }
                Lines(P(2.8f, 12), P(21.2f, 12));
                break;
            }
            case Glyph.Help: // question mark in a circle
            {
                var ring = new List<PointF>();
                for (int i = 0; i <= 28; i++)
                {
                    double a = Math.PI * i / 14;
                    ring.Add(P(12 + 9.5f * (float)Math.Cos(a), 12 + 9.5f * (float)Math.Sin(a)));
                }
                Lines([.. ring]);
                Lines(P(9.2f, 9.6f), P(9.6f, 7.8f), P(11, 6.8f), P(13, 6.8f), P(14.4f, 7.8f), P(14.8f, 9.4f), P(14, 10.8f), P(12, 12.2f), P(12, 14));
                Dot(12, 17.2f, 1.2f);
                break;
            }
        }
    }
}

internal static class Draw
{
    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        path.AddRoundedRectangle(r, radius);
        return path;
    }

    /// <summary>Indigo backdrop with a violet glow at the top left and a teal one at the bottom right.</summary>
    public static void Backdrop(Graphics g, Size size)
    {
        var all = new Rectangle(Point.Empty, size);
        using (var baseBrush = new LinearGradientBrush(all, Palette.Background, Palette.BackgroundLow, 90f))
            g.FillRectangle(baseBrush, all);
        g.Glow(new PointF(size.Width * 0.08f, size.Height * 0.02f), Math.Max(size.Width, size.Height) * 0.75f, Palette.GlowViolet, 84);
        g.Glow(new PointF(size.Width * 0.98f, size.Height * 1.02f), Math.Max(size.Width, size.Height) * 0.6f, Palette.GlowTeal, 51);
    }

    /// <summary>Glass panel: translucent white fill, 1 px border that is lighter on top.</summary>
    public static void Glass(Graphics g, Rectangle r, float radius, int fillAlpha = 23)
    {
        using var path = Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), radius);
        using (var fill = new SolidBrush(Color.FromArgb(fillAlpha, Color.White)))
            g.FillPath(fill, path);
        using var border = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2),
            Color.FromArgb(56, Color.White), Color.FromArgb(22, Color.White), 90f);
        using var pen = new Pen(border, 1f);
        g.DrawPath(pen, path);
    }

    public static void Well(Graphics g, Rectangle r, float radius)
    {
        using var path = Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), radius);
        using (var fill = new SolidBrush(Palette.Well))
            g.FillPath(fill, path);
        using var pen = new Pen(Color.FromArgb(28, Color.White), 1f);
        g.DrawPath(pen, path);
    }

    /// <summary>Rounded square with a vertical gradient and a white icon.</summary>
    public static void IconTile(Graphics g, Rectangle r, (Color Top, Color Bottom) hue, string glyph, float iconSize)
    {
        var radius = r.Width * 0.3f;
        using (var path = Rounded(r, radius))
        using (var brush = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), hue.Top, hue.Bottom, 90f))
        {
            g.FillPath(brush, path);
            using var shine = new Pen(Color.FromArgb(70, Color.White), 1f);
            using var inner = Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), radius);
            g.DrawPath(shine, inner);
        }
        Icons.Draw(g, glyph, new RectangleF(r.X + (r.Width - iconSize) / 2f, r.Y + (r.Height - iconSize) / 2f, iconSize, iconSize), Color.White);
    }

    public static void Dot(Graphics g, PointF center, float diameter, Color color)
    {
        using (var halo = new SolidBrush(Color.FromArgb(60, color)))
            g.FillEllipse(halo, center.X - diameter, center.Y - diameter, diameter * 2, diameter * 2);
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, center.X - diameter / 2, center.Y - diameter / 2, diameter, diameter);
    }

    public static void Text(Graphics g, string text, Font font, Rectangle r, Color color, TextFormatFlags extra = 0) =>
        TextRenderer.DrawText(g, text, font, r, color, extra);

    public static Size Measure(string text, Font font, int width = int.MaxValue, TextFormatFlags extra = 0) =>
        TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), extra);
}

/// <summary>A control painted with <see cref="Graphics"/>: the window surfaces and the pill buttons build on it.</summary>
internal abstract class PaintedControl : AC.Control
{
    public override void Render(Avalonia.Media.DrawingContext context) => Paint(new Graphics(context));

    protected abstract void Paint(Graphics g);

    public static void Place(AC.Control c, Rectangle r)
    {
        AC.Canvas.SetLeft(c, r.X);
        AC.Canvas.SetTop(c, r.Y);
        c.Width = Math.Max(0, r.Width);
        c.Height = Math.Max(0, r.Height);
    }
}

/// <summary>Pill button: glass (default) or violet gradient (primary), with hover and pressed states.</summary>
internal sealed class PillButton : PaintedControl
{
    private bool _hover, _pressed;
    private string _text = "";

    public string Text { get => _text; set { _text = value; InvalidateVisual(); } }
    public string Glyph { get; set; } = "";
    public bool Primary { get; set; }
    public Font Font { get; set; } = Fonts.Px(Fonts.Body, 13, Weight.Bold);
    public float IconSize { get; set; } = 13;
    public event Action? Click;

    public PillButton()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        Focusable = true;
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsEnabledProperty) InvalidateVisual();
        };
    }

    /// <summary>Width that fits icon and text at the given height.</summary>
    public int PreferredWidth(int height)
    {
        var text = _text.Length > 0 ? Draw.Measure(_text, Font).Width : 0;
        var icon = Glyph.Length > 0 ? (int)IconSize + (_text.Length > 0 ? height / 4 : 0) : 0;
        return text + icon + height;
    }

    protected override void OnPointerEntered(PointerEventArgs e) { _hover = true; InvalidateVisual(); base.OnPointerEntered(e); }
    protected override void OnPointerExited(PointerEventArgs e) { _hover = false; _pressed = false; InvalidateVisual(); base.OnPointerExited(e); }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _pressed = true;
            InvalidateVisual();
        }
        base.OnPointerPressed(e);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        bool fire = _pressed && _hover && IsEnabled;
        _pressed = false;
        InvalidateVisual();
        base.OnPointerReleased(e);
        if (fire) Click?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && IsEnabled)
        {
            Click?.Invoke();
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void Paint(Graphics g)
    {
        int width = (int)Bounds.Width, height = (int)Bounds.Height;
        if (width <= 0 || height <= 0) return;
        var r = new RectangleF(0.5f, 0.5f, width - 1, height - 1);
        if (_pressed) r.Inflate(-1, -1);
        using var path = Draw.Rounded(r, r.Height / 2);

        if (Primary && IsEnabled)
        {
            var top = _hover ? ControlPaint.Light(Palette.PrimaryTop, 0.2f) : Palette.PrimaryTop;
            var bottom = _pressed ? ControlPaint.Dark(Palette.PrimaryBottom, 0.1f) : Palette.PrimaryBottom;
            using var fill = new LinearGradientBrush(new Rectangle(0, -1, width, height + 2), top, bottom, 90f);
            g.FillPath(fill, path);
            using var pen = new Pen(Color.FromArgb(60, Color.White));
            g.DrawPath(pen, path);
        }
        else
        {
            var alpha = !IsEnabled ? 12 : _pressed ? 14 : _hover ? 38 : 23;
            using var fill = new SolidBrush(Color.FromArgb(alpha, Color.White));
            g.FillPath(fill, path);
            using var pen = new Pen(Color.FromArgb(_hover && IsEnabled ? 70 : 44, Color.White));
            g.DrawPath(pen, path);
        }

        if (IsFocused && IsKeyboardFocusWithin)
        {
            using var ring = Draw.Rounded(new RectangleF(2, 2, width - 5, height - 5), (height - 5) / 2f);
            using var pen = new Pen(Palette.AccentLight, 1.5f);
            g.DrawPath(pen, ring);
        }

        // Icon + text, centred as one group.
        var color = IsEnabled ? Palette.Text : Palette.Faint;
        var textW = _text.Length > 0 ? Draw.Measure(_text, Font).Width : 0;
        var hasIcon = Glyph.Length > 0;
        var gap = hasIcon && _text.Length > 0 ? height / 4 : 0;
        var x = (width - (textW + (hasIcon ? IconSize : 0) + gap)) / 2f;
        if (hasIcon)
        {
            Icons.Draw(g, Glyph, new RectangleF(x, (height - IconSize) / 2f, IconSize, IconSize),
                !IsEnabled ? Palette.Faint : Primary ? Color.White : Palette.AccentLight);
            x += IconSize + gap;
        }
        if (_text.Length > 0)
            Draw.Text(g, _text, Font, new Rectangle((int)x, 0, textW + 2, height), color, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}

/// <summary>Opens files, folders and links with the desktop's default handler.</summary>
internal static class Desktop
{
    public static string? Open(string target)
    {
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("xdg-open") { ArgumentList = { target }, UseShellExecute = false });
            return null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return e.Message;
        }
    }
}
