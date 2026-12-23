using System.Drawing;
using Avalonia.Threading;
using QRCoder;
using AC = Avalonia.Controls;

namespace Mobilepad.Companion.Gui;

/// <summary>
/// First steps, one at a time: get the app with a QR code, connect (the window notices the phone and
/// moves on by itself), then try the buttons on the live controller. What only matters when something
/// fails (<see cref="SetupGuide"/>: ports, adb, permissions) is behind a button of its own. Opens by
/// itself the first time the companion runs.
/// </summary>
internal sealed class GuideWindow : AC.Window
{
    private enum Page { App, Connect, Play, Help }

    private readonly CompanionServer _server;
    private readonly AdbBridge _adb;
    private readonly bool[,] _appQr, _connectQr;
    private readonly string _address;
    private readonly Surface _surface;
    private readonly LiveView _live;
    private readonly AC.Canvas _overlay = new();
    private readonly PillButton _back = new(), _next = new(), _help = new(), _open = new(), _copy = new(), _copyCommands = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private DateTime _copiedUntil;
    private PillButton? _copied;
    private Page _page = Page.App;
    private bool _hadPhone;
    private (ControllerState State, bool Live) _shown;

    private readonly Font _bigFont = Fonts.Px(Fonts.Display, 30, Weight.Bold), _cardFont = Fonts.Px(Fonts.Display, 19, Weight.Bold),
        _bodyFont = Fonts.Px(Fonts.Body, 15), _smallFont = Fonts.Px(Fonts.Body, 13), _pillFont = Fonts.Px(Fonts.Body, 14, Weight.Bold),
        _addressFont = Fonts.Px(Fonts.Mono, 15, Weight.Bold), _monoFont = Fonts.Px(Fonts.Mono, 12.5f), _stepFont = Fonts.Px(Fonts.Display, 15, Weight.Bold);

    private const TextFormatFlags Centred = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak;
    private const int Edge = 32;
    private Size _client;

    private readonly string AppTitle = L.T("Installa l'app sul telefono", "Get the app on your phone", "在手机上安装应用", "在手機上安裝 App", "スマホにアプリを入れる", "Instale o app no celular");
    private readonly string AppText = L.T("Inquadra il codice con la fotocamera", "Point the phone's camera at the code", "用手机相机扫描二维码", "用手機相機掃描 QR 碼", "スマホのカメラでコードを読み取ります", "Aponte a câmera do celular para o código");
    private readonly string ConnectTitle = L.T("Apri l'app e tocca Gioca", "Open the app and tap Play", "打开应用，点按“游玩”", "開啟 App，點按「遊玩」", "アプリを開いて「プレイ」をタップ", "Abra o app e toque em Jogar");
    private readonly string WifiText = L.T("Sulla stessa rete. Se non lo trova, scansiona questo codice nell'app.", "On the same network. If it is not found, scan this code in the app.", "连接同一网络。如果找不到，请在应用中扫描此码。", "連接同一網路。如果找不到，請在 App 中掃描此碼。", "同じネットワークに接続します。見つからないときはアプリでこのコードを読み取ります。", "Na mesma rede. Se ele não achar, escaneie este código no app.");
    private readonly string CableTitle = L.T("Cavo", "Cable", "数据线", "傳輸線", "ケーブル", "Cabo");
    private readonly string CableText = L.T("La risposta più veloce. Attiva il debug USB sul telefono e collega il cavo.", "The fastest response. Turn on USB debugging on the phone and plug it in.", "响应最快。在手机上开启 USB 调试，然后接上数据线。", "反應最快。在手機上開啟 USB 偵錯，然後接上傳輸線。", "反応が最速です。スマホで USB デバッグをオンにしてケーブルをつなぎます。", "A resposta mais rápida. Ative a depuração USB no celular e ligue o cabo.");
    private readonly string PlayTitle = L.T("Provalo!", "Try it!", "试一试！", "試試看！", "試してみよう！", "Experimente!");
    private readonly string PlayWaiting = L.T("Collega il telefono per provarlo", "Connect the phone to try it", "连接手机后即可试用", "連接手機後即可試用", "スマホをつなぐと試せます", "Conecte o celular para testar");
    private readonly string PlayText = L.T("Premi i pulsanti sul telefono: si accendono qui.", "Press buttons on the phone: they light up here.", "在手机上按下按钮，这里会亮起。", "在手機上按下按鈕，這裡會亮起。", "スマホのボタンを押すと、ここが光ります。", "Aperte os botões no celular: eles acendem aqui.");
    private readonly string HelpTitle = L.T("Non si collega?", "Not connecting?", "无法连接？", "無法連線？", "つながらないとき", "Não conectou?");
    private readonly string NextText = L.T("Avanti", "Next", "下一步", "下一步", "次へ", "Próximo"), BackText = L.T("Indietro", "Back", "返回", "返回", "戻る", "Voltar"),
        DoneText = L.T("Fatto", "Done", "完成", "完成", "完了", "Concluir");

