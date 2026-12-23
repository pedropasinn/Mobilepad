using System.Drawing;

namespace Mobilepad.Companion.Gui;

/// <summary>
/// A live controller moulded like the one on the phone (violet shell, dark buttons set in sockets):
/// held buttons sink and light up, sticks move in their wells and triggers fill. Drawn in a 1000 × 640 design space
/// scaled into the given area; it shows what reaches the virtual pad, which is an Xbox 360 controller.
/// </summary>
internal static class ControllerPainter
{
    private const ushort Up = 0x0001, Down = 0x0002, Left = 0x0004, Right = 0x0008, Start = 0x0010, Back = 0x0020,
        L3 = 0x0040, R3 = 0x0080, LB = 0x0100, RB = 0x0200, Guide = 0x0400, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    private static readonly Color GreenA = Color.FromArgb(0x5B, 0xD6, 0x6E), RedB = Color.FromArgb(0xF0, 0x5D, 0x5D),
        BlueX = Color.FromArgb(0x52, 0x94, 0xF7), YellowY = Color.FromArgb(0xF4, 0xC4, 0x3E);
    // The phone's violet skin (Theme.kt).
    private static readonly Color ShellTop = Color.FromArgb(0x7B, 0x3F, 0xF2), ShellBottom = Color.FromArgb(0x54, 0x19, 0xC2),
        ButtonTop = Color.FromArgb(0x3B, 0x38, 0x43), ButtonBottom = Color.FromArgb(0x0E, 0x0D, 0x12), ButtonHeld = Color.FromArgb(0x4A, 0x45, 0x58),
        Ink = Color.FromArgb(0xC6, 0xBE, 0xE4), Glow = Color.FromArgb(0xD9, 0xC8, 0xFF), Socket = Color.FromArgb(0x22, 0x0A, 0x52);

    // Left half of the shell from the top centre to the bottom centre: (control 1, control 2, end) per curve.
    private static readonly (PointF C1, PointF C2, PointF End)[] HalfShell =
    [
        (new(430, 146), new(392, 134), new(322, 124)),
        (new(222, 108), new(132, 124), new(102, 196)),
        (new(72, 276), new(46, 418), new(68, 520)),
        (new(88, 612), new(200, 642), new(262, 580)),
        (new(305, 532), new(330, 480), new(400, 470)),
        (new(445, 464), new(470, 464), new(500, 464)),
    ];

    public static void Paint(Graphics g, RectangleF area, ControllerState s, bool live)
    {
        float k = Math.Min(area.Width / 1000f, area.Height / 640f);
        float ox = area.X + (area.Width - 1000 * k) / 2, oy = area.Y + (area.Height - 640 * k) / 2;
        PointF P(float x, float y) => new(ox + x * k, oy + y * k);
        RectangleF R(float x, float y, float w, float h) => new(ox + x * k, oy + y * k, w * k, h * k);
        Font F(float px, Weight w = Weight.Bold) => Fonts.Px(Fonts.Body, Math.Max(8, px * k), w);
        var b = live ? s.Buttons : (ushort)0;

        // Triggers above the bumpers: tabs that fill from the bottom with the pull.
        Trigger(g, R(190, 12, 170, 56), "LT", live ? s.LeftTrigger : (byte)0, k, F(15));
        Trigger(g, R(640, 12, 170, 56), "RT", live ? s.RightTrigger : (byte)0, k, F(15));
        // Bumpers resting on the shoulders.
        Bumper(g, R(160, 80, 230, 50), "LB", (b & LB) != 0, k, F(15));
        Bumper(g, R(610, 80, 230, 50), "RB", (b & RB) != 0, k, F(15));

        // Shell: one smooth outline, mirrored.
        using (var shell = new GraphicsPath())
        {
            var start = P(500, 146);
            var at = start;
            foreach (var (c1, c2, end) in HalfShell)
            {
                shell.AddBezier(at, P(c1.X, c1.Y), P(c2.X, c2.Y), P(end.X, end.Y));
                at = P(end.X, end.Y);
            }
            for (int i = HalfShell.Length - 1; i >= 0; i--)
            {
                var from = i == 0 ? new PointF(500, 146) : HalfShell[i - 1].End;
                var (c1, c2, _) = HalfShell[i];
                shell.AddBezier(at, P(1000 - c2.X, c2.Y), P(1000 - c1.X, c1.Y), P(1000 - from.X, from.Y));
                at = P(1000 - from.X, from.Y);
            }
            shell.CloseFigure();
            using var fill = new LinearGradientBrush(R(0, 110, 1000, 530), ShellTop, ShellBottom, 90f);
            g.FillPath(fill, shell);
            using var edge = new LinearGradientBrush(R(0, 110, 1000, 530), Color.FromArgb(150, 255, 255, 255), Color.FromArgb(30, 255, 255, 255), 90f);
            using var pen = new Pen(edge, Math.Max(1, 2.5f * k));
            g.DrawPath(pen, shell);
        }

        Stick(g, P(276, 268), k, live ? s.LeftX : (short)0, live ? s.LeftY : (short)0, (b & L3) != 0, "L3", F(13));
        Stick(g, P(616, 398), k, live ? s.RightX : (short)0, live ? s.RightY : (short)0, (b & R3) != 0, "R3", F(13));
        DPad(g, P(384, 398), k, b);

        Face(g, P(726, 324), k, "A", (b & A) != 0, GreenA, F(24));
        Face(g, P(782, 268), k, "B", (b & B) != 0, RedB, F(24));
        Face(g, P(670, 268), k, "X", (b & X) != 0, BlueX, F(24));
        Face(g, P(726, 212), k, "Y", (b & Y) != 0, YellowY, F(24));

        Small(g, P(436, 262), k, (b & Back) != 0, menu: false);
        Small(g, P(564, 262), k, (b & Start) != 0, menu: true);
        GuideButton(g, P(500, 196), k, (b & Guide) != 0);
    }

