using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace Mobilepad.Companion;

/// <summary>
/// "How to set up" (<see cref="SetupGuide"/>): numbered steps, painted like the companion window.
/// Left: installing the app, with a QR code for the download page. Right: the links, what this
/// system needs and how to check the controller. Opens by itself the first time the companion runs.
/// </summary>
public sealed class GuideForm : Form
{
    private sealed class Row(GuideStep step, int number)
    {
        public GuideStep Step { get; } = step;
        public int Number { get; } = number;
        public PillButton? Copy, Open;
        public Rectangle Badge, Title, Body, Qr, Url, Well;
    }

    private readonly List<Row> _rows = [];
    private readonly Image _qr;
    private readonly System.Windows.Forms.Timer _copiedTimer = new() { Interval = 1600 };
    private PillButton? _copied;

    // Fonts, rebuilt when the window moves to a monitor with another DPI.
    private float _scale = 1f;
    private Font _titleFont = null!, _subtitleFont = null!, _stepFont = null!, _bodyFont = null!, _strongFont = null!,
        _monoFont = null!, _pillFont = null!, _iconFont = null!, _smallIconFont = null!;

    private Bitmap? _backdrop;
    private Rectangle _headerTile, _titleRect, _subtitleRect, _leftCard, _rightCard;

    public GuideForm()
    {
        var steps = SetupGuide.Steps(GuideOs.Windows);
        for (int i = 0; i < steps.Count; i++) _rows.Add(new Row(steps[i], i + 1));
        _qr = MainForm.QrImage(SetupGuide.ReleasesUrl);

        // Layout is computed in code from DeviceDpi, so no WinForms auto-scaling on top of it.
        AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Text = $"Mobilepad · {SetupGuide.Title}";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;

        foreach (var row in _rows)
        {
            var step = row.Step;
            if (step.Url is { } url)
            {
                row.Open = NewButton(SetupGuide.OpenText, "", primary: true);
                row.Open.Click += (_, _) => OpenUrl(url);
                row.Copy = NewButton(SetupGuide.CopyText, Glyph.Copy, primary: false);
                row.Copy.Click += (_, _) => CopyText(row.Copy, url);
            }
            else if (step.Commands is { } commands)
            {
                row.Copy = NewButton(SetupGuide.CopyText, Glyph.Copy, primary: false);
                row.Copy.Click += (_, _) => CopyText(row.Copy, string.Join(Environment.NewLine, commands));
            }
        }
        _copiedTimer.Tick += (_, _) => ResetCopied();

        ApplyScale();
        // Tall enough for every step at the starting width: nothing to scroll.
        var width = S(1060);
        var height = DoLayout(new Size(width, S(4000)));
        var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize = new Size(Math.Min(width, screen.Width - S(40)), Math.Clamp(height, S(480), Math.Max(S(480), screen.Height - S(80))));
    }

    private PillButton NewButton(string text, string glyph, bool primary)
    {
        var b = new PillButton { Text = text, Glyph = glyph, Primary = primary };
        Controls.Add(b);
        return b;
    }

    private int S(float value) => (int)Math.Round(value * _scale);

    private void ApplyScale()
    {
        _scale = DeviceDpi / 96f;
        foreach (var font in new[] { _titleFont, _subtitleFont, _stepFont, _bodyFont, _strongFont, _monoFont, _pillFont, _iconFont, _smallIconFont })
            font?.Dispose();
        _titleFont = Fonts.Px(Fonts.Display, S(24), FontStyle.Bold);
        _subtitleFont = Fonts.Px(Fonts.Body, S(13));
        _stepFont = Fonts.Px(Fonts.Display, S(15.5f), FontStyle.Bold);
        _bodyFont = Fonts.Px(Fonts.Body, S(13.5f));
        _strongFont = Fonts.Px(Fonts.Body, S(13), FontStyle.Bold);
        _monoFont = Fonts.Px(Fonts.Mono, S(12.5f));
        _pillFont = Fonts.Px(Fonts.Body, S(13), FontStyle.Bold);
        _iconFont = Fonts.Px(Fonts.Icons, S(20));
        _smallIconFont = Fonts.Px(Fonts.Icons, S(13));
        foreach (var row in _rows)
        foreach (var button in new[] { row.Open, row.Copy })
        {
            if (button is null) continue;
            button.Font = _pillFont;
            button.IconFont = _smallIconFont;
        }
        MinimumSize = SizeFromClientSize(new Size(S(900), S(480)));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.DarkTitleBar(Handle, Theme.Background);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplyScale();
        DoLayout(ClientSize);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        DoLayout(ClientSize);
    }

