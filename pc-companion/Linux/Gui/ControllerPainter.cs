using System.Drawing;

namespace Mobilepad.Companion.Gui;

/// <summary>
/// A live controller moulded like the one on the phone (violet shell, dark buttons set in sockets):
/// held buttons sink and light up, sticks move in their wells and triggers fill. Drawn in the millimetres of a real
/// gamepad (0, 0 is the middle of its top edge) scaled into the given area; it shows what reaches the virtual pad, which is an Xbox 360 controller.
/// </summary>
internal static class ControllerPainter
{
    private const ushort Up = 0x0001, Down = 0x0002, Left = 0x0004, Right = 0x0008, Start = 0x0010, Back = 0x0020,
        L3 = 0x0040, R3 = 0x0080, LB = 0x0100, RB = 0x0200, Guide = 0x0400, A = 0x1000, B = 0x2000, X = 0x4000, Y = 0x8000;

    private static readonly Color GreenA = Color.FromArgb(0x5B, 0xD6, 0x6E), RedB = Color.FromArgb(0xF0, 0x5D, 0x5D),
        BlueX = Color.FromArgb(0x52, 0x94, 0xF7), YellowY = Color.FromArgb(0xF4, 0xC4, 0x3E);
    // The phone's violet skin (Theme.kt).
    private static readonly Color ShellLight = Color.FromArgb(0x86, 0x4D, 0xF7), ShellBottom = Color.FromArgb(0x54, 0x19, 0xC2),
        ButtonTop = Color.FromArgb(0x3B, 0x38, 0x43), ButtonBottom = Color.FromArgb(0x0E, 0x0D, 0x12), ButtonHeld = Color.FromArgb(0x4A, 0x45, 0x58),
        Ink = Color.FromArgb(0xC6, 0xBE, 0xE4), Glow = Color.FromArgb(0xD9, 0xC8, 0xFF), Socket = Color.FromArgb(0x22, 0x0A, 0x52);

    /// <summary>A point of an outline and the direction the curve runs through it, so that every joint is smooth.</summary>
    private readonly record struct Node(float X, float Y, float Dx, float Dy);

    // Right half of the body, clockwise from the middle of the top edge to the middle of the bottom one.
    private static readonly Node[] HalfShell =
    [
        new(0, 4, 1, 0), new(23, 3, 1, 0), new(50, 8.5f, 1, 0.36f), new(65.5f, 24, 0.42f, 1), new(74.5f, 60, 0.2f, 1),
        new(75.5f, 84, -0.12f, 1), new(65.5f, 99, -1, 0.02f), new(54.5f, 90, -0.5f, -1), new(44, 74.5f, -0.75f, -1), new(29, 68, -1, 0), new(0, 68, -1, 0),
    ];

    // Right bumper, a band over the shoulder, and the trigger that rises behind it; the body covers their lower edges.
    private static readonly Node[] BumperShape =
    [
        new(25, 9, -0.1f, -1), new(27.5f, -1.5f, 1, -0.1f), new(50, 2.5f, 1, 0.36f), new(65, 15, 0.45f, 1), new(65, 25, -1, 0.3f), new(44, 16, -1, -0.3f),
    ];
    private static readonly Node[] TriggerShape =
    [
        new(31.5f, 3, -0.05f, -1), new(36, -7.6f, 1, -0.12f), new(50, -5.6f, 1, 0.32f), new(60.5f, 6, 0.35f, 1), new(60, 14, -1, 0.1f), new(44, 9, -1, -0.2f),
    ];
    // The rubber of the right grip, inside the body.
    private static readonly Node[] GripShape =
    [
        new(68, 22, -0.4f, 1), new(59.5f, 46, -0.15f, 1), new(57, 70, -0.1f, 1), new(60, 104, 0.3f, 1), new(84, 104, 1, -1), new(84, 40, -0.2f, -1),
    ];

    private const float Unit = 6.25f; // the parts below are sized in sixteenths of a centimetre