    // ------------------------------------------------------------------ mouldings

    private const TextFormatFlags Centred = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;

    private static GraphicsPath Circle(PointF c, float radius)
    {
        var path = new GraphicsPath();
        path.AddEllipse(c.X - radius, c.Y - radius, radius * 2, radius * 2);
        return path;
    }

    private static LinearGradientBrush Vertical(RectangleF r, Color top, Color bottom) =>
        new(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), top, bottom, 90f);

    private static void Outline(Graphics g, GraphicsPath path, Color color, float width)
    {
        using var pen = new Pen(color, width) { LineJoin = LineJoin.Round };
        g.DrawPath(pen, path);
    }

    /// <summary>A button in its socket: raised and lit from above, or sunk with light spilling out around it.</summary>
    private static void Moulded(Graphics g, GraphicsPath path, RectangleF r, bool held, Color light, float k)
    {
        if (held)
            foreach (var (width, alpha) in new[] { (30f, 26), (20f, 44), (11f, 90) })
                Outline(g, path, Color.FromArgb(alpha, light), width * k);
        Outline(g, path, held ? light : Socket, 7 * k);
        using (var fill = Vertical(r, held ? ButtonBottom : ButtonTop, held ? ButtonHeld : ButtonBottom))
            g.FillPath(fill, path);
        using var edge = Vertical(r, Color.FromArgb(held ? 20 : 110, 255, 255, 255), Color.FromArgb(14, 255, 255, 255));
        using var pen = new Pen(edge, Math.Max(1, 1.6f * k));
        g.DrawPath(pen, path);
    }

    private static void Trigger(Graphics g, RectangleF r, string label, byte value, float k, Font font)
    {
        float radius = 16 * k;
        using var path = Draw.Rounded(r, radius);
        Moulded(g, path, r, false, Glow, k);
        float h = r.Height * value / 255f;
        if (h > 1)
        {
            using var brush = Vertical(r, Palette.AccentLight, Palette.PrimaryBottom);
            using (g.Clip(Rectangle.Round(new RectangleF(r.X, r.Bottom - h, r.Width, h + 1))))
                g.FillPath(brush, path);
            Outline(g, path, Color.FromArgb(60 + value * 180 / 255, Glow), 3 * k);
        }
        Draw.Text(g, value > 0 ? $"{label}  {value * 100 / 255}%" : label, font, Rectangle.Round(r), value > 0 ? Color.White : Ink, Centred);
    }

    private static void Bumper(Graphics g, RectangleF r, string label, bool pressed, float k, Font font)
    {
        using var path = Draw.Rounded(r, r.Height / 2);
        Moulded(g, path, r, pressed, Glow, k);
        // The shell overlaps the lower edge of the bumper.
        Draw.Text(g, label, font, Rectangle.Round(new RectangleF(r.X, r.Y, r.Width, r.Height * 0.72f)), pressed ? Glow : Ink, Centred);
    }

    /// <summary>Recessed well with the thumb where the stick points; its wall lights up on that side, and L3/R3 light the thumb.</summary>
    private static void Stick(Graphics g, PointF c, float k, short x, short y, bool clicked, string label, Font font)
    {
        float well = 68 * k, thumb = 36 * k, travel = well - thumb * 0.95f;
        using (var bowl = Circle(c, well))
        {
            using (var fill = Vertical(new RectangleF(c.X - well, c.Y - well, well * 2, well * 2), Color.FromArgb(0x24, 0x0C, 0x58), Color.FromArgb(0x46, 0x1A, 0x9E)))
                g.FillPath(fill, bowl);
            Outline(g, bowl, Color.FromArgb(150, Socket), 4 * k);
            Outline(g, bowl, Color.FromArgb(50, 255, 255, 255), Math.Max(1, 1.4f * k));
        }
        // XInput Y points up; the screen's points down. Square-ish ranges are kept inside the round well.
        float dx = x / 32768f, dy = -y / 32768f;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len > 1) { dx /= len; dy /= len; len = 1; }
        if (len > 0.08f)
        {
            float angle = MathF.Atan2(dy, dx), r = well + 5 * k;
            var arc = new PointF[13];
            for (int i = 0; i < arc.Length; i++)
            {
                float a = angle + (i - 6) * 0.09f;
                arc[i] = new PointF(c.X + r * MathF.Cos(a), c.Y + r * MathF.Sin(a));
            }
            using var pen = new Pen(Color.FromArgb((int)(60 + 195 * len), Glow), 5 * k) { LineJoin = LineJoin.Round };
            g.DrawLines(pen, arc);
        }
        var t = new PointF(c.X + dx * travel, c.Y + dy * travel);
        g.Glow(new PointF(t.X, t.Y + 7 * k), thumb * 1.35f, Color.FromArgb(0x10, 0x03, 0x2C), 230);
        using var cap = Circle(t, thumb);
        Moulded(g, cap, new RectangleF(t.X - thumb, t.Y - thumb, thumb * 2, thumb * 2), clicked, Glow, k * 0.6f);
        float inner = thumb * 0.74f;
        using (var dish = Circle(t, inner))
        {
            using (var fill = Vertical(new RectangleF(t.X - inner, t.Y - inner, inner * 2, inner * 2), ButtonBottom, ButtonTop))
                g.FillPath(fill, dish);
            Outline(g, dish, Color.FromArgb(30, 255, 255, 255), 1);
        }
        if (clicked) Draw.Text(g, label, font, Rectangle.Round(new RectangleF(t.X - thumb, t.Y - thumb, thumb * 2, thumb * 2)), Glow, Centred);
    }

    /// <summary>One-piece cross; a held direction sinks and lights its arm.</summary>
    private static void DPad(Graphics g, PointF c, float k, ushort b)
    {
        float w = 40 * k, l = 62 * k;
        using var cross = new GraphicsPath();
        cross.AddLines(
        [
            new(c.X - w / 2, c.Y - l), new(c.X + w / 2, c.Y - l), new(c.X + w / 2, c.Y - w / 2), new(c.X + l, c.Y - w / 2),
            new(c.X + l, c.Y + w / 2), new(c.X + w / 2, c.Y + w / 2), new(c.X + w / 2, c.Y + l), new(c.X - w / 2, c.Y + l),
            new(c.X - w / 2, c.Y + w / 2), new(c.X - l, c.Y + w / 2), new(c.X - l, c.Y - w / 2), new(c.X - w / 2, c.Y - w / 2),
        ]);
        cross.CloseFigure();
        Outline(g, cross, Socket, 9 * k);
        using (var fill = Vertical(new RectangleF(c.X - l, c.Y - l, l * 2, l * 2), ButtonTop, ButtonBottom))
            g.FillPath(fill, cross);
        void Arm(bool on, float ux, float uy)
        {
            if (on)
            {
                // From the hub to the tip of the arm that points along (ux, uy).
                float x1 = ux > 0 ? c.X + w / 2 : ux < 0 ? c.X - l : c.X - w / 2, x2 = ux > 0 ? c.X + l : ux < 0 ? c.X - w / 2 : c.X + w / 2;
                float y1 = uy > 0 ? c.Y + w / 2 : uy < 0 ? c.Y - l : c.Y - w / 2, y2 = uy > 0 ? c.Y + l : uy < 0 ? c.Y - w / 2 : c.Y + w / 2;
                using var path = Draw.Rounded(RectangleF.FromLTRB(x1, y1, x2, y2), 5 * k);
                Moulded(g, path, RectangleF.FromLTRB(x1, y1, x2, y2), true, Glow, k * 0.8f);
            }
            float tip = l - 9 * k, half = 8 * k, depth = 11 * k;
            using var arrow = new GraphicsPath();
            arrow.AddLines(
            [
                new(c.X + ux * tip, c.Y + uy * tip),
                new(c.X + ux * (tip - depth) - uy * half, c.Y + uy * (tip - depth) + ux * half),
                new(c.X + ux * (tip - depth) + uy * half, c.Y + uy * (tip - depth) - ux * half),
            ]);
            arrow.CloseFigure();
            using var brush = new SolidBrush(on ? Glow : Ink);
            g.FillPath(brush, arrow);
        }
        Outline(g, cross, Color.FromArgb(48, 255, 255, 255), Math.Max(1, 1.4f * k));
        Arm((b & Up) != 0, 0, -1);
        Arm((b & Down) != 0, 0, 1);
        Arm((b & Left) != 0, -1, 0);
        Arm((b & Right) != 0, 1, 0);
        using var hub = Circle(c, 11 * k);
        using var dish = new SolidBrush(ButtonBottom);
        g.FillPath(dish, hub);
    }

    /// <summary>Dark button with a coloured letter; held, it lights its socket in its own colour.</summary>
    private static void Face(Graphics g, PointF c, float k, string label, bool pressed, Color color, Font font)
    {
        float radius = 27 * k;
        var r = new RectangleF(c.X - radius, c.Y - radius, radius * 2, radius * 2);
        using var path = Circle(c, radius);
        Moulded(g, path, r, pressed, color, k);
        Draw.Text(g, label, font, Rectangle.Round(r), pressed ? Color.White : color, Centred);
    }

    /// <summary>Back and Start: small round keys with the View (two windows) and Menu (three lines) marks.</summary>
    private static void Small(Graphics g, PointF c, float k, bool pressed, bool menu)
    {
        float radius = 17 * k;
        using (var path = Circle(c, radius))
            Moulded(g, path, new RectangleF(c.X - radius, c.Y - radius, radius * 2, radius * 2), pressed, Glow, k * 0.8f);
        using var pen = new Pen(pressed ? Glow : Ink, Math.Max(1, 1.8f * k));
        if (menu)
        {
            for (int i = -1; i <= 1; i++) g.DrawLine(pen, c.X - 6 * k, c.Y + i * 4.5f * k, c.X + 6 * k, c.Y + i * 4.5f * k);
            return;
        }
        using var back = Draw.Rounded(new RectangleF(c.X - 6 * k, c.Y - 6 * k, 8 * k, 8 * k), 1.5f * k);
        using var front = Draw.Rounded(new RectangleF(c.X - 2 * k, c.Y - 2 * k, 8 * k, 8 * k), 1.5f * k);
        g.DrawPath(pen, back);
        g.DrawPath(pen, front);
    }

    private static void GuideButton(Graphics g, PointF c, float k, bool pressed)
    {
        float radius = 30 * k;
        using (var path = Circle(c, radius))
            Moulded(g, path, new RectangleF(c.X - radius, c.Y - radius, radius * 2, radius * 2), pressed, Glow, k);
        Icons.Draw(g, Glyph.Game, new RectangleF(c.X - 17 * k, c.Y - 17 * k, 34 * k, 34 * k), pressed ? Glow : Palette.AccentLight);
    }
}