    /// <summary>False once the window has closed: the companion then builds a new one.</summary>
    public bool IsAlive { get; private set; } = true;

    public GuideWindow(CompanionServer server, AdbBridge adb)
    {
        _server = server;
        _adb = adb;
        var addresses = CompanionServer.LocalAddresses();
        _address = addresses.Count > 0 ? $"{addresses[0]}:{server.Port}" : "";
        _appQr = Qr.Modules(SetupGuide.ReleasesUrl);
        _connectQr = Qr.Modules($"mobilepad://connect?c={string.Join("_", addresses)}_{server.Port}");
        _hadPhone = server.Sessions.Count > 0;

        Title = $"Mobilepad · {SetupGuide.Title}";
        Icon = App.WindowIcon();
        Background = new Avalonia.Media.SolidColorBrush(Gdi.C(Palette.Background));
        WindowStartupLocation = AC.WindowStartupLocation.CenterOwner;
        (Width, Height, MinWidth, MinHeight) = (900, 620, 800, 580);

        _surface = new Surface(this);
        _live = new LiveView(this) { IsHitTestVisible = false };
        Content = new AC.Panel { Children = { _surface, _overlay } };
        _overlay.Children.Add(_live);
        Setup(_back, BackText, "", false, () => Go(_page == Page.Help ? Page.Connect : _page - 1));
        Setup(_next, NextText, "", true, () => { if (_page == Page.Play) Close(); else Go(_page + 1); });
        Setup(_help, HelpTitle, Glyph.Help, false, () => Go(Page.Help));
        Setup(_open, SetupGuide.OpenText, "", false, () => Desktop.Open(SetupGuide.ReleasesUrl));
        Setup(_copy, SetupGuide.CopyText, Glyph.Copy, false, () => CopyText(_copy, SetupGuide.ReleasesUrl));
        Setup(_copyCommands, SetupGuide.CopyText, Glyph.Copy, false, () => CopyText(_copyCommands, string.Join("\n", SetupGuide.UinputCommands)));

        SizeChanged += (_, e) =>
        {
            _client = new Size((int)e.NewSize.Width, (int)e.NewSize.Height);
            DoLayout();
        };
        Action changed = () => Dispatcher.UIThread.Post(PhonesChanged);
        Action status = () => Dispatcher.UIThread.Post(DoLayout);
        server.SessionsChanged += changed;
        adb.StatusChanged += status;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
        Closed += (_, _) =>
        {
            IsAlive = false;
            _timer.Stop();
            server.SessionsChanged -= changed;
            adb.StatusChanged -= status;
        };
    }

    private void Setup(PillButton b, string text, string glyph, bool primary, Action click)
    {
        (b.Text, b.Glyph, b.Primary, b.Font, b.IconSize) = (text, glyph, primary, _pillFont, 15);
        b.Click += click;
        _overlay.Children.Add(b);
    }

    private PhoneSession? Phone => _server.Sessions.FirstOrDefault();

    private void Go(Page page)
    {
        _page = page;
        DoLayout();
    }

    /// <summary>A phone that connects while the guide explains how is the answer: on to trying it.</summary>
    private void PhonesChanged()
    {
        bool has = _server.Sessions.Count > 0;
        if (has && !_hadPhone && _page != Page.Play) _page = Page.Play;
        _hadPhone = has;
        DoLayout();
    }

    private void Tick()
    {
        if (_copied is not null && DateTime.UtcNow > _copiedUntil)
        {
            (_copied.Text, _copied.Glyph) = (SetupGuide.CopyText, Glyph.Copy);
            _copied = null;
            DoLayout();
        }
        if (_page == Page.Play && Phone is { } p && (p.State, p.HasState) != _shown) _live.InvalidateVisual();
    }

    // ------------------------------------------------------------------ layout

