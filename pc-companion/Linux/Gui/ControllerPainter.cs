using System.Drawing;

namespace Mobilepad.Companion.Gui;

/// <summary>
/// A live controller, like the controller setup screens of emulators: an Xbox-style shell where held
/// buttons light up, sticks move in their wells and triggers fill. Drawn in a 1000 × 640 design space
/// scaled into the given area; it shows what reaches the virtual pad, which is an Xbox 360 controller.
/// </summary>
internal static class ControllerPainter
{
    private const ushort Up = 0x0001, Down = 0x0002, Left = 0x0004, Right = 0x0008, Start = 0x0010, Back = 0x0020,
        L3 = 0x0040, R3 = 0x0080, LB = 0x0100, RB = 0x0200, Guide = 0x0400, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    private static readonly Color GreenA = Color.FromArgb(0x5B, 0xD6, 0x6E), RedB = Color.FromArgb(0xF0, 0x5D, 0x5D),
        BlueX = Color.FromArgb(0x52, 0x94, 0xF7), YellowY = Color.FromArgb(0xF4, 0xC4, 0x3E);
    private static readonly Color ShellTop = Color.FromArgb(0x2E, 0x26, 0x4A), ShellBottom = Color.FromArgb(0x16, 0x11, 0x28);
    private static readonly Color Part = Color.FromArgb(0x1E, 0x18, 0x33), PartEdge = Color.FromArgb(60, 255, 255, 255);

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
        Trigger(g, R(190, 6, 170, 56), "LT", live ? s.LeftTrigger : (byte)0, k, F(15));
        Trigger(g, R(640, 6, 170, 56), "RT", live ? s.RightTrigger : (byte)0, k, F(15));
        // Bumpers resting on the shoulders.
        Bumper(g, R(160, 76, 230, 40), "LB", (b & LB) != 0, k, F(15));
        Bumper(g, R(610, 76, 230, 40), "RB", (b & RB) != 0, k, F(15));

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
            using var edge = new LinearGradientBrush(R(0, 110, 1000, 530), Color.FromArgb(90, 255, 255, 255), Color.FromArgb(18, 255, 255, 255), 90f);
            using var pen = new Pen(edge, Math.Max(1, 2 * k));
            g.DrawPath(pen, shell);
        }

        Stick(g, P(276, 268), k, live ? s.LeftX : (short)0, live ? s.LeftY : (short)0, (b & L3) != 0, "L3", F(13));
        Stick(g, P(616, 398), k, live ? s.RightX : (short)0, live ? s.RightY : (short)0, (b & R3) != 0, "R3", F(13));
        DPad(g, P(384, 398), k, b);

        Face(g, P(726, 324), k, "A", (b & A) != 0, GreenA, F(24));
        Face(g, P(782, 268), k, "B", (b & B) != 0, RedB, F(24));
        Face(g, P(670, 268), k, "X", (b & X) != 0, BlueX, F(24));
        Face(g, P(726, 212), k, "Y", (b & Y) != 0, YellowY, F(24));

        Small(g, P(436, 262), k, (b & Back) != 0, "Back", F(12, Weight.Regular), menu: false);
        Small(g, P(564, 262), k, (b & Start) != 0, "Start", F(12, Weight.Regular), menu: true);
        GuideButton(g, P(500, 196), k, (b & Guide) != 0);
    }

    private static void Trigger(Graphics g, RectangleF r, string label, byte value, float k, Font font)
    {
        float radius = 16 * k;
        using (var path = Draw.Rounded(r, radius))
        {
            using var fill = new SolidBrush(Part);
            g.FillPath(fill, path);
        }
        float h = r.Height * value / 255f;
        if (h > 1)
        {
            using var level = Draw.Rounded(new RectangleF(r.X, r.Bottom - Math.Max(h, 2 * radius), r.Width, Math.Max(h, 2 * radius)), radius);
            using var brush = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Palette.PrimaryTop, Palette.PrimaryBottom, 90f);
            using (g.Clip(Rectangle.Round(new RectangleF(r.X, r.Bottom - h, r.Width, h + 1))))
                g.FillPath(brush, level);
        }
        using (var outline = Draw.Rounded(r, radius))
        using (var pen = new Pen(PartEdge, 1.2f))
            g.DrawPath(pen, outline);
        Draw.Text(g, value > 0 ? $"{label}  {value * 100 / 255}%" : label, font, Rectangle.Round(r), value > 0 ? Color.White : Palette.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    private static void Bumper(Graphics g, RectangleF r, string label, bool pressed, float k, Font font)
    {
        using var path = Draw.Rounded(r, r.Height / 2);
        if (pressed)
        {
            using var fill = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Palette.PrimaryTop, Palette.PrimaryBottom, 90f);
            g.FillPath(fill, path);
        }
        else
        {
            using var fill = new SolidBrush(Part);
            g.FillPath(fill, path);
        }
        using (var pen = new Pen(pressed ? Color.FromArgb(130, 255, 255, 255) : PartEdge, 1.2f))
            g.DrawPath(pen, path);
        Draw.Text(g, label, font, Rectangle.Round(r), pressed ? Color.White : Palette.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    /// <summary>Recessed well with the thumb where the stick points; clicking (L3/R3) lights the thumb.</summary>
    private static void Stick(Graphics g, PointF c, float k, short x, short y, bool clicked, string label, Font font)
    {
        float well = 66 * k, thumb = 36 * k, travel = well - thumb * 0.7f;
        using (var brush = new LinearGradientBrush(new RectangleF(c.X - well, c.Y - well - 1, well * 2, well * 2 + 2),
                   Color.FromArgb(0x0B, 0x08, 0x16), Color.FromArgb(0x1A, 0x14, 0x2C), 90f))
            g.FillEllipse(brush, c.X - well, c.Y - well, well * 2, well * 2);
        using (var rim = new GraphicsPath())
        {
            rim.AddEllipse(c.X - well, c.Y - well, well * 2, well * 2);
            using var pen = new Pen(Color.FromArgb(50, 255, 255, 255), 1.2f);
            g.DrawPath(pen, rim);
        }
        // XInput Y points up; the screen's points down. Square-ish ranges are kept inside the round well.
        float dx = x / 32768f, dy = -y / 32768f;
        float len = MathF.Sqrt(dx * dx + dy * dy);
        if (len > 1) { dx /= len; dy /= len; }
        var t = new PointF(c.X + dx * travel, c.Y + dy * travel);
        if (len > 0.02f)
        {
            using var trail = new Pen(Color.FromArgb(150, Palette.AccentLight), Math.Max(1.5f, 3 * k));
            g.DrawLine(trail, c.X, c.Y, t.X, t.Y);
        }
        using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
            g.FillEllipse(shadow, t.X - thumb, t.Y - thumb + 4 * k, thumb * 2, thumb * 2);
        using (var cap = new LinearGradientBrush(new RectangleF(t.X - thumb, t.Y - thumb - 1, thumb * 2, thumb * 2 + 2),
                   clicked ? Palette.PrimaryTop : Color.FromArgb(0x4C, 0x43, 0x6A), clicked ? Palette.PrimaryBottom : Color.FromArgb(0x2B, 0x24, 0x44), 90f))
            g.FillEllipse(cap, t.X - thumb, t.Y - thumb, thumb * 2, thumb * 2);
        float inner = thumb * 0.62f;
        using (var dish = new SolidBrush(Color.FromArgb(clicked ? 40 : 60, 0, 0, 0)))
            g.FillEllipse(dish, t.X - inner, t.Y - inner, inner * 2, inner * 2);
        using (var ring = new GraphicsPath())
        {
            ring.AddEllipse(t.X - thumb, t.Y - thumb, thumb * 2, thumb * 2);
            using var pen = new Pen(Color.FromArgb(clicked ? 150 : 70, 255, 255, 255), 1.2f);
            g.DrawPath(pen, ring);
        }
        Draw.Text(g, label, font, Rectangle.Round(new RectangleF(t.X - thumb, t.Y - thumb, thumb * 2, thumb * 2)),
            clicked ? Color.White : Palette.Faint, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    /// <summary>One-piece cross; a held direction lights its arm.</summary>
    private static void DPad(Graphics g, PointF c, float k, ushort b)
    {
        float w = 40 * k, l = 62 * k, r = 8 * k;
        using (var cross = new GraphicsPath())
        {
            cross.AddLines(
            [
                new(c.X - w / 2, c.Y - l), new(c.X + w / 2, c.Y - l), new(c.X + w / 2, c.Y - w / 2), new(c.X + l, c.Y - w / 2),
                new(c.X + l, c.Y + w / 2), new(c.X + w / 2, c.Y + w / 2), new(c.X + w / 2, c.Y + l), new(c.X - w / 2, c.Y + l),
                new(c.X - w / 2, c.Y + w / 2), new(c.X - l, c.Y + w / 2), new(c.X - l, c.Y - w / 2), new(c.X - w / 2, c.Y - w / 2),
            ]);
            cross.CloseFigure();
            using var fill = new SolidBrush(Part);
            g.FillPath(fill, cross);
            using var pen = new Pen(PartEdge, 1.2f) { LineJoin = LineJoin.Round };
            g.DrawPath(pen, cross);
        }
        void Arm(RectangleF rect, bool on, PointF a, PointF bb, PointF cc)
        {
            if (on)
            {
                using var path = Draw.Rounded(rect, r);
                using var fill = new LinearGradientBrush(new RectangleF(rect.X, rect.Y - 1, rect.Width, rect.Height + 2), Palette.PrimaryTop, Palette.PrimaryBottom, 90f);
                g.FillPath(fill, path);
            }
            using var arrow = new GraphicsPath();
            arrow.AddLines([a, bb, cc]);
            arrow.CloseFigure();
            using var brush = new SolidBrush(on ? Color.White : Palette.Faint);
            g.FillPath(brush, arrow);
        }
        float a = 9 * k, tip = l - 16 * k;
        Arm(new RectangleF(c.X - w / 2, c.Y - l, w, l - w / 2 + r), (b & Up) != 0, new(c.X, c.Y - tip - a), new(c.X - a, c.Y - tip + a * 0.4f), new(c.X + a, c.Y - tip + a * 0.4f));
        Arm(new RectangleF(c.X - w / 2, c.Y + w / 2 - r, w, l - w / 2 + r), (b & Down) != 0, new(c.X, c.Y + tip + a), new(c.X - a, c.Y + tip - a * 0.4f), new(c.X + a, c.Y + tip - a * 0.4f));
        Arm(new RectangleF(c.X - l, c.Y - w / 2, l - w / 2 + r, w), (b & Left) != 0, new(c.X - tip - a, c.Y), new(c.X - tip + a * 0.4f, c.Y - a), new(c.X - tip + a * 0.4f, c.Y + a));
        Arm(new RectangleF(c.X + w / 2 - r, c.Y - w / 2, l - w / 2 + r, w), (b & Right) != 0, new(c.X + tip + a, c.Y), new(c.X + tip - a * 0.4f, c.Y - a), new(c.X + tip - a * 0.4f, c.Y + a));
    }

    /// <summary>Dark button with a coloured letter; held, it fills with its colour and glows.</summary>
    private static void Face(Graphics g, PointF c, float k, string label, bool pressed, Color color, Font font)
    {
        float radius = 27 * k;
        if (pressed)
        {
            using var halo = new SolidBrush(Color.FromArgb(70, color));
            g.FillEllipse(halo, c.X - radius * 1.45f, c.Y - radius * 1.45f, radius * 2.9f, radius * 2.9f);
            using var fill = new LinearGradientBrush(new RectangleF(c.X - radius, c.Y - radius - 1, radius * 2, radius * 2 + 2), ControlPaint.Light(color, 0.25f), color, 90f);
            g.FillEllipse(fill, c.X - radius, c.Y - radius, radius * 2, radius * 2);
        }
        else
        {
            using var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0));
            g.FillEllipse(shadow, c.X - radius, c.Y - radius + 3 * k, radius * 2, radius * 2);
            using var fill = new LinearGradientBrush(new RectangleF(c.X - radius, c.Y - radius - 1, radius * 2, radius * 2 + 2),
                Color.FromArgb(0x33, 0x2B, 0x4E), Color.FromArgb(0x1C, 0x16, 0x30), 90f);
            g.FillEllipse(fill, c.X - radius, c.Y - radius, radius * 2, radius * 2);
        }
        using (var ring = new GraphicsPath())
        {
            ring.AddEllipse(c.X - radius, c.Y - radius, radius * 2, radius * 2);
            using var pen = new Pen(pressed ? Color.FromArgb(160, 255, 255, 255) : Color.FromArgb(55, 255, 255, 255), 1.2f);
            g.DrawPath(pen, ring);
        }
        Draw.Text(g, label, font, Rectangle.Round(new RectangleF(c.X - radius, c.Y - radius, radius * 2, radius * 2)),
            pressed ? Color.White : color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    /// <summary>Back and Start: small round keys with the View (two windows) and Menu (three lines) marks.</summary>
    private static void Small(Graphics g, PointF c, float k, bool pressed, string label, Font font, bool menu)
    {
        float radius = 16 * k;
        using (var fill = pressed
                   ? new LinearGradientBrush(new RectangleF(c.X - radius, c.Y - radius - 1, radius * 2, radius * 2 + 2), Palette.PrimaryTop, Palette.PrimaryBottom, 90f)
                   : (Brush)new SolidBrush(Part))
            g.FillEllipse(fill, c.X - radius, c.Y - radius, radius * 2, radius * 2);
        using (var ring = new GraphicsPath())
        {
            ring.AddEllipse(c.X - radius, c.Y - radius, radius * 2, radius * 2);
            using var pen = new Pen(PartEdge, 1.2f);
            g.DrawPath(pen, ring);
        }
        var mark = pressed ? Color.White : Palette.Muted;
        using (var pen = new Pen(mark, Math.Max(1, 1.6f * k)))
        {
            if (menu)
            {
                for (int i = -1; i <= 1; i++) g.DrawLine(pen, c.X - 6 * k, c.Y + i * 4.5f * k, c.X + 6 * k, c.Y + i * 4.5f * k);
            }
            else
            {
                using var back = Draw.Rounded(new RectangleF(c.X - 6 * k, c.Y - 6 * k, 8 * k, 8 * k), 1.5f * k);
                using var front = Draw.Rounded(new RectangleF(c.X - 2 * k, c.Y - 2 * k, 8 * k, 8 * k), 1.5f * k);
                g.DrawPath(pen, back);
                g.DrawPath(pen, front);
            }
        }
        Draw.Text(g, label, font, Rectangle.Round(new RectangleF(c.X - 40 * k, c.Y + radius + 4 * k, 80 * k, 20 * k)), Palette.Faint,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine);
    }

    private static void GuideButton(Graphics g, PointF c, float k, bool pressed)
    {
        float radius = 30 * k;
        if (pressed)
        {
            using var halo = new SolidBrush(Color.FromArgb(70, Palette.Accent));
            g.FillEllipse(halo, c.X - radius * 1.4f, c.Y - radius * 1.4f, radius * 2.8f, radius * 2.8f);
        }
        using (var fill = new LinearGradientBrush(new RectangleF(c.X - radius, c.Y - radius - 1, radius * 2, radius * 2 + 2),
                   pressed ? Palette.PrimaryTop : Color.FromArgb(0x33, 0x2B, 0x4E), pressed ? Palette.PrimaryBottom : Color.FromArgb(0x1C, 0x16, 0x30), 90f))
            g.FillEllipse(fill, c.X - radius, c.Y - radius, radius * 2, radius * 2);
        using (var ring = new GraphicsPath())
        {
            ring.AddEllipse(c.X - radius, c.Y - radius, radius * 2, radius * 2);
            using var pen = new Pen(pressed ? Color.FromArgb(160, 255, 255, 255) : Color.FromArgb(70, Palette.AccentLight), 1.5f);
            g.DrawPath(pen, ring);
        }
        Icons.Draw(g, Glyph.Game, new RectangleF(c.X - 17 * k, c.Y - 17 * k, 34 * k, 34 * k), pressed ? Color.White : Palette.AccentLight);
    }
}
