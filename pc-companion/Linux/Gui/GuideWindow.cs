using System.Drawing;
using Avalonia.Threading;
using QRCoder;
using AC = Avalonia.Controls;

namespace Mobilepad.Companion.Gui;

/// <summary>
/// "How to set up" (<see cref="SetupGuide"/>): numbered steps, painted like the companion window.
/// Left: installing the app, with a QR code for the download page. Right: the links, what this
/// system needs and how to check the controller. Opens by itself the first time the companion runs.
/// </summary>
internal sealed class GuideWindow : AC.Window
{
    private sealed class Row(GuideStep step, int number)
    {
        public GuideStep Step { get; } = step;
        public int Number { get; } = number;
        public PillButton? Copy, Open;
        public Rectangle Badge, Title, Body, Qr, Url, Well;
    }

    private readonly List<Row> _rows = [];
    private readonly bool[,] _qr;
    private readonly Surface _surface;
    private readonly AC.Canvas _overlay = new();
    private readonly DispatcherTimer _copiedTimer = new() { Interval = TimeSpan.FromMilliseconds(1600) };
    private PillButton? _copied;

    private readonly Font _titleFont = Fonts.Px(Fonts.Display, 24, Weight.Bold), _subtitleFont = Fonts.Px(Fonts.Body, 13),
        _stepFont = Fonts.Px(Fonts.Display, 15.5f, Weight.Bold), _bodyFont = Fonts.Px(Fonts.Body, 13.5f),
        _strongFont = Fonts.Px(Fonts.Body, 13, Weight.Bold), _monoFont = Fonts.Px(Fonts.Mono, 12.5f),
        _pillFont = Fonts.Px(Fonts.Body, 13, Weight.Bold);

    private const int Edge = 24, Gap = 16, Pad = 20, Badge = 28, ButtonHeight = 30, QrMax = 190, QrMin = 110;

    private Size _client;
    private Rectangle _headerTile, _titleRect, _subtitleRect, _leftCard, _rightCard;

    /// <summary>False once the window has closed: the companion then builds a new one.</summary>
    public bool IsAlive { get; private set; } = true;

    public GuideWindow()
    {
        var steps = SetupGuide.Steps(GuideOs.Linux);
        for (int i = 0; i < steps.Count; i++) _rows.Add(new Row(steps[i], i + 1));
        _qr = Qr.Modules(SetupGuide.ReleasesUrl);

        Title = $"Mobilepad · {SetupGuide.Title}";
        Icon = App.WindowIcon();
        Background = new Avalonia.Media.SolidColorBrush(Gdi.C(Palette.Background));
        WindowStartupLocation = AC.WindowStartupLocation.CenterOwner;

        _surface = new Surface(this);
        Content = new AC.Panel { Children = { _surface, _overlay } };

        foreach (var row in _rows)
        {
            var step = row.Step;
            if (step.Url is { } url)
            {
                row.Open = Button(SetupGuide.OpenText, "", primary: true);
                row.Open.Click += () => Desktop.Open(url);
                row.Copy = Button(SetupGuide.CopyText, Glyph.Copy, primary: false);
                row.Copy.Click += () => CopyText(row.Copy, url);
            }
            else if (step.Commands is { } commands)
            {
                row.Copy = Button(SetupGuide.CopyText, Glyph.Copy, primary: false);
                row.Copy.Click += () => CopyText(row.Copy, string.Join("\n", commands));
            }
        }
        _copiedTimer.Tick += (_, _) => ResetCopied();

        // Tall enough for every step at the starting width: nothing to scroll.
        const int width = 1060;
        Width = width;
        MinWidth = 900;
        Height = Math.Clamp(DoLayout(new Size(width, 4000)), 480, 1000);
        MinHeight = 480;

        SizeChanged += (_, e) =>
        {
            _client = new Size((int)e.NewSize.Width, (int)e.NewSize.Height);
            DoLayout(_client);
        };
    }

    private PillButton Button(string text, string glyph, bool primary)
    {
        var b = new PillButton { Text = text, Glyph = glyph, Primary = primary, Font = _pillFont, IconSize = 14 };
        _overlay.Children.Add(b);
        return b;
    }

    protected override void OnClosed(EventArgs e)
    {
        IsAlive = false;
        _copiedTimer.Stop();
        base.OnClosed(e);
    }

    // ------------------------------------------------------------------ layout