    public static void Paint(Graphics g, RectangleF area, ControllerState s, bool live, double scaling = 1)
    {
        float mm = Math.Min(area.Width / 156f, area.Height / 111f), k = mm / Unit;
        float ox = area.X + area.Width / 2, oy = area.Y + (area.Height - 111 * mm) / 2 + 10 * mm;
        PointF P(float x, float y) => new(ox + x * mm, oy + y * mm);
        RectangleF Box(float left, float top, float right, float bottom, bool mirror) =>
            RectangleF.FromLTRB(ox + (mirror ? -right : left) * mm, oy + top * mm, ox + (mirror ? -left : right) * mm, oy + bottom * mm);
        Font F(float px) => Fonts.Px(Fonts.Body, Math.Max(8, px * k), Weight.Bold);
        var b = live ? s.Buttons : (ushort)0;

        foreach (var left in new[] { true, false })
        {
            using var trigger = Smooth(TriggerShape, P, left);
            Trigger(g, trigger, Box(31.5f, -8.5f, 60, 8, left), Box(35, -7, 53, -0.4f, left), left ? "LT" : "RT", !live ? (byte)0 : left ? s.LeftTrigger : s.RightTrigger, k, F(15));
            using var bumper = Smooth(BumperShape, P, left);
            Bumper(g, bumper, Box(25, -2, 65, 20, left), Box(33, 0.2f, 52, 7.2f, left), left ? "LB" : "RB", (b & (left ? LB : RB)) != 0, k, F(15));
        }

        // The body never changes: drawn once per size, then only copied while the sticks move.
        var key = (area.Right, area.Bottom, scaling);
        if (!Bodies.TryGetValue(key, out var body))
        {
            // One per window on screen; a window being resized leaves its old sizes behind.
            if (Bodies.Count >= 3) Bodies.Clear();
            Bodies[key] = body = g.Picture(new SizeF(area.Right, area.Bottom), scaling, picture => Body(picture, P, ox, oy, mm, k));
        }
        g.DrawPicture(body, scaling);

        Stick(g, P(-39, 28), k * 1.28f, live ? s.LeftX : (short)0, live ? s.LeftY : (short)0, (b & L3) != 0, "L3", F(16));
        Stick(g, P(19.5f, 50), k * 1.28f, live ? s.RightX : (short)0, live ? s.RightY : (short)0, (b & R3) != 0, "R3", F(16));
        DPad(g, P(-19.5f, 50), k * 1.12f, b);

        const float faceX = 39, faceY = 28, spread = 9.8f;
        Face(g, P(faceX, faceY + spread), k * 1.14f, "A", (b & A) != 0, GreenA, F(27));
        Face(g, P(faceX + spread, faceY), k * 1.14f, "B", (b & B) != 0, RedB, F(27));
        Face(g, P(faceX - spread, faceY), k * 1.14f, "X", (b & X) != 0, BlueX, F(27));
        Face(g, P(faceX, faceY - spread), k * 1.14f, "Y", (b & Y) != 0, YellowY, F(27));

        Small(g, P(-10.5f, 28), k * 1.1f, (b & Back) != 0, menu: false);
        Small(g, P(10.5f, 28), k * 1.1f, (b & Start) != 0, menu: true);
        GuideButton(g, P(0, 14), k * 1.1f, (b & Guide) != 0);
    }

    private static readonly Dictionary<(float, float, double), Avalonia.Media.Imaging.RenderTargetBitmap> Bodies = [];

    /// <summary>The violet body with its light, shade and grips.</summary>
    private static void Body(Graphics g, Func<float, float, PointF> P, float ox, float oy, float mm, float k)
    {
        using (var shell = Smooth([.. HalfShell, .. HalfShell.Reverse().Skip(1).SkipLast(1).Select(n => new Node(-n.X, n.Y, n.Dx, -n.Dy))], P, false))
        {
            var bounds = RectangleF.FromLTRB(ox - 76 * mm, oy + 3 * mm, ox + 76 * mm, oy + 99 * mm);
            Outline(g, shell, Socket, 5 * k); // the seam between the body and what rises behind it
            using (var fill = Vertical(bounds, ShellLight, ShellBottom))
                g.FillPath(fill, shell);
            using (g.Clip(shell))
            {
                // Light from above on the face, shade towards the belly, and the darker grips with their seam.
                g.Glow(P(0, 6), 74 * mm, Color.White, 46);
                g.Glow(P(0, 84), 50 * mm, Color.FromArgb(0x1C, 0x06, 0x47), 110);
                foreach (var left in new[] { true, false })
                {
                    using var grip = Smooth(GripShape, P, left);
                    using (var rubber = Vertical(bounds, Color.FromArgb(70, 0x1C, 0x06, 0x47), Color.FromArgb(150, 0x1C, 0x06, 0x47)))
                        g.FillPath(rubber, grip);
                    Outline(g, grip, Color.FromArgb(120, 0x1C, 0x06, 0x47), 2.4f * k);
                    g.Glow(P(left ? -70 : 70, 58), 20 * mm, Color.FromArgb(0xB9, 0x9C, 0xFF), 60);
                }
            }
            using var edge = Vertical(bounds, Color.FromArgb(170, 255, 255, 255), Color.FromArgb(26, 255, 255, 255));
            using var pen = new Pen(edge, Math.Max(1, 2.2f * k));
            g.DrawPath(pen, shell);
        }
    }

