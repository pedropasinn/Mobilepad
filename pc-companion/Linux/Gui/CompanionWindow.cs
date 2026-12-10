using System.Drawing;
using Avalonia.Input;
using Avalonia.Threading;
using AC = Avalonia.Controls;

namespace Mobilepad.Companion.Gui;

/// <summary>
/// Companion window in the style of the Android app (indigo backdrop, glass cards, icon tiles).
/// Left: how to connect (QR code, addresses, USB). Right: the connected phone's controller live, so
/// the player can press every button and move the sticks before playing, with the log in a second tab.
/// Everything except the log box and the pill buttons is painted; <see cref="DoLayout"/> places it.
/// </summary>
internal sealed class CompanionWindow : AC.Window
{
    private enum Tab { Controller, Log }

    private readonly CompanionServer _server;
    private readonly AdbBridge _adb;
    private readonly List<string> _addresses;
    private readonly bool[,] _qr;
    private readonly string _version = typeof(CompanionWindow).Assembly.GetName().Version?.ToString(3) ?? "";

    private readonly Surface _surface;
    private readonly AC.Canvas _overlay = new();
    private readonly AC.TextBox _log = new();
    private readonly PillButton _copy = new(), _clear = new(), _labButton = new(), _guideButton = new();
    private LabWindow? _labWindow;
    private GuideWindow? _guideWindow;
    private readonly DispatcherTimer _copiedTimer = new() { Interval = TimeSpan.FromMilliseconds(1600) };
    // Redraws the live controller about 60 times a second while it is on screen.
    private readonly DispatcherTimer _liveTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    private Tab _tab = Tab.Controller;
    private PhoneSession? _selected;

    private readonly string _connectTitle = L.T("Collega il telefono", "Connect your phone", "连接手机", "連接手機", "スマホを接続");
    private readonly string _instructions = L.T("Nell'app: \"Scansiona QR\" o \"Cerca\", oppure inserisci",
        "In the app: \"Scan QR\" or \"Search\", or enter", "在应用中：点“扫描二维码”或“搜索”，或输入", "在 App 中：點「掃描 QR 碼」或「搜尋」，或輸入", "アプリで「QR を読み取る」か「検索」、または次を入力");
    private readonly string _controllerTab = L.T("Controller", "Controller", "手柄", "手把", "コントローラー");
    private readonly string _logTab = L.T("Registro", "Log", "日志", "記錄", "ログ");
    private readonly string _copyText = L.T("Copia", "Copy", "复制", "複製", "コピー");
    private readonly string _copiedText = L.T("Copiato", "Copied", "已复制", "已複製", "コピーしました");

    private readonly Font _titleFont = Fonts.Px(Fonts.Display, 30, Weight.Bold), _subtitleFont = Fonts.Px(Fonts.Body, 13),
        _cardTitleFont = Fonts.Px(Fonts.Display, 17, Weight.Bold), _bodyFont = Fonts.Px(Fonts.Body, 13.5f),
        _captionFont = Fonts.Px(Fonts.Body, 11.5f, Weight.Bold), _addressFont = Fonts.Px(Fonts.Mono, 15, Weight.Bold),
        _pillFont = Fonts.Px(Fonts.Body, 13, Weight.Bold), _monoFont = Fonts.Px(Fonts.Mono, 12.5f);
    private const float SmallIconSize = 14;

    private Size _client;
    private Rectangle _headerTile, _titleRect, _subtitleRect, _pill;
    private Rectangle _connectCard, _connectTile, _connectTitleRect, _qrRect, _wifiCaption, _instructionsRect, _addressesRect;
    private Rectangle _usbDivider, _usbTile, _usbCaption, _usbText;
    private Rectangle _mainCard, _tabController, _tabLog, _content, _controllerArea, _valuesWell;

    private readonly record struct Hit(Rectangle Rect, Action Click);
    private readonly List<Hit> _hits = [];