    /// <summary>Places everything for a client of this size; returns the height the content needs.</summary>
    private int DoLayout(Size client)
    {
        if (client.Width <= 0 || client.Height <= 0) return 0;

        _headerTile = new Rectangle(Edge, 20, 44, 44);
        var titleSize = Draw.Measure(SetupGuide.Title, _titleFont);
        var subtitleSize = Draw.Measure(SetupGuide.Subtitle, _subtitleFont);
        var textTop = _headerTile.Top + (_headerTile.Height - titleSize.Height - subtitleSize.Height) / 2;
        _titleRect = new Rectangle(_headerTile.Right + 14, textTop, client.Width - _headerTile.Right - 14 - Edge, titleSize.Height);
        _subtitleRect = new Rectangle(_titleRect.X + 1, _titleRect.Bottom, _titleRect.Width, subtitleSize.Height);

        var top = _headerTile.Bottom + 20;
        var bottom = client.Height - Edge;

        // Left card: the first step, stacked (text under the badge) with the QR code.
        int leftWidth = Math.Clamp(client.Width * 30 / 100, 290, 330);
        _leftCard = new Rectangle(Edge, top, leftWidth, bottom - top);
        // The QR code gives way first when the window is short.
        int leftFixed = Place(_rows[0], _leftCard, _leftCard.Y + Pad, stacked: true, qrSize: 0) - _leftCard.Y + Pad;
        int qrSize = Math.Clamp(_leftCard.Height - leftFixed, QrMin, QrMax);
        int leftNeeded = Place(_rows[0], _leftCard, _leftCard.Y + Pad, stacked: true, qrSize) + Pad;

        // Right card: every other step, one under the other.
        int x = _leftCard.Right + Gap;
        _rightCard = new Rectangle(x, top, client.Width - Edge - x, bottom - top);
        int rightNeeded = PlaceRight(18) + Pad;
        // A taller window spreads the steps a little instead of leaving the card half empty.
        int spare = (_rightCard.Bottom - rightNeeded) / Math.Max(1, _rows.Count - 2);
        if (spare > 0) PlaceRight(18 + Math.Min(spare, 20));

        _surface.InvalidateVisual();
        return Math.Max(leftNeeded - qrSize + QrMax, rightNeeded) + Edge;
    }

    private int PlaceRight(int stepGap)
    {
        int y = _rightCard.Y + Pad;
        for (int i = 1; i < _rows.Count; i++)
        {
            y = Place(_rows[i], _rightCard, y, stacked: false, qrSize: 0);
            if (i < _rows.Count - 1) y += stepGap;
        }
        return y;
    }

    /// <summary>Lays one step out from <paramref name="y"/> down inside <paramref name="card"/>; returns its bottom.</summary>
    private int Place(Row row, Rectangle card, int y, bool stacked, int qrSize)
    {
        var step = row.Step;
        int left = card.X + Pad, right = card.Right - Pad;
        row.Badge = new Rectangle(left, y, Badge, Badge);
        int textX = row.Badge.Right + 12;
        row.Title = Rectangle.FromLTRB(textX, y, right, y + Badge);
        int bodyX = stacked ? left : textX;
        int bodyWidth = right - bodyX;
        y = row.Badge.Bottom + (stacked ? 10 : 2);
        int bodyHeight = Draw.Measure(step.Body, _bodyFont, bodyWidth, TextFormatFlags.WordBreak).Height;
        row.Body = new Rectangle(bodyX, y, bodyWidth, bodyHeight);
        y = row.Body.Bottom;

        row.Qr = row.Url = row.Well = Rectangle.Empty;
        if (step.Url is not null)
        {
            if (stacked)
            {
                y += 14;
                row.Qr = new Rectangle(card.X + (card.Width - qrSize) / 2, y, qrSize, qrSize);
                y = row.Qr.Bottom + 6;
            }
            y += 8;
            row.Url = new Rectangle(bodyX, y, bodyWidth, Draw.Measure("0", _strongFont).Height);
            y = row.Url.Bottom;
        }
        else if (step.Commands is { } commands)
        {
            y += 10;
            int lineHeight = Draw.Measure("0", _monoFont).Height + 4;
            row.Well = new Rectangle(bodyX, y, bodyWidth, commands.Count * lineHeight + 18);
            y = row.Well.Bottom;
        }

        // Buttons under the link or the commands.
        if (row.Open is not null || row.Copy is not null)
        {
            y += 10;
            int bx = bodyX;
            foreach (var button in new[] { row.Open, row.Copy })
            {
                if (button is null) continue;
                int w = button.PreferredWidth(ButtonHeight);
                PaintedControl.Place(button, new Rectangle(bx, y, w, ButtonHeight));
                bx += w + 8;
            }
            y += ButtonHeight;
        }
        return y;
    }

