using System.Drawing;
using AC = Avalonia.Controls;

namespace Mobilepad.Companion.Gui;

/// <summary>A problem the companion cannot work around (no uinput access), said in a window instead of a terminal.</summary>
internal sealed class MessageWindow : AC.Window
{
    private readonly string _message, _help;
    private readonly Font _titleFont = Fonts.Px(Fonts.Display, 20, Weight.Bold), _bodyFont = Fonts.Px(Fonts.Body, 13.5f), _monoFont = Fonts.Px(Fonts.Mono, 12.5f);

    public MessageWindow(string title, string message, string help)
    {
        _message = message;
        _help = help;
        Title = title;
        Icon = App.WindowIcon();
        Width = 760;
        Height = 300;
        var help_ = new AC.TextBox { Text = help };
        App.StyleLog(help_);
        help_.FontFamily = new Avalonia.Media.FontFamily(Fonts.Mono);
        help_.FontSize = 12.5;
        var canvas = new AC.Canvas { Children = { help_ } };
        var surface = new Surface(this);
        Content = new AC.Panel { Children = { surface, canvas } };
        SizeChanged += (_, e) =>
        {
            PaintedControl.Place(help_, new Rectangle(40, 128, (int)e.NewSize.Width - 72, (int)e.NewSize.Height - 150));
            surface.InvalidateVisual();
        };
    }

    private void Paint(Graphics g)
    {
        var size = new Size((int)Bounds.Width, (int)Bounds.Height);
        if (size.Width <= 0) return;
        Draw.Backdrop(g, size);
        Draw.IconTile(g, new Rectangle(24, 24, 40, 40), Palette.Orange, Glyph.Usb, 20);
        Draw.Text(g, "Mobilepad Companion", _titleFont, new Rectangle(78, 24, size.Width - 100, 26), Palette.Text, TextFormatFlags.SingleLine);
        Draw.Text(g, _message, _bodyFont, new Rectangle(78, 52, size.Width - 100, 50), Palette.Danger, TextFormatFlags.WordBreak);
        Draw.Well(g, new Rectangle(24, 116, size.Width - 48, size.Height - 140), 14);
    }

    private sealed class Surface(MessageWindow owner) : PaintedControl
    {
        protected override void Paint(Graphics g) => owner.Paint(g);
    }
}