    protected override void OnResize(EventArgs e)
    {
        _backdrop?.Dispose();
        _backdrop = null;
        base.OnResize(e);
    }

    // ------------------------------------------------------------------ layout

    /// <summary>Places everything for a client of this size; returns the height the content needs.</summary>
    private int DoLayout(Size client)
    {
        // Controls.Add in the constructor lays out before the fonts exist.
        if (_pillFont is null || client.Width <= 0 || client.Height <= 0) return 0;
        int margin = S(24), gap = S(16), pad = S(20), qrMax = S(190), qrMin = S(110);

        _headerTile = new Rectangle(margin, S(20), S(44), S(44));
        var titleSize = Draw.Measure(SetupGuide.Title, _titleFont);
        var subtitleSize = Draw.Measure(SetupGuide.Subtitle, _subtitleFont);
        var textTop = _headerTile.Top + (_headerTile.Height - titleSize.Height - subtitleSize.Height) / 2;
        _titleRect = new Rectangle(_headerTile.Right + S(14), textTop, client.Width - _headerTile.Right - S(14) - margin, titleSize.Height);
        _subtitleRect = new Rectangle(_titleRect.X + S(1), _titleRect.Bottom, _titleRect.Width, subtitleSize.Height);

        var top = _headerTile.Bottom + S(20);
        var bottom = client.Height - margin;

        // Left card: the first step, stacked (text under the badge) with the QR code.
        int leftWidth = Math.Clamp(client.Width * 30 / 100, S(290), S(330));
        _leftCard = new Rectangle(margin, top, leftWidth, bottom - top);
        // The QR code gives way first when the window is short.
        int leftFixed = Place(_rows[0], _leftCard, _leftCard.Y + pad, stacked: true, qrSize: 0) - _leftCard.Y + pad;
        int qrSize = Math.Clamp(_leftCard.Height - leftFixed, qrMin, qrMax);
        int leftNeeded = Place(_rows[0], _leftCard, _leftCard.Y + pad, stacked: true, qrSize) + pad;

        // Right card: every other step, one under the other.
        int x = _leftCard.Right + gap;
        _rightCard = new Rectangle(x, top, client.Width - margin - x, bottom - top);
        int rightNeeded = PlaceRight(S(18)) + pad;
        // A taller window spreads the steps a little instead of leaving the card half empty.
        int spare = (_rightCard.Bottom - rightNeeded) / Math.Max(1, _rows.Count - 2);
        if (spare > 0) PlaceRight(S(18) + Math.Min(spare, S(20)));

        Invalidate();
        return Math.Max(leftNeeded - qrSize + qrMax, rightNeeded) + margin;
    }

    private int PlaceRight(int stepGap)
    {
        int y = _rightCard.Y + S(20);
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
        int pad = S(20), badge = S(28), buttonHeight = S(30);
        int left = card.X + pad, right = card.Right - pad;
        row.Badge = new Rectangle(left, y, badge, badge);
        int textX = row.Badge.Right + S(12);
        row.Title = Rectangle.FromLTRB(textX, y, right, y + badge);
        int bodyX = stacked ? left : textX;
        int bodyWidth = right - bodyX;
        y = row.Badge.Bottom + S(stacked ? 10 : 2);
        int bodyHeight = Draw.Measure(step.Body, _bodyFont, bodyWidth, TextFormatFlags.WordBreak).Height;
        row.Body = new Rectangle(bodyX, y, bodyWidth, bodyHeight);
        y = row.Body.Bottom;

        row.Qr = row.Url = row.Well = Rectangle.Empty;
        if (step.Url is not null)
        {
            if (stacked)
            {
                y += S(14);
                row.Qr = new Rectangle(card.X + (card.Width - qrSize) / 2, y, qrSize, qrSize);
                y = row.Qr.Bottom + S(6);
            }
            y += S(8);
            row.Url = new Rectangle(bodyX, y, bodyWidth, Draw.Measure("0", _strongFont).Height);
            y = row.Url.Bottom;
        }
        else if (step.Commands is { } commands)
        {
            y += S(10);
            int lineHeight = Draw.Measure("0", _monoFont).Height + S(4);
            row.Well = new Rectangle(bodyX, y, bodyWidth, commands.Count * lineHeight + S(18));
            y = row.Well.Bottom;
        }

        // Buttons under the link or the commands.
        if (row.Open is not null || row.Copy is not null)
        {
            y += S(10);
            int bx = bodyX;
            foreach (var button in new[] { row.Open, row.Copy })
            {
                if (button is null) continue;
                button.Bounds = new Rectangle(bx, y, button.PreferredWidth(buttonHeight), buttonHeight);
                bx = button.Right + S(8);
            }
            y += buttonHeight;
        }
        return y;
    }