    private void DoLayout()
    {
        if (_client.Width <= 0 || _client.Height <= 0) return;
        const int height = 46;
        int y = _client.Height - Edge - height + 6;
        void Put(PillButton b, bool visible, Func<int, int> x)
        {
            b.IsVisible = visible;
            int w = Math.Max(b.PreferredWidth(height), b == _next ? 150 : 0);
            PaintedControl.Place(b, new Rectangle(x(w), y, w, height));
        }
        _next.Text = _page == Page.Play ? DoneText : NextText;
        Put(_back, _page != Page.App, _ => Edge);
        Put(_next, _page != Page.Help, w => _client.Width - Edge - w);
        int nextLeft = _client.Width - Edge - Math.Max(150, _next.PreferredWidth(height));
        Put(_help, _page == Page.Connect, w => nextLeft - 10 - w);

        y = AppQrRect().Bottom + 52;
        int openWidth = _open.PreferredWidth(36), copyWidth = _copy.PreferredWidth(36), left = (_client.Width - openWidth - copyWidth - 8) / 2;
        _open.IsVisible = _copy.IsVisible = _page == Page.App;
        PaintedControl.Place(_open, new Rectangle(left, y, openWidth, 36));
        PaintedControl.Place(_copy, new Rectangle(left + openWidth + 8, y, copyWidth, 36));
        _copyCommands.IsVisible = _page == Page.Help;
        if (_page == Page.Help)
        {
            var well = HelpCards()[^1].Well;
            int w = _copyCommands.PreferredWidth(32);
            PaintedControl.Place(_copyCommands, new Rectangle(well.Right - w - 8, well.Y + 8, w, 32));
        }

        _live.IsVisible = _page == Page.Play;
        PaintedControl.Place(_live, Rectangle.FromLTRB(Edge, 126, _client.Width - Edge, _client.Height - Edge - height - 4));
        _live.InvalidateVisual();
        _surface.InvalidateVisual();
    }

    private Rectangle AppQrRect()
    {
        int side = Math.Clamp(_client.Height - 360, 200, 340);
        return new Rectangle((_client.Width - side) / 2, 142, side, side);
    }

    // ------------------------------------------------------------------ paint

    private void Paint(Graphics g)
    {
        if (_client.Width <= 0) return;
        Draw.Backdrop(g, _client);
        if (_page != Page.Help) PaintDots(g);
        switch (_page)
        {
            case Page.App: PaintApp(g); break;
            case Page.Connect: PaintConnect(g); break;
            case Page.Play:
                Heading(g, Phone is null ? PlayWaiting : PlayTitle, Phone is null ? "" : PlayText);
                break;
            default: PaintHelp(g); break;
        }
    }

    private void Heading(Graphics g, string title, string text)
    {
        Draw.Text(g, title, _bigFont, new Rectangle(Edge, 36, _client.Width - 2 * Edge, 44), Palette.Text, Centred);
        Draw.Text(g, text, _bodyFont, new Rectangle(Edge, 84, _client.Width - 2 * Edge, 26), Palette.Muted, Centred);
    }

    /// <summary>Where we are, between the two buttons at the bottom.</summary>
    private void PaintDots(Graphics g)
    {
        int at = (int)_page, x = (_client.Width - 58) / 2, y = _client.Height - Edge - 22;
        for (int i = 0; i < 3; i++)
        {
            int w = i == at ? 26 : 8;
            using var dot = Draw.Rounded(new RectangleF(x, y, w, 8), 4);
            using var fill = new SolidBrush(i <= at ? Palette.Accent : Color.FromArgb(50, Color.White));
            g.FillPath(fill, dot);
            x += w + 8;
        }
    }

    private void PaintApp(Graphics g)
    {
        Heading(g, AppTitle, AppText);
        var r = AppQrRect();
        g.Glow(new PointF(r.X + r.Width / 2f, r.Y + r.Height / 2f), r.Width, Palette.GlowViolet, 90);
        PaintQr(g, _appQr, r, 22);
        Draw.Text(g, SetupGuide.ReleasesUrl["https://".Length..], _pillFont, new Rectangle(Edge, r.Bottom + 18, _client.Width - 2 * Edge, 24), Palette.AccentLight, Centred);
    }

