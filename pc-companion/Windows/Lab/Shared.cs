global using System.Drawing.Drawing2D;
global using Palette = Mobilepad.Companion.Theme;

namespace Mobilepad.Companion.Gui;

/// <summary>The two calls the shared Lab screen makes that GDI+ does not have as such.</summary>
internal static class GraphicsExtensions
{
    /// <summary>Paints inside <paramref name="r"/> until disposed.</summary>
    public static IDisposable ClipTo(this Graphics g, Rectangle r)
    {
        var state = g.Save();
        g.SetClip(r, CombineMode.Intersect);
        return new Restore(g, state);
    }

    private sealed class Restore(Graphics g, GraphicsState state) : IDisposable
    {
        public void Dispose() => g.Restore(state);
    }
}

internal static class Icons
{
    /// <summary>One of the system's icons, filling <paramref name="box"/>.</summary>
    public static void Draw(Graphics g, string glyph, RectangleF box, Color color)
    {
        using var font = Fonts.Px(Fonts.Icons, Math.Min(box.Width, box.Height));
        var r = Rectangle.Round(RectangleF.Inflate(box, 2, 2));
        Companion.Draw.Text(g, glyph, font, r, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping);
    }
}