    // ------------------------------------------------------------------ paint

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        if (_backdrop is null || _backdrop.Size != ClientSize)
        {
            _backdrop?.Dispose();
            _backdrop = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
            using var bg = Graphics.FromImage(_backdrop);
            Draw.HighQuality(bg);
            Draw.Backdrop(bg, ClientSize);
        }
        e.Graphics.DrawImageUnscaled(_backdrop, 0, 0);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Draw.HighQuality(g);
        var single = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

        Draw.IconTile(g, _headerTile, Theme.Violet, Glyph.Help, _iconFont);
        Draw.Text(g, SetupGuide.Title, _titleFont, _titleRect, Theme.Text, single);
        Draw.Text(g, SetupGuide.Subtitle, _subtitleFont, _subtitleRect, Theme.Faint, single);

        Draw.Glass(g, _leftCard, S(20));
        Draw.Glass(g, _rightCard, S(20));
        foreach (var row in _rows)
        {
            // Number in a violet disc.
            using (var disc = Draw.Rounded(row.Badge, row.Badge.Height / 2f))
            using (var fill = new LinearGradientBrush(new Rectangle(row.Badge.X, row.Badge.Y - 1, row.Badge.Width, row.Badge.Height + 2), Theme.PrimaryTop, Theme.PrimaryBottom, 90f))
                g.FillPath(fill, disc);
            Draw.Text(g, row.Number.ToString(), _strongFont, row.Badge, Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            Draw.Text(g, row.Step.Title, _stepFont, row.Title, Theme.Text, single | TextFormatFlags.VerticalCenter);
            Draw.Text(g, row.Step.Body, _bodyFont, row.Body, Theme.Muted, TextFormatFlags.WordBreak);

            if (row.Qr.Width > 0) PaintQr(g, row.Qr);
            if (row.Url.Width > 0)
                Draw.Text(g, ShortUrl(row.Step.Url!), _strongFont, row.Url, Theme.AccentLight, single);
            if (row.Well.Width > 0 && row.Step.Commands is { } commands)
            {
                Draw.Well(g, row.Well, S(12));
                int lineHeight = Draw.Measure("0", _monoFont).Height + S(4);
                for (int i = 0; i < commands.Count; i++)
                    Draw.Text(g, commands[i], _monoFont, new Rectangle(row.Well.X + S(14), row.Well.Y + S(9) + i * lineHeight, row.Well.Width - S(28), lineHeight),
                        Theme.Text, single);
            }
        }
    }

    private void PaintQr(Graphics g, Rectangle r)
    {
        // White rounded square: phone cameras read the code better with a quiet zone around it.
        using (var path = Draw.Rounded(r, S(14)))
        using (var white = new SolidBrush(Color.White))
            g.FillPath(white, path);
        var quiet = S(10);
        var previous = g.InterpolationMode;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        // Whole pixels per module, so every module has the same size.
        var cell = Math.Max(1, (r.Width - 2 * quiet) / _qr.Width);
        var side = cell * _qr.Width;
        g.DrawImage(_qr, new Rectangle(r.X + (r.Width - side) / 2, r.Y + (r.Height - side) / 2, side, side));
        g.InterpolationMode = previous;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
    }

    private static string ShortUrl(string url) => url.StartsWith("https://") ? url["https://".Length..] : url;

    // ------------------------------------------------------------------ actions

    private static void OpenUrl(string url)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Write($"{url}: {e.Message}");
        }
    }

    private void CopyText(PillButton? button, string text)
    {
        if (button is null) return;
        try
        {
            Clipboard.SetText(text);
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            return; // clipboard busy in another app
        }
        ResetCopied();
        _copied = button;
        button.Text = SetupGuide.CopiedText;
        button.Glyph = Glyph.Check;
        DoLayout(ClientSize);
        _copiedTimer.Start();
    }

    private void ResetCopied()
    {
        _copiedTimer.Stop();
        if (_copied is null) return;
        _copied.Text = SetupGuide.CopyText;
        _copied.Glyph = Glyph.Copy;
        _copied = null;
        DoLayout(ClientSize);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _copiedTimer.Dispose();
            _backdrop?.Dispose();
            _qr.Dispose();
        }
        base.Dispose(disposing);
    }
}