    // ------------------------------------------------------------------ paint

    private void Paint(Graphics g)
    {
        if (_client.Width <= 0) return;
        Draw.Backdrop(g, _client);
        const TextFormatFlags single = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

        Draw.IconTile(g, _headerTile, Palette.Violet, Glyph.Help, 24);
        Draw.Text(g, SetupGuide.Title, _titleFont, _titleRect, Palette.Text, single);
        Draw.Text(g, SetupGuide.Subtitle, _subtitleFont, _subtitleRect, Palette.Faint, single);

        Draw.Glass(g, _leftCard, 20);
        Draw.Glass(g, _rightCard, 20);
        foreach (var row in _rows)
        {
            // Number in a violet disc.
            using (var disc = Draw.Rounded(row.Badge, row.Badge.Height / 2f))
            using (var fill = new LinearGradientBrush(new Rectangle(row.Badge.X, row.Badge.Y - 1, row.Badge.Width, row.Badge.Height + 2), Palette.PrimaryTop, Palette.PrimaryBottom, 90f))
                g.FillPath(fill, disc);
            Draw.Text(g, row.Number.ToString(), _strongFont, row.Badge, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            Draw.Text(g, row.Step.Title, _stepFont, row.Title, Palette.Text, single | TextFormatFlags.VerticalCenter);
            Draw.Text(g, row.Step.Body, _bodyFont, row.Body, Palette.Muted, TextFormatFlags.WordBreak);

            if (row.Qr.Width > 0) PaintQr(g, row.Qr);
            if (row.Url.Width > 0)
                Draw.Text(g, ShortUrl(row.Step.Url!), _strongFont, row.Url, Palette.AccentLight, single);
            if (row.Well.Width > 0 && row.Step.Commands is { } commands)
            {
                Draw.Well(g, row.Well, 12);
                int lineHeight = Draw.Measure("0", _monoFont).Height + 4;
                for (int i = 0; i < commands.Count; i++)
                    Draw.Text(g, commands[i], _monoFont, new Rectangle(row.Well.X + 14, row.Well.Y + 9 + i * lineHeight, row.Well.Width - 28, lineHeight),
                        Palette.Text, single);
            }
        }
    }

    private void PaintQr(Graphics g, Rectangle r)
    {
        // White rounded square: phone cameras read the code better with a quiet zone around it.
        using (var path = Draw.Rounded(r, 14))
        using (var white = new SolidBrush(Color.White))
            g.FillPath(white, path);
        const int quiet = 10;
        int modules = _qr.GetLength(0);
        var cell = Math.Max(1, (r.Width - 2 * quiet) / modules);
        var side = cell * modules;
        int qx = r.X + (r.Width - side) / 2, qy = r.Y + (r.Height - side) / 2;
        using var black = new SolidBrush(Color.Black);
        for (int row = 0; row < modules; row++)
        for (int col = 0; col < modules; col++)
            if (_qr[row, col]) g.FillRectangle(black, qx + col * cell, qy + row * cell, cell, cell);
    }

    private static string ShortUrl(string url) => url.StartsWith("https://") ? url["https://".Length..] : url;

    // ------------------------------------------------------------------ actions

    private async void CopyText(PillButton? button, string text)
    {
        if (Clipboard is null || button is null) return;
        await Clipboard.SetTextAsync(text);
        ResetCopied();
        _copied = button;
        button.Text = SetupGuide.CopiedText;
        button.Glyph = Glyph.Check;
        DoLayout(_client);
        _copiedTimer.Start();
    }

    private void ResetCopied()
    {
        _copiedTimer.Stop();
        if (_copied is null) return;
        _copied.Text = SetupGuide.CopyText;
        _copied.Glyph = Glyph.Copy;
        _copied = null;
        DoLayout(_client);
    }

    private sealed class Surface(GuideWindow owner) : PaintedControl
    {
        protected override void Paint(Graphics g) => owner.Paint(g);
    }
}

/// <summary>QR codes as module grids, painted by the windows.</summary>
internal static class Qr
{
    /// <summary>Dark modules of the QR code, without the built-in quiet zone (the white square adds its own).</summary>
    public static bool[,] Modules(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var matrix = data.ModuleMatrix;
        const int zone = 4;
        int size = matrix.Count - 2 * zone;
        var modules = new bool[size, size];
        for (int r = 0; r < size; r++)
        for (int c = 0; c < size; c++)
            modules[r, c] = matrix[r + zone][c + zone];
        return modules;
    }
}