    /// <summary>Closed curve through the nodes, optionally mirrored to the left side.</summary>
    private static GraphicsPath Smooth(IReadOnlyList<Node> nodes, Func<float, float, PointF> at, bool mirror)
    {
        var path = new GraphicsPath();
        float side = mirror ? -1 : 1;
        for (int i = 0; i < nodes.Count; i++)
        {
            Node a = nodes[i], b = nodes[(i + 1) % nodes.Count];
            float reach = MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y)) * 0.36f;
            float la = reach / MathF.Sqrt(a.Dx * a.Dx + a.Dy * a.Dy), lb = reach / MathF.Sqrt(b.Dx * b.Dx + b.Dy * b.Dy);
            path.AddBezier(at(side * a.X, a.Y), at(side * (a.X + a.Dx * la), a.Y + a.Dy * la), at(side * (b.X - b.Dx * lb), b.Y - b.Dy * lb), at(side * b.X, b.Y));
        }
        path.CloseFigure();
        return path;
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
            foreach (var (width, alpha) in new[] { (16f, 30) })
                Outline(g, path, Color.FromArgb(alpha, light), width * k);
        Outline(g, path, Socket, 7 * k);
        if (held) Outline(g, path, Color.FromArgb(210, light), 4 * k);
        using (var fill = Vertical(r, held ? ButtonBottom : ButtonTop, held ? ButtonHeld : ButtonBottom))
            g.FillPath(fill, path);
        using var edge = Vertical(r, Color.FromArgb(held ? 20 : 110, 255, 255, 255), Color.FromArgb(14, 255, 255, 255));
        using var pen = new Pen(edge, Math.Max(1, 1.6f * k));
        g.DrawPath(pen, path);
    }

    private static void Trigger(Graphics g, GraphicsPath path, RectangleF r, RectangleF print, string label, byte value, float k, Font font)
    {
        Moulded(g, path, r, false, Glow, k);
        if (value > 0)
        {
            float h = r.Height * value / 255f;
            using (var brush = Vertical(r, Palette.AccentLight, Palette.PrimaryBottom))
            using (g.Clip(Rectangle.Round(new RectangleF(r.X - r.Width, r.Bottom - h, r.Width * 3, h + r.Height))))
                g.FillPath(brush, path);
            Outline(g, path, Color.FromArgb(60 + value * 180 / 255, Glow), 3 * k);
        }
        // The bumper covers the lower part.
        Draw.Text(g, value > 0 ? $"{value * 100 / 255}%" : label, font, Rectangle.Round(print), value > 0 ? Color.White : Ink, Centred);
    }

    private static void Bumper(Graphics g, GraphicsPath path, RectangleF r, RectangleF print, string label, bool pressed, float k, Font font)
    {
        Moulded(g, path, r, pressed, Glow, k);
        Draw.Text(g, label, font, Rectangle.Round(print), pressed ? Glow : Ink, Centred);
    }

    /// <summary>Recessed well with the thumb where the stick points; its wall lights up on that side, and L3/R3 light the thumb.</summary>
    private static void Stick(Graphics g, PointF c, float k, short x, short y, bool clicked, string label, Font font)
    {
        float well = 68 * k, thumb = 43 * k, travel = well - thumb * 0.95f;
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
        // Clockwise from the top left corner of the upper arm; the outer corners are rounded, the inner ones a little.
        PointF[] corners =
        [
            new(-w / 2, -l), new(w / 2, -l), new(w / 2, -w / 2), new(l, -w / 2), new(l, w / 2), new(w / 2, w / 2),
            new(w / 2, l), new(-w / 2, l), new(-w / 2, w / 2), new(-l, w / 2), new(-l, -w / 2), new(-w / 2, -w / 2),
        ];
        using var cross = new GraphicsPath();
        for (int i = 0; i < corners.Length; i++)
        {
            PointF before = corners[(i + 11) % 12], at = corners[i], after = corners[(i + 1) % 12];
            float round = (i % 3 == 2 ? 3 : 9) * k;
            PointF Towards(PointF to, float d)
            {
                float length = MathF.Abs(to.X - at.X) + MathF.Abs(to.Y - at.Y); // the sides are straight up or across
                return new(c.X + at.X + (to.X - at.X) * d / length, c.Y + at.Y + (to.Y - at.Y) * d / length);
            }
            cross.AddBezier(Towards(before, round), Towards(before, round * 0.45f), Towards(after, round * 0.45f), Towards(after, round));
        }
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
                using var path = Draw.Rounded(RectangleF.FromLTRB(x1, y1, x2, y2), 8 * k);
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