    private void PaintConnect(Graphics g)
    {
        Heading(g, ConnectTitle, "");
        const int gap = 16;
        int top = 104, bottom = _client.Height - Edge - 66, width = (_client.Width - 2 * Edge - gap) / 2;
        var wifi = new Rectangle(Edge, top, width, bottom - top);
        var cable = new Rectangle(wifi.Right + gap, top, width, bottom - top);

        Card(g, wifi, Palette.Violet, Glyph.Phone, "Wi‑Fi", WifiText);
        int side = Math.Min(wifi.Width - 48, wifi.Height - 190);
        PaintQr(g, _connectQr, new Rectangle(wifi.X + (wifi.Width - side) / 2, wifi.Y + 138, side, side), 16);
        Draw.Text(g, _address, _addressFont, new Rectangle(wifi.X, wifi.Bottom - 38, wifi.Width, 24), Palette.Text, Centred);

        Card(g, cable, Palette.Orange, Glyph.Usb, CableTitle, CableText);
        PaintCable(g, new Rectangle(cable.X + 24, cable.Y + 138, cable.Width - 48, cable.Height - 200));
        var usb = _adb.Status;
        if (usb.StartsWith("USB:") || usb.StartsWith("USB：")) usb = usb[4..].TrimStart();
        bool ready = usb.Contains('→');
        int textWidth = Math.Min(Draw.Measure(usb, _smallFont).Width, cable.Width - 72);
        int x = cable.X + (cable.Width - textWidth - 22) / 2;
        Draw.Dot(g, new PointF(x + 6, cable.Bottom - 27), 8, ready ? Palette.Success : Palette.Warning);
        Draw.Text(g, usb, _smallFont, new Rectangle(x + 22, cable.Bottom - 38, textWidth + 4, 22), Palette.Muted, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
    }

    private void Card(Graphics g, Rectangle r, (Color Top, Color Bottom) hue, string glyph, string title, string text)
    {
        Draw.Glass(g, r, 24);
        Draw.IconTile(g, new Rectangle(r.X + 24, r.Y + 22, 42, 42), hue, glyph, 22);
        Draw.Text(g, title, _cardFont, new Rectangle(r.X + 80, r.Y + 22, r.Width - 104, 42), Palette.Text, TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        Draw.Text(g, text, _bodyFont, new Rectangle(r.X + 24, r.Y + 76, r.Width - 48, 60), Palette.Muted, TextFormatFlags.WordBreak);
    }

    /// <summary>A phone, its cable and the computer.</summary>
    private static void PaintCable(Graphics g, Rectangle r)
    {
        float cy = r.Y + r.Height / 2f, s = Math.Min(r.Width / 300f, r.Height / 120f), cx = r.X + r.Width / 2f;
        RectangleF B(float x, float y, float w, float h) => new(cx + x * s, cy + y * s, w * s, h * s);
        void Box(RectangleF b, float radius, Color top, Color bottom)
        {
            using var path = Draw.Rounded(b, radius * s);
            using (var fill = new LinearGradientBrush(new RectangleF(b.X, b.Y - 1, b.Width, b.Height + 2), top, bottom, 90f)) g.FillPath(fill, path);
            using var pen = new Pen(Color.FromArgb(90, Color.White), 1.4f);
            g.DrawPath(pen, path);
        }
        using (var wire = new GraphicsPath())
        {
            wire.AddBezier(new(cx - 44 * s, cy), new(cx - 10 * s, cy + 46 * s), new(cx + 6 * s, cy - 46 * s), new(cx + 40 * s, cy));
            using var glow = new Pen(Color.FromArgb(70, 0xFF, 0x9B, 0x55), 9 * s);
            using var pen = new Pen(Color.FromArgb(0xFF, 0x9B, 0x55), 3.5f * s);
            g.DrawPath(glow, wire);
            g.DrawPath(pen, wire);
        }
        var ink = Color.FromArgb(0x08, 0x06, 0x0F);
        Box(B(-140, -26, 96, 52), 10, ink, ink);
        Box(B(-136, -22, 88, 44), 7, Color.FromArgb(0x7B, 0x3F, 0xF2), Color.FromArgb(0x54, 0x19, 0xC2));
        Icons.Draw(g, Glyph.Game, B(-110, -18, 36, 36), Color.White);
        Box(B(40, -44, 100, 68), 9, ink, ink);
        Box(B(44, -40, 92, 60), 6, Palette.Orange.Top, Palette.Orange.Bottom);
        Icons.Draw(g, Glyph.Play, B(74, -26, 32, 32), Color.White);
        Box(B(84, 24, 12, 13), 1, Color.FromArgb(0x4A, 0x43, 0x68), Color.FromArgb(0x2C, 0x26, 0x44));
        Box(B(66, 36, 48, 6), 3, Color.FromArgb(0x4A, 0x43, 0x68), Color.FromArgb(0x2C, 0x26, 0x44));
    }

    private sealed record HelpCard(GuideStep Step, (Color Top, Color Bottom) Hue, string Glyph, Rectangle Card, Rectangle Body, Rectangle Well);

    private int MonoLine => Draw.Measure("0", _monoFont).Height + 3;

    /// <summary>The details of the README, for when something does not work: one card under the other.</summary>
    private List<HelpCard> HelpCards()
    {
        var steps = SetupGuide.Steps(GuideOs.Linux).ToDictionary(s => s.Id);
        var cards = new List<HelpCard>();
        int y = 80, x = Edge + 60, width = _client.Width - Edge - x - 20;
        foreach (var (id, hue, glyph) in new[] { ("wifi", Palette.Violet, Glyph.Phone), ("usb", Palette.Orange, Glyph.Usb), ("uinput", Palette.Teal, Glyph.Lab) })
        {
            var step = steps[id];
            var body = new Rectangle(x, y + 36, width, Draw.Measure(step.Body, _smallFont, width, TextFormatFlags.WordBreak).Height + 2);
            var well = step.Commands is { } list ? new Rectangle(x, body.Bottom + 8, width, list.Count * MonoLine + 14) : Rectangle.Empty;
            var card = Rectangle.FromLTRB(Edge, y, _client.Width - Edge, (well.Height > 0 ? well.Bottom : body.Bottom) + 14);
            cards.Add(new HelpCard(step, hue, glyph, card, body, well));
            y = card.Bottom + 10;
        }
        return cards;
    }

    private void PaintHelp(Graphics g)
    {
        Draw.Text(g, HelpTitle, _bigFont, new Rectangle(Edge, 26, _client.Width - 2 * Edge, 44), Palette.Text, TextFormatFlags.SingleLine);
        foreach (var c in HelpCards())
        {
            Draw.Glass(g, c.Card, 18);
            Draw.IconTile(g, new Rectangle(c.Card.X + 14, c.Card.Y + 14, 34, 34), c.Hue, c.Glyph, 18);
            Draw.Text(g, c.Step.Title, _stepFont, new Rectangle(c.Body.X, c.Card.Y + 12, c.Body.Width, 22), Palette.Text, TextFormatFlags.SingleLine);
            Draw.Text(g, c.Step.Body, _smallFont, c.Body, Palette.Muted, TextFormatFlags.WordBreak);
            if (c.Step.Commands is not { } list) continue;
            Draw.Well(g, c.Well, 12);
            for (int i = 0; i < list.Count; i++)
                Draw.Text(g, list[i], _monoFont, new Rectangle(c.Well.X + 14, c.Well.Y + 7 + i * MonoLine, c.Well.Width - 130, MonoLine), Palette.Text, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    private static void PaintQr(Graphics g, bool[,] code, Rectangle r, float radius)
    {
        // White rounded square: phone cameras read the code better with a quiet zone around it.
        using (var path = Draw.Rounded(r, radius))
        using (var white = new SolidBrush(Color.White))
            g.FillPath(white, path);
        int modules = code.GetLength(0), quiet = Math.Max(10, r.Width / 14);
        var cell = Math.Max(1, (r.Width - 2 * quiet) / modules);
        int qx = r.X + (r.Width - cell * modules) / 2, qy = r.Y + (r.Height - cell * modules) / 2;
        using var black = new SolidBrush(Color.Black);
        for (int row = 0; row < modules; row++)
        for (int col = 0; col < modules; col++)
            if (code[row, col]) g.FillRectangle(black, qx + col * cell, qy + row * cell, cell, cell);
    }

    private void PaintLive(Graphics g, Rectangle area)
    {
        var phone = Phone;
        bool live = phone is not null;
        _shown = (phone?.State ?? default, phone?.HasState ?? false);
        using (live ? null : g.Opacity(0.35)) ControllerPainter.Paint(g, area, phone?.State ?? default, live, RenderScaling);
    }

    private async void CopyText(PillButton button, string text)
    {
        if (Clipboard is null) return;
        await Clipboard.SetTextAsync(text);
        if (_copied is not null) (_copied.Text, _copied.Glyph) = (SetupGuide.CopyText, Glyph.Copy);
        (_copied, _copiedUntil) = (button, DateTime.UtcNow.AddMilliseconds(1600));
        (button.Text, button.Glyph) = (SetupGuide.CopiedText, Glyph.Check);
        DoLayout();
    }

    private sealed class LiveView(GuideWindow owner) : PaintedControl
    {
        protected override void Paint(Graphics g) => owner.PaintLive(g, new Rectangle(0, 0, (int)Bounds.Width, (int)Bounds.Height));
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