    public CompanionWindow(CompanionServer server, AdbBridge adb, string[]? args = null)
    {
        _server = server;
        _adb = adb;
        _addresses = CompanionServer.LocalAddresses();
        _qr = Qr.Modules($"mobilepad://connect?c={string.Join("_", _addresses)}_{server.Port}");

        Title = $"Mobilepad Companion {_version}";
        Icon = App.WindowIcon();
        Background = new Avalonia.Media.SolidColorBrush(Gdi.C(Palette.Background));
        Width = 1100;
        Height = 700;
        MinWidth = 860;
        MinHeight = 600;

        _surface = new Surface(this);
        Content = new AC.Panel { Children = { _surface, _overlay } };

        App.StyleLog(_log);
        _log.FontFamily = new Avalonia.Media.FontFamily(Fonts.Mono);
        _log.FontSize = 12.5;

        Setup(_copy, _copyText, Glyph.Copy, primary: true, CopyAddresses);
        _copy.IsEnabled = _addresses.Count > 0;
        _copiedTimer.Tick += (_, _) =>
        {
            _copiedTimer.Stop();
            _copy.Text = _copyText;
            _copy.Glyph = Glyph.Copy;
            DoLayout();
        };
        Setup(_clear, L.T("Pulisci", "Clear", "清除", "清除", "クリア"), Glyph.Clear, primary: false, () => _log.Text = "");
        // Mobilepad Lab (labs/SPEC.md): measurements in a window of its own.
        Setup(_labButton, "Lab", Glyph.Lab, primary: false, OpenLab);
        // What to install where and how to connect (SetupGuide), also shown by itself on the first run.
        Setup(_guideButton, SetupGuide.Title, Glyph.Help, primary: false, OpenGuide);
        _overlay.Children.AddRange([_log, _copy, _clear, _labButton, _guideButton]);

        SizeChanged += (_, e) =>
        {
            _client = new Size((int)e.NewSize.Width, (int)e.NewSize.Height);
            DoLayout();
        };
        _surface.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left) return;
            var p = e.GetPosition(_surface);
            FindHit((int)p.X, (int)p.Y)?.Click();
        };
        _surface.PointerMoved += (_, e) =>
        {
            var p = e.GetPosition(_surface);
            _surface.Cursor = FindHit((int)p.X, (int)p.Y) is not null ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        };
        _liveTimer.Tick += (_, _) =>
        {
            if (_tab == Tab.Controller && _selected is not null) _surface.InvalidateVisual();
        };
        _liveTimer.Start();

        server.SessionsChanged += () => UiThread(DoLayout);
        // Someone who has connected a phone does not need the guide to open by itself any more.
        server.SessionsChanged += () => { if (server.Sessions.Count > 0) SetupGuide.MarkSeen(); };
        adb.StatusChanged += () => UiThread(DoLayout);
        Log.Written += line => UiThread(() => AppendLog(line));
        Log.Write(L.T($"In ascolto sulla porta {server.Port} ({string.Join(", ", _addresses)})",
                      $"Listening on port {server.Port} ({string.Join(", ", _addresses)})", $"正在监听端口 {server.Port}（{string.Join(", ", _addresses)}）", $"正在監聽連接埠 {server.Port}（{string.Join(", ", _addresses)}）", $"ポート {server.Port} で待機中（{string.Join(", ", _addresses)}）"));
        if (args is not null) AutoLab(args);
        // First run: the guide opens once, except in scripted Lab runs.
        bool scripted = args is not null && (args.Contains("--lab") || args.Contains("--show-lab"));
        if (!scripted && SetupGuide.IsFirstRun()) Opened += (_, _) => OpenGuide();
    }

    private void Setup(PillButton b, string text, string glyph, bool primary, Action click)
    {
        b.Text = text;
        b.Glyph = glyph;
        b.Primary = primary;
        b.Font = _pillFont;
        b.IconSize = SmallIconSize;
        b.Click += click;
    }

    private void AppendLog(string line)
    {
        _log.Text = (_log.Text ?? "") + line + "\n";
        _log.CaretIndex = _log.Text.Length;
    }

    private Hit? FindHit(int x, int y)
    {
        for (int i = _hits.Count - 1; i >= 0; i--)
            if (_hits[i].Rect.Contains(x, y)) return _hits[i];
        return null;
    }

    // ------------------------------------------------------------------ layout

    private void DoLayout()
    {
        if (_client.Width <= 0 || _client.Height <= 0) return;
        const int margin = 24, gap = 16, pad = 20, buttonHeight = 30;
        var client = _client;
        var sessions = _server.Sessions.ToList();
        if (_selected is null || !sessions.Contains(_selected)) _selected = sessions.FirstOrDefault();

        // Header: app tile, title and version; Lab and the status pill on the right.
        _headerTile = new Rectangle(margin, 20, 48, 48);
        var titleSize = Draw.Measure("Mobilepad", _titleFont);
        var subtitleSize = Draw.Measure("Companion", _subtitleFont);
        var headerTextTop = _headerTile.Top + (_headerTile.Height - titleSize.Height - subtitleSize.Height) / 2;
        _titleRect = new Rectangle(_headerTile.Right + 14, headerTextTop, titleSize.Width + 4, titleSize.Height);
        _subtitleRect = new Rectangle(_titleRect.X + 1, _titleRect.Bottom, 300, subtitleSize.Height);
        const int pillHeight = 38;
        var pillWidth = 42 + Draw.Measure(StatusText(), _pillFont).Width + 16;
        _pill = new Rectangle(client.Width - margin - pillWidth, _headerTile.Top + (_headerTile.Height - pillHeight) / 2, pillWidth, pillHeight);
        var labWidth = _labButton.PreferredWidth(pillHeight);
        var labRect = new Rectangle(_pill.X - 10 - labWidth, _pill.Y, labWidth, pillHeight);
        PaintedControl.Place(_labButton, labRect);
        var guideWidth = _guideButton.PreferredWidth(pillHeight);
        PaintedControl.Place(_guideButton, new Rectangle(labRect.X - 10 - guideWidth, _pill.Y, guideWidth, pillHeight));

        var top = _headerTile.Bottom + 22;
        var bottom = client.Height - margin;

        // ---- Left card: Wi-Fi (QR code, addresses) on top, USB at the bottom ----
        _connectCard = new Rectangle(margin, top, Math.Clamp(client.Width * 27 / 100, 264, 300), bottom - top);
        var inner = _connectCard.Width - 2 * pad;
        _connectTile = new Rectangle(_connectCard.X + pad, _connectCard.Y + pad, 34, 34);
        _connectTitleRect = new Rectangle(_connectTile.Right + 12, _connectTile.Y, inner - _connectTile.Width - 12, _connectTile.Height);

        const int usbTile = 30;
        var usbTextWidth = inner - usbTile - 12;
        var usbTextHeight = Draw.Measure(UsbText(), _bodyFont, usbTextWidth, TextFormatFlags.WordBreak).Height;
        var captionHeight = Draw.Measure("USB", _captionFont).Height;
        var usbHeight = Math.Max(usbTile, captionHeight + 3 + usbTextHeight);
        var usbTop = _connectCard.Bottom - pad - usbHeight;
        _usbDivider = new Rectangle(_connectCard.X + pad, usbTop - 16, inner, 1);
        _usbTile = new Rectangle(_connectCard.X + pad, usbTop, usbTile, usbTile);
        _usbCaption = new Rectangle(_usbTile.Right + 12, usbTop, usbTextWidth, captionHeight);
        _usbText = new Rectangle(_usbTile.Right + 12, _usbCaption.Bottom + 3, usbTextWidth, usbTextHeight);

        var instructionsHeight = Draw.Measure(_instructions, _bodyFont, inner, TextFormatFlags.WordBreak).Height;
        var addressLine = Draw.Measure("0", _addressFont).Height + 4;
        // The QR code gives way first when the window is short, so every address and USB stay visible.
        var below = 16 + buttonHeight + 10 + instructionsHeight + 8 + Math.Max(1, _addresses.Count) * addressLine + 32;
        var qrSize = Math.Clamp(_usbDivider.Y - below - _connectTile.Bottom - 16, 120, Math.Min(inner, 220));
        _qrRect = new Rectangle(_connectCard.X + (_connectCard.Width - qrSize) / 2, _connectTile.Bottom + 16, qrSize, qrSize);
        var y = _qrRect.Bottom + 16;
        var copyWidth = _copy.PreferredWidth(buttonHeight);
        PaintedControl.Place(_copy, new Rectangle(_connectCard.Right - pad - copyWidth, y, copyWidth, buttonHeight));
        captionHeight = Draw.Measure("WI‑FI", _captionFont).Height;
        _wifiCaption = new Rectangle(_connectCard.X + pad, y + (buttonHeight - captionHeight) / 2, 120, captionHeight);
        y += buttonHeight + 10;
        _instructionsRect = new Rectangle(_connectCard.X + pad, y, inner, instructionsHeight);
        y = _instructionsRect.Bottom + 8;
        _addressesRect = new Rectangle(_connectCard.X + pad, y, inner, Math.Max(0, _usbDivider.Y - 8 - y));

        // ---- Main card: tabs, phone chips or Clear, then the controller or the log ----
        var x = _connectCard.Right + gap;
        _mainCard = new Rectangle(x, top, client.Width - margin - x, bottom - top);
        const int tabH = 34;
        _tabController = new Rectangle(_mainCard.X + pad, _mainCard.Y + pad, Draw.Measure(_controllerTab, _pillFont).Width + 36, tabH);
        _tabLog = new Rectangle(_tabController.Right + 6, _tabController.Y, Draw.Measure(_logTab, _pillFont).Width + 36, tabH);
        var clearWidth = _clear.PreferredWidth(buttonHeight);
        PaintedControl.Place(_clear, new Rectangle(_mainCard.Right - pad - clearWidth, _tabController.Y + (tabH - buttonHeight) / 2, clearWidth, buttonHeight));
        _clear.IsVisible = _tab == Tab.Log;
        _content = Rectangle.FromLTRB(_mainCard.X + pad, _tabController.Bottom + 16, _mainCard.Right - pad, _mainCard.Bottom - pad);

        _valuesWell = new Rectangle(_content.X, _content.Bottom - 34, _content.Width, 34);
        _controllerArea = Rectangle.FromLTRB(_content.X, _content.Y, _content.Right, _valuesWell.Y - 12);

        _log.IsVisible = _tab == Tab.Log;
        PaintedControl.Place(_log, Rectangle.FromLTRB(_content.X + 6, _content.Y + 4, _content.Right - 4, _content.Bottom - 4));

        _surface.InvalidateVisual();
    }

    // ------------------------------------------------------------------ paint

    private void Paint(Graphics g)
    {
        if (_client.Width <= 0) return;
        _hits.Clear();
        Draw.Backdrop(g, _client);
        const int radius = 20;
        const TextFormatFlags single = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

        // Header.
        Draw.IconTile(g, _headerTile, Palette.Violet, Glyph.Game, 26);
        Draw.Text(g, "Mobilepad", _titleFont, _titleRect, Palette.Text, TextFormatFlags.SingleLine);
        Draw.Text(g, $"Companion · {_version} · Linux", _subtitleFont, _subtitleRect, Palette.Faint, TextFormatFlags.SingleLine);
        Draw.Glass(g, _pill, _pill.Height / 2f);
        var connected = _server.Sessions.Count > 0;
        Draw.Dot(g, new PointF(_pill.X + 22, _pill.Y + _pill.Height / 2f), 9, connected ? Palette.Success : Palette.Warning);
        Draw.Text(g, StatusText(), _pillFont, Rectangle.FromLTRB(_pill.X + 40, _pill.Y, _pill.Right, _pill.Bottom), Palette.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

        // Connect card.
        Draw.Glass(g, _connectCard, radius);
        Draw.IconTile(g, _connectTile, Palette.Violet, Glyph.Phone, SmallIconSize + 2);
        Draw.Text(g, _connectTitle, _cardTitleFont, _connectTitleRect, Palette.Text, single | TextFormatFlags.VerticalCenter);
        // White rounded square: phone cameras read the code better with a quiet zone around it.
        using (var path = Draw.Rounded(_qrRect, 16))
        using (var white = new SolidBrush(Color.White))
            g.FillPath(white, path);
        const int quiet = 12;
        int modules = _qr.GetLength(0);
        // Whole pixels per module, so every module has the same size.
        var cell = Math.Max(1, (_qrRect.Width - 2 * quiet) / modules);
        var side = cell * modules;
        int qx = _qrRect.X + (_qrRect.Width - side) / 2, qy = _qrRect.Y + (_qrRect.Height - side) / 2;
        using (var black = new SolidBrush(Color.Black))
            for (int row = 0; row < modules; row++)
            for (int col = 0; col < modules; col++)
                if (_qr[row, col]) g.FillRectangle(black, qx + col * cell, qy + row * cell, cell, cell);
        Draw.Text(g, "WI‑FI", _captionFont, _wifiCaption, Palette.AccentLight, TextFormatFlags.SingleLine);
        Draw.Text(g, _instructions, _bodyFont, _instructionsRect, Palette.Muted, TextFormatFlags.WordBreak);
        var line = Draw.Measure("0", _addressFont).Height + 4;
        var ay = _addressesRect.Y;
        foreach (var address in _addresses)
        {
            if (ay + line > _addressesRect.Bottom + 4) break;
            Draw.Text(g, $"{address}:{_server.Port}", _addressFont, new Rectangle(_addressesRect.X, ay, _addressesRect.Width, line), Palette.Text, single);
            ay += line;
        }
        if (_addresses.Count == 0)
            Draw.Text(g, "—", _addressFont, new Rectangle(_addressesRect.X, ay, _addressesRect.Width, line), Palette.Faint, single);
        using (var divider = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
            g.FillRectangle(divider, _usbDivider);
        Draw.IconTile(g, _usbTile, Palette.Teal, Glyph.Usb, SmallIconSize + 2);
        Draw.Text(g, "USB", _captionFont, _usbCaption, Palette.AccentLight, TextFormatFlags.SingleLine);
        Draw.Text(g, UsbText(), _bodyFont, _usbText, UsbColor(), TextFormatFlags.WordBreak);

        // Main card.
        Draw.Glass(g, _mainCard, radius);
        Chip(g, _tabController, _controllerTab, _tab == Tab.Controller, () => SetTab(Tab.Controller));
        Chip(g, _tabLog, _logTab, _tab == Tab.Log, () => SetTab(Tab.Log));
        if (_tab == Tab.Log)
        {
            Draw.Well(g, _content, 14);
            return;
        }
        PaintController(g);
    }

    private void PaintController(Graphics g)
    {
        // One chip per phone, right-aligned beside the tabs; the selected one is shown below.
        var sessions = _server.Sessions.ToList();
        int cx = _mainCard.Right - 20;
        int minX = _tabLog.Right + 16;
        foreach (var session in Enumerable.Reverse(sessions))
        {
            var label = PhoneLabel(session);
            int w = Draw.Measure(label, _bodyFont).Width + 44;
            if (cx - w < minX) break;
            var r = new Rectangle(cx - w, _tabController.Y, w, _tabController.Height);
            bool selected = session == _selected;
            Chip(g, r, "", selected, () => { _selected = session; _surface.InvalidateVisual(); });
            Draw.Dot(g, new PointF(r.X + 18, r.Y + r.Height / 2f), 8, Palette.Success);
            Draw.Text(g, label, _bodyFont, Rectangle.FromLTRB(r.X + 30, r.Y, r.Right - 12, r.Bottom), selected ? Color.White : Palette.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            cx -= w + 8;
        }

        var phone = _selected;
        bool live = phone is not null && phone.HasState;
        var state = phone?.State ?? default;
        ControllerPainter.Paint(g, _controllerArea, state, live);

        // Say what to do while there is nothing to show.
        string? hint = phone is null
            ? L.T("Collega un telefono per vedere i comandi dal vivo", "Connect a phone to see its controls live", "连接手机以实时查看按键", "連接手機以即時查看按鍵", "スマホを接続すると操作をリアルタイムで表示します")
            : !phone.HasState ? L.T("Premi un pulsante sul telefono", "Press any button on the phone", "请在手机上按任意按钮", "請在手機上按任意按鈕", "スマホのボタンを押してください")
            : null;
        if (hint is not null)
        {
            int w = Draw.Measure(hint, _pillFont).Width + 56;
            var r = new Rectangle(_controllerArea.X + (_controllerArea.Width - w) / 2, _controllerArea.Bottom - 44, w, 40);
            using (var path = Draw.Rounded(r, 20))
            using (var fill = new SolidBrush(Color.FromArgb(235, 0x14, 0x10, 0x24)))
                g.FillPath(fill, path);
            Draw.Glass(g, r, 20);
            Draw.Dot(g, new PointF(r.X + 22, r.Y + 20), 8, phone is null ? Palette.Warning : Palette.Accent);
            Draw.Text(g, hint, _pillFont, Rectangle.FromLTRB(r.X + 38, r.Y, r.Right - 14, r.Bottom), Palette.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        // Raw values, for checking dead zones and ranges.
        Draw.Well(g, _valuesWell, 12);
        var values = live
            ? $"LX {state.LeftX,6}  LY {state.LeftY,6}  RX {state.RightX,6}  RY {state.RightY,6}  LT {state.LeftTrigger,3}  RT {state.RightTrigger,3}  0x{state.Buttons:X4}"
            : "LX —   LY —   RX —   RY —   LT —   RT —";
        Draw.Text(g, values, _monoFont, _valuesWell, live ? Palette.Muted : Palette.Faint,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    /// <summary>Pill chip (tabs, phones): violet gradient when selected, glass otherwise.</summary>
    private void Chip(Graphics g, Rectangle r, string text, bool selected, Action click)
    {
        using var path = Draw.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), r.Height / 2f);
        if (selected)
        {
            using var fill = new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Palette.PrimaryTop, Palette.PrimaryBottom, 90f);
            g.FillPath(fill, path);
        }
        else
        {
            using var fill = new SolidBrush(Color.FromArgb(18, Color.White));
            g.FillPath(fill, path);
        }
        using (var pen = new Pen(Color.FromArgb(selected ? 70 : 40, Color.White)))
            g.DrawPath(pen, path);
        if (text.Length > 0)
            Draw.Text(g, text, _pillFont, r, selected ? Color.White : Palette.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        _hits.Add(new Hit(r, click));
    }

    private void SetTab(Tab tab)
    {
        _tab = tab;
        DoLayout();
    }

    private static string PhoneLabel(PhoneSession s) =>
        (s.IsUsb ? "USB" : s.Remote.Address.ToString()) +
        (s.PlayerIndex >= 0 ? L.T($" · G{s.PlayerIndex + 1}", $" · P{s.PlayerIndex + 1}", $" · P{s.PlayerIndex + 1}", $" · P{s.PlayerIndex + 1}", $" · P{s.PlayerIndex + 1}") : "");

    private string StatusText()
    {
        var count = _server.Sessions.Count;
        return count switch
        {
            0 => L.T("In attesa del telefono", "Waiting for a phone", "等待手机连接", "等待手機連接", "スマホを待機中"),
            1 => L.T("1 telefono collegato", "1 phone connected", "已连接 1 部手机", "已連接 1 支手機", "スマホ 1 台接続中"),
            _ => L.T($"{count} telefoni collegati", $"{count} phones connected", $"已连接 {count} 部手机", $"已連接 {count} 支手機", $"スマホ {count} 台接続中"),
        };
    }

    /// <summary>ADB status without the "USB:" prefix, which the caption already shows.</summary>
    private string UsbText()
    {
        var status = _adb.Status;
        return status.StartsWith("USB:") || status.StartsWith("USB：") ? status[4..].TrimStart() : status;
    }

    // AdbBridge only exposes text; its "ready" and "not found" messages are the ones worth colouring.
    private Color UsbColor() =>
        _adb.Status.Contains('→') ? Palette.Success :
        _adb.AdbPath is null ? Palette.Warning : Palette.Muted;

    // ------------------------------------------------------------------ actions

    private async void CopyAddresses()
    {
        if (Clipboard is null) return;
        await Clipboard.SetTextAsync(string.Join("\n", _addresses.Select(a => $"{a}:{_server.Port}")));
        _copy.Text = _copiedText;
        _copy.Glyph = Glyph.Check;
        DoLayout();
        _copiedTimer.Stop();
        _copiedTimer.Start();
    }

    // --lab <test> <link> [count]: opens the Lab and runs one test (used for scripted batteries).
    private void AutoLab(string[] args)
    {
        if (args.Contains("--show-lab")) Opened += (_, _) => OpenLab();
        var i = Array.IndexOf(args, "--lab");
        if (i < 0 || i + 2 >= args.Length) return;
        var request = new Lab.LabRequest { Test = args[i + 1], Link = args[i + 2] };
        if (i + 3 < args.Length && int.TryParse(args[i + 3], out var n)) request.Count = n;
        if (args.Contains("--no-phone-res")) request.PhoneResources = false;
        Opened += async (_, _) =>
        {
            // Let the phone reconnect to this companion (USB/Wi-Fi), up to 30 s; then a little settle time.
            for (int t = 0; t < 60 && request.Link != "bt"; t++)
            {
                if (request.Link == "usb" ? _server.Sessions.Any(x => x.IsUsb) : _server.Sessions.Any()) break;
                await Task.Delay(500);
            }
            await Task.Delay(1500);
            OpenLab();
            _labWindow!.AutoRun(request);
        };
    }

    private void OpenLab()
    {
        if (_labWindow is null || !_labWindow.IsAlive) _labWindow = new LabWindow(_server, _adb);
        _labWindow.Show();
        if (_labWindow.WindowState == AC.WindowState.Minimized) _labWindow.WindowState = AC.WindowState.Normal;
        _labWindow.Activate();
    }

    private void OpenGuide()
    {
        SetupGuide.MarkSeen();
        if (_guideWindow is null || !_guideWindow.IsAlive)
        {
            _guideWindow = new GuideWindow();
            _guideWindow.Show(this);
        }
        if (_guideWindow.WindowState == AC.WindowState.Minimized) _guideWindow.WindowState = AC.WindowState.Normal;
        _guideWindow.Activate();
    }

    private static void UiThread(Action action) => Dispatcher.UIThread.Post(action);

    private sealed class Surface(CompanionWindow owner) : PaintedControl
    {
        protected override void Paint(Graphics g) => owner.Paint(g);
    }
}
