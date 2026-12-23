using System.Drawing;
using Avalonia.Input;
using Avalonia.Threading;
using AC = Avalonia.Controls;

namespace Mobilepad.Companion.Gui;

/// <summary>
/// Companion window in the style of the Android app (indigo backdrop, glass cards, icon tiles).
/// Left: how to join (QR code, address, cable). Right: the selected phone's controller live, over the
/// four player seats, so everyone can see who is in and try every button before playing. The dock
/// below, like the app's, leads to the games the phone can start and to the log.
/// Everything except the log box and the buttons is painted; <see cref="DoLayout"/> places it. The
/// controller has a surface of its own, so that moving a stick redraws only that.
/// </summary>
internal sealed class CompanionWindow : AC.Window
{
    private enum Tab { Controller, Games, Log }

    private readonly CompanionServer _server;
    private readonly AdbBridge _adb;
    private readonly List<string> _addresses;
    private readonly bool[,] _qr;
    private readonly string _version = typeof(CompanionWindow).Assembly.GetName().Version?.ToString(3) ?? "";

    private readonly Surface _surface;
    private readonly AC.Canvas _overlay = new();
    private readonly AC.TextBox _log = new();
    private readonly PillButton _copy = new(), _clear = new(), _labButton = new(), _guideButton = new(), _languageButton = new(), _addGame = new(), _editGames = new();
    private LabWindow? _labWindow;
    private GuideWindow? _guideWindow;
    private readonly DispatcherTimer _copiedTimer = new() { Interval = TimeSpan.FromMilliseconds(1600) };
    // Looks for a new state about 60 times a second while the live controller is on screen, and redraws only then.
    private readonly DispatcherTimer _liveTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    private Tab _tab = Tab.Controller;
    private PhoneSession? _selected;
    private (PhoneSession? Phone, bool Live, ControllerState State, int? Rtt) _shown;
    private List<Launcher> _games = [];
    private int _gamesScroll;
    private Rectangle _hover;
    private readonly LiveView _live;

    private readonly string _connectTitle = L.T("Entra in gioco", "Join the game", "加入游戏", "加入遊戲", "ゲームに参加", "Entrar no jogo");
    private readonly string _instructions = L.T("Inquadra il codice con il telefono", "Point the phone's camera at the code", "用手机扫描此二维码", "用手機掃描此 QR 碼", "スマホでコードを読み取る", "Aponte a câmera do celular");
    private readonly string _freeSeat = L.T("Libero", "Open", "空位", "空位", "空き", "Livre");
    private readonly string _controllerTab = L.T("Gioca", "Play", "游玩", "遊玩", "プレイ", "Jogar");
    private readonly string _gamesTab = L.T("Giochi", "Games", "游戏", "遊戲", "ゲーム", "Jogos");
    private readonly string _logTab = L.T("Registro", "Log", "日志", "記錄", "ログ", "Registro");
    private readonly string _copyText = L.T("Copia", "Copy", "复制", "複製", "コピー", "Copiar");
    private readonly string _copiedText = L.T("Copiato", "Copied", "已复制", "已複製", "コピーしました", "Copiado");

    private readonly Font _titleFont = Fonts.Px(Fonts.Display, 30, Weight.Bold), _subtitleFont = Fonts.Px(Fonts.Body, 13),
        _cardTitleFont = Fonts.Px(Fonts.Display, 17, Weight.Bold), _bodyFont = Fonts.Px(Fonts.Body, 13.5f),
        _captionFont = Fonts.Px(Fonts.Body, 11.5f, Weight.Bold), _addressFont = Fonts.Px(Fonts.Mono, 15, Weight.Bold),
        _pillFont = Fonts.Px(Fonts.Body, 13, Weight.Bold), _gameFont = Fonts.Px(Fonts.Body, 15, Weight.Bold), _seatFont = Fonts.Px(Fonts.Display, 18, Weight.Bold), _monoFont = Fonts.Px(Fonts.Mono, 12.5f);
    private const float SmallIconSize = 14;

    private Size _client;
    private Rectangle _headerTile, _titleRect, _subtitleRect, _pill;
    private Rectangle _connectCard, _connectTile, _connectTitleRect, _qrRect, _instructionsRect, _addressesRect;
    private Rectangle _usbDivider, _usbTile, _usbText;
    private Rectangle _mainCard, _content, _controllerArea, _seats, _dock;
    private readonly Rectangle[] _tabs = new Rectangle[3];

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
        _live = new LiveView(this) { IsHitTestVisible = false };
        Content = new AC.Panel { Children = { _surface, _overlay } };

        App.StyleLog(_log);
        _log.FontFamily = new Avalonia.Media.FontFamily(Fonts.Mono);
        _log.FontSize = 12.5;

        Setup(_copy, _copyText, Glyph.Copy, primary: false, CopyAddresses);
        _copy.IsEnabled = _addresses.Count > 0;
        _copiedTimer.Tick += (_, _) =>
        {
            _copiedTimer.Stop();
            _copy.Text = _copyText;
            _copy.Glyph = Glyph.Copy;
            DoLayout();
        };
        Setup(_clear, L.T("Pulisci", "Clear", "清除", "清除", "クリア", "Limpar"), Glyph.Clear, primary: false, () => _log.Text = "");
        // Mobilepad Lab (labs/SPEC.md): measurements in a window of its own.
        Setup(_labButton, "", Glyph.Lab, primary: false, OpenLab, "Lab");
        // What to install where and how to connect (SetupGuide), also shown by itself on the first run.
        Setup(_guideButton, "", Glyph.Help, primary: false, OpenGuide, SetupGuide.Title);
        Setup(_languageButton, "", Glyph.Language, primary: false, PickLanguage, L.All.First(l => l.Code == L.Code).Name);
        Setup(_addGame, L.T("Aggiungi", "Add", "添加", "新增", "追加", "Adicionar"), Glyph.Add, primary: true, AddGame);
        Setup(_editGames, L.T("Modifica elenco", "Edit list", "编辑列表", "編輯清單", "リストを編集", "Editar lista"), Glyph.Document, primary: false, () =>
        {
            if (File.Exists(Launchers.FilePath)) Desktop.Open(Launchers.FilePath);
        });
        _overlay.Children.AddRange([_live, _log, _copy, _clear, _labButton, _guideButton, _languageButton, _addGame, _editGames]);
        // Back from the text editor: the list may have changed.
        Activated += (_, _) => { if (_tab == Tab.Games) LoadGames(); };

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
            Hover(FindHit((int)p.X, (int)p.Y)?.Rect ?? Rectangle.Empty);
        };
        _surface.PointerExited += (_, _) => Hover(Rectangle.Empty);
        _surface.PointerWheelChanged += (_, e) =>
        {
            if (_tab != Tab.Games) return;
            _gamesScroll -= (int)(e.Delta.Y * GameRow);
            _surface.InvalidateVisual();
        };
        _liveTimer.Tick += (_, _) =>
        {
            if (_tab != Tab.Controller || WindowState == AC.WindowState.Minimized || Live() is var now && now == _shown) return;
            // The seats show the delay; everything else that moves is on the controller.
            if (now.Rtt != _shown.Rtt || now.Live != _shown.Live) _surface.InvalidateVisual();
            _live.InvalidateVisual();
        };
        _liveTimer.Start();

        Action layout = () => UiThread(DoLayout);
        // Someone who has connected a phone does not need the guide to open by itself any more.
        Action seen = () => { if (server.Sessions.Count > 0) SetupGuide.MarkSeen(); };
        Action<string> written = line => UiThread(() => AppendLog(line));
        server.SessionsChanged += layout;
        server.SessionsChanged += seen;
        adb.StatusChanged += layout;
        Log.Written += written;
        // This window may be replaced by another one (new language) while the server goes on.
        Closed += (_, _) =>
        {
            _liveTimer.Stop();
            _copiedTimer.Stop();
            server.SessionsChanged -= layout;
            server.SessionsChanged -= seen;
            adb.StatusChanged -= layout;
            Log.Written -= written;
        };
        Log.Write(L.T($"In ascolto sulla porta {server.Port} ({string.Join(", ", _addresses)})",
                      $"Listening on port {server.Port} ({string.Join(", ", _addresses)})", $"正在监听端口 {server.Port}（{string.Join(", ", _addresses)}）", $"正在監聽連接埠 {server.Port}（{string.Join(", ", _addresses)}）", $"ポート {server.Port} で待機中（{string.Join(", ", _addresses)}）", $"Escutando na porta {server.Port} ({string.Join(", ", _addresses)})"));
        if (args is not null) AutoLab(args);
        // First run: the guide opens once, except in scripted Lab runs.
        bool scripted = args is not null && (args.Contains("--lab") || args.Contains("--show-lab"));
        if (!scripted && SetupGuide.IsFirstRun()) Opened += (_, _) => OpenGuide();
    }

    private void Setup(PillButton b, string text, string glyph, bool primary, Action click, string? tip = null)
    {
        if (tip is not null) AC.ToolTip.SetTip(b, tip);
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

    /// <summary>What the live controller shows, to tell whether it has to be drawn again.</summary>
    private (PhoneSession? Phone, bool Live, ControllerState State, int? Rtt) Live() =>
        _selected is { } p ? (p, p.HasState, p.State, p.RttMs is { } ms ? (int)Math.Round(ms) : null) : default;

    private void Hover(Rectangle r)
    {
        if (r == _hover) return;
        _hover = r;
        _surface.Cursor = r.IsEmpty ? Cursor.Default : new Cursor(StandardCursorType.Hand);
        _surface.InvalidateVisual();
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
        const int margin = 24, gap = 16, pad = 20, buttonHeight = 32;
        var client = _client;
        var sessions = _server.Sessions.ToList();
        if (_selected is null || !sessions.Contains(_selected)) _selected = sessions.FirstOrDefault();

        // Header: app tile, title and version; the status pill and the round buttons on the right.
        _headerTile = new Rectangle(margin, 20, 48, 48);
        var titleSize = Draw.Measure("Mobilepad", _titleFont);
        var subtitleSize = Draw.Measure("Companion", _subtitleFont);
        var headerTextTop = _headerTile.Top + (_headerTile.Height - titleSize.Height - subtitleSize.Height) / 2;
        _titleRect = new Rectangle(_headerTile.Right + 14, headerTextTop, titleSize.Width + 4, titleSize.Height);
        _subtitleRect = new Rectangle(_titleRect.X + 1, _titleRect.Bottom, 300, subtitleSize.Height);
        const int round = 40;
        var right = client.Width - margin;
        var buttonsY = _headerTile.Top + (_headerTile.Height - round) / 2;
        foreach (var button in new[] { _languageButton, _labButton, _guideButton })
        {
            PaintedControl.Place(button, new Rectangle(right - round, buttonsY, round, round));
            right -= round + 8;
        }
        var pillWidth = 40 + Draw.Measure(StatusText(), _pillFont).Width + 18;
        _pill = new Rectangle(right - 4 - pillWidth, buttonsY, pillWidth, round);

        var top = _headerTile.Bottom + 20;
        var bottom = client.Height - margin;

        // ---- Left card: scan to join, or type the address, or plug the cable in ----
        _connectCard = new Rectangle(margin, top, Math.Clamp(client.Width * 27 / 100, 264, 360), bottom - top);
        var inner = _connectCard.Width - 2 * pad;
        _connectTile = new Rectangle(_connectCard.X + pad, _connectCard.Y + pad, 34, 34);
        _connectTitleRect = new Rectangle(_connectTile.Right + 12, _connectTile.Y, inner - _connectTile.Width - 12, _connectTile.Height);

        const int usbTile = 34;
        var usbTextWidth = inner - usbTile - 12;
        var usbTextHeight = Draw.Measure(UsbText(), _bodyFont, usbTextWidth, TextFormatFlags.WordBreak).Height;
        var usbHeight = Math.Max(usbTile, usbTextHeight);
        var usbTop = _connectCard.Bottom - pad - usbHeight;
        _usbDivider = new Rectangle(_connectCard.X + pad, usbTop - 16, inner, 1);
        _usbTile = new Rectangle(_connectCard.X + pad, usbTop + (usbHeight - usbTile) / 2, usbTile, usbTile);
        _usbText = new Rectangle(_usbTile.Right + 12, usbTop + (usbHeight - usbTextHeight) / 2, usbTextWidth, usbTextHeight);

        var instructionsHeight = Draw.Measure(_instructions, _bodyFont, inner, TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter).Height;
        var addressLine = Draw.Measure("0", _addressFont).Height + 4;
        var addressesHeight = Math.Max(1, _addresses.Count) * addressLine;
        // The QR code takes the room the rest leaves, and gives way first when the window is short.
        var below = 12 + instructionsHeight + 16 + addressesHeight + 10 + buttonHeight + 16;
        var qrSize = Math.Clamp(_usbDivider.Y - below - _connectTile.Bottom - 18, 120, inner);
        // What is still left over goes above and below the code, not into one hole at the bottom.
        var slack = Math.Max(0, _usbDivider.Y - below - _connectTile.Bottom - 18 - qrSize);
        _qrRect = new Rectangle(_connectCard.X + (_connectCard.Width - qrSize) / 2, _connectTile.Bottom + 18 + slack / 3, qrSize, qrSize);
        _instructionsRect = new Rectangle(_connectCard.X + pad, _qrRect.Bottom + 12, inner, instructionsHeight);
        _addressesRect = new Rectangle(_connectCard.X + pad, _instructionsRect.Bottom + 16 + slack / 3, inner, addressesHeight);
        var copyWidth = _copy.PreferredWidth(buttonHeight);
        PaintedControl.Place(_copy, new Rectangle(_connectCard.X + (_connectCard.Width - copyWidth) / 2, _addressesRect.Bottom + 10, copyWidth, buttonHeight));

        // ---- Dock, centred under the main card ----
        var x = _connectCard.Right + gap;
        const int dockHeight = 60;
        string[] names = [_controllerTab, _gamesTab, _logTab];
        var widths = names.Select(n => 36 + 10 + Draw.Measure(n, _pillFont).Width + 26).ToArray();
        var dockWidth = widths.Sum() + 12 + 2 * 4;
        _dock = new Rectangle(x + (client.Width - margin - x - dockWidth) / 2, bottom - dockHeight, dockWidth, dockHeight);
        for (int i = 0, tx = _dock.X + 6; i < _tabs.Length; tx += widths[i] + 4, i++) _tabs[i] = new Rectangle(tx, _dock.Y + 6, widths[i], dockHeight - 12);

        // ---- Main card ----
        _mainCard = new Rectangle(x, top, client.Width - margin - x, _dock.Y - 16 - top);
        var actionsY = _mainCard.Y + pad;
        var clearWidth = _clear.PreferredWidth(buttonHeight);
        PaintedControl.Place(_clear, new Rectangle(_mainCard.Right - pad - clearWidth, actionsY, clearWidth, buttonHeight));
        _clear.IsVisible = _tab == Tab.Log;
        var addWidth = _addGame.PreferredWidth(buttonHeight);
        var addRect = new Rectangle(_mainCard.Right - pad - addWidth, actionsY, addWidth, buttonHeight);
        PaintedControl.Place(_addGame, addRect);
        var editWidth = _editGames.PreferredWidth(buttonHeight);
        PaintedControl.Place(_editGames, new Rectangle(addRect.X - 8 - editWidth, actionsY, editWidth, buttonHeight));
        _addGame.IsVisible = _tab == Tab.Games;
        _editGames.IsVisible = _tab == Tab.Games && _games.Count > 0;
        _content = Rectangle.FromLTRB(_mainCard.X + pad, actionsY + buttonHeight + 14, _mainCard.Right - pad, _mainCard.Bottom - pad);

        _seats = new Rectangle(_mainCard.X + 14, _mainCard.Bottom - 14 - 58, _mainCard.Width - 28, 58);
        _controllerArea = Rectangle.FromLTRB(_mainCard.X + pad, _mainCard.Y + 18, _mainCard.Right - pad, _seats.Y - 12);
        _live.IsVisible = _tab == Tab.Controller;
        PaintedControl.Place(_live, _controllerArea);
        _live.InvalidateVisual();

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
        Draw.Text(g, _instructions, _bodyFont, _instructionsRect, Palette.Muted, TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter);
        var line = Draw.Measure("0", _addressFont).Height + 4;
        var ay = _addressesRect.Y;
        foreach (var address in _addresses)
        {
            if (ay + line > _addressesRect.Bottom + 4) break;
            Draw.Text(g, $"{address}:{_server.Port}", _addressFont, new Rectangle(_addressesRect.X, ay, _addressesRect.Width, line), Palette.Text, single | TextFormatFlags.HorizontalCenter);
            ay += line;
        }
        if (_addresses.Count == 0)
            Draw.Text(g, "—", _addressFont, new Rectangle(_addressesRect.X, ay, _addressesRect.Width, line), Palette.Faint, single | TextFormatFlags.HorizontalCenter);
        using (var divider = new SolidBrush(Color.FromArgb(24, 255, 255, 255)))
            g.FillRectangle(divider, _usbDivider);
        Draw.IconTile(g, _usbTile, Palette.Teal, Glyph.Usb, SmallIconSize + 2);
        Draw.Text(g, UsbText(), _bodyFont, _usbText, UsbColor(), TextFormatFlags.WordBreak);

        // Main card.
        Draw.Glass(g, _mainCard, radius);
        PaintDock(g);
        if (_tab != Tab.Controller)
            Draw.Text(g, _tab == Tab.Games ? _gamesTab : _logTab, _cardTitleFont, new Rectangle(_content.X, _mainCard.Y + 20, 300, 30), Palette.Text, single | TextFormatFlags.VerticalCenter);
        if (_tab == Tab.Log)
        {
            Draw.Well(g, _content, 14);
            return;
        }
        if (_tab == Tab.Games) PaintGames(g);
        else PaintSeats(g);
    }

    /// <summary>The app's dock: icon tiles, violet for the page that is open.</summary>
    private void PaintDock(Graphics g)
    {
        Draw.Glass(g, _dock, _dock.Height / 2f);
        (string Name, string Glyph)[] pages = [(_controllerTab, Glyph.Play), (_gamesTab, Glyph.Game), (_logTab, Glyph.Document)];
        for (int i = 0; i < pages.Length; i++)
        {
            var (r, tab) = (_tabs[i], (Tab)i);
            bool open = _tab == tab;
            if (open || r == _hover)
                using (var path = Draw.Rounded(r, r.Height / 2f))
                using (var fill = new SolidBrush(Color.FromArgb(open ? 34 : 16, Color.White)))
                    g.FillPath(fill, path);
            Draw.IconTile(g, new Rectangle(r.X + 8, r.Y + 6, 36, 36), open ? Palette.Violet : Silver, pages[i].Glyph, 18);
            Draw.Text(g, pages[i].Name, _pillFont, Rectangle.FromLTRB(r.X + 54, r.Y, r.Right, r.Bottom), open ? Palette.Text : Palette.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            _hits.Add(new Hit(r, () => SetTab(tab)));
        }
    }

    // The grey of the app's idle dock tiles.
    private static readonly (Color Top, Color Bottom) Silver = (Color.FromArgb(0xB9, 0xB6, 0xC8), Color.FromArgb(0x5C, 0x58, 0x70));

    private const int GameRow = 72;

    /// <summary>The programs the phone lists, in two columns; a click starts one here, as a tap does there.</summary>
    private void PaintGames(Graphics g)
    {
        if (_games.Count == 0)
        {
            var hint = L.T("I giochi e i programmi di questo elenco si aprono dal telefono con un tocco.", "Games and programs in this list open from the phone with one tap.",
                "此列表中的游戏和程序可在手机上一点即开。", "此清單中的遊戲和程式可在手機上一點即開。", "このリストのゲームやプログラムは、スマホからワンタップで開けます。",
                "Os jogos e programas desta lista abrem pelo celular com um toque.");
            Draw.Text(g, hint, _bodyFont, _content, Palette.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            return;
        }
        const int gap = 10, columns = 2;
        int rows = (_games.Count + columns - 1) / columns, width = (_content.Width - gap * (columns - 1)) / columns;
        _gamesScroll = Math.Clamp(_gamesScroll, 0, Math.Max(0, rows * (GameRow + gap) - gap - _content.Height));
        using var clip = g.Clip(_content);
        bool more = rows * (GameRow + gap) - gap - _content.Height > _gamesScroll;
        using var fade = more ? g.ClipFading(_content, 60) : null;
        // One colour per console, in the order they appear.
        var systems = _games.Select(x => Split(x.Name).System).Where(x => x.Length > 0).Distinct().ToList();
        for (int i = 0; i < _games.Count; i++)
        {
            var game = _games[i];
            var r = new Rectangle(_content.X + i % columns * (width + gap), _content.Y + i / columns * (GameRow + gap) - _gamesScroll, width, GameRow);
            var visible = Rectangle.Intersect(r, _content);
            if (visible.Height <= 0) continue;
            // "Name (3DS)": the console goes on a line of its own and picks the tile's colour.
            var (name, system) = Split(game.Name);
            Draw.Glass(g, r, 18, visible == _hover ? 44 : 23);
            if (visible == _hover)
                using (var path = Draw.Rounded(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 17))
                using (var pen = new Pen(Palette.Accent, 2))
                    g.DrawPath(pen, path);
            Draw.IconTile(g, new Rectangle(r.X + 12, r.Y + 12, GameRow - 24, GameRow - 24), system.Length == 0 ? Palette.Violet : Hues[systems.IndexOf(system) % Hues.Length], visible == _hover ? Glyph.Play : Glyph.Game, 24);
            var text = Rectangle.FromLTRB(r.X + GameRow + 2, r.Y, r.Right - 14, r.Bottom);
            if (system.Length > 0)
            {
                Draw.Text(g, system, _captionFont, Rectangle.FromLTRB(text.X, r.Y + 38, text.Right, r.Bottom), Palette.Faint, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                text = Rectangle.FromLTRB(text.X, r.Y + 15, text.Right, r.Y + 38);
            }
            Draw.Text(g, name, _gameFont, text, Palette.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            _hits.Add(new Hit(visible, () =>
            {
                if (Launchers.Start(game.Id) && game.Layout.Length > 0) _selected?.SendLayout(game.Layout);
            }));
        }
    }

    private static readonly (Color Top, Color Bottom)[] Hues = [Palette.Violet, Palette.Orange, Palette.Teal, Palette.Blue];

    private static (string Name, string System) Split(string name)
    {
        int open = name.EndsWith(')') ? name.LastIndexOf(" (", StringComparison.Ordinal) : -1;
        return open > 0 ? (name[..open], name[(open + 2)..^1]) : (name, "");
    }

    private void LoadGames()
    {
        _games = Launchers.Load();
        DoLayout();
    }

    private async void AddGame()
    {
        var picked = await StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions { Title = _gamesTab });
        if (picked.FirstOrDefault() is not { } file || Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(file) is not { } path) return;
        if (Launchers.Add(path) is { } problem)
        {
            Log.Write(problem);
            SetTab(Tab.Log);
            return;
        }
        LoadGames();
        foreach (var session in _server.Sessions) session.SendLaunchers();
    }

    private void PickLanguage()
    {
        var menu = new AC.ContextMenu { Placement = AC.PlacementMode.BottomEdgeAlignedLeft };
        foreach (var (code, name) in L.All)
        {
            var item = new AC.MenuItem { Header = name };
            item.Click += (_, _) =>
            {
                if (code == L.Code) return;
                L.Choose(code);
                App.Rebuild();
            };
            menu.Items.Add(item);
        }
        menu.Open(_languageButton);
    }

    /// <summary>Who plays where: every connected phone in its player's seat, the free ones waiting.</summary>
    private void PaintSeats(Graphics g)
    {
        var sessions = _server.Sessions.ToList();
        var seats = new PhoneSession?[Math.Max(4, sessions.Count)];
        foreach (var s in sessions.OrderBy(s => s.PlayerIndex < 0))
        {
            int seat = s.PlayerIndex >= 0 && s.PlayerIndex < seats.Length && seats[s.PlayerIndex] is null ? s.PlayerIndex : Array.IndexOf(seats, null);
            seats[seat] = s;
        }
        const int gap = 8;
        int width = (_seats.Width - gap * (seats.Length - 1)) / seats.Length;
        for (int i = 0; i < seats.Length; i++)
        {
            var r = new Rectangle(_seats.X + i * (width + gap), _seats.Y, width, _seats.Height);
            var session = seats[i];
            bool selected = session is not null && session == _selected;
            using var path = Draw.Rounded(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), 16);
            using (Brush fill = selected
                       ? new LinearGradientBrush(new Rectangle(r.X, r.Y - 1, r.Width, r.Height + 2), Palette.PrimaryTop, Palette.PrimaryBottom, 90f)
                       : new SolidBrush(Color.FromArgb(session is null ? 8 : r == _hover ? 40 : 24, Color.White)))
                g.FillPath(fill, path);
            using (var pen = new Pen(Color.FromArgb(selected ? 90 : session is null ? 20 : 46, Color.White)))
                g.DrawPath(pen, path);
            var number = new Rectangle(r.X + 12, r.Y, 30, r.Height);
            Draw.Text(g, L.T("G", "P", "P", "P", "P", "J") + (i + 1), _seatFont, number, session is null ? Palette.Faint : Color.White, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            var text = Rectangle.FromLTRB(number.Right + 8, r.Y, r.Right - 8, r.Bottom);
            if (session is null)
            {
                Draw.Text(g, _freeSeat, _bodyFont, text, Palette.Faint, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                continue;
            }
            var ink = selected ? Color.White : Palette.Muted;
            Draw.Text(g, session.IsUsb ? L.T("Cavo", "Cable", "数据线", "傳輸線", "ケーブル", "Cabo") : "Wi‑Fi", _pillFont, Rectangle.FromLTRB(text.X, r.Y + 11, text.Right, r.Y + 30), ink,
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            Draw.Text(g, session.RttMs is { } ms ? $"{(ms < 1 ? "<1" : Math.Round(ms).ToString())} ms" : session.Remote.Address.ToString(), _bodyFont,
                Rectangle.FromLTRB(text.X, r.Y + 30, text.Right, r.Bottom - 6), ink, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
            _hits.Add(new Hit(r, () => { _selected = session; _surface.InvalidateVisual(); _live.InvalidateVisual(); }));
        }
    }

    /// <summary>The selected phone's controller, on the surface of its own.</summary>
    private void PaintLive(Graphics g, Rectangle area)
    {
        _shown = Live();
        var phone = _selected;
        bool live = phone is not null && phone.HasState;
        using (live ? null : g.Opacity(0.35)) ControllerPainter.Paint(g, area, phone?.State ?? default, live, RenderScaling);
        if (live) return;

        // Say what to do while there is nothing to show.
        string hint = phone is null
            ? L.T("Collega un telefono per giocare", "Connect a phone to play", "连接手机即可游玩", "連接手機即可遊玩", "スマホを接続してプレイ", "Conecte um celular para jogar")
            : L.T("Premi un pulsante sul telefono", "Press any button on the phone", "请在手机上按任意按钮", "請在手機上按任意按鈕", "スマホのボタンを押してください", "Aperte qualquer botão no celular");
        int w = Draw.Measure(hint, _gameFont).Width + 62;
        var r = new Rectangle(area.X + (area.Width - w) / 2, area.Y + area.Height * 80 / 100 - 24, w, 48);
        using (var path = Draw.Rounded(r, 24))
        using (var fill = new SolidBrush(Color.FromArgb(240, 0x14, 0x10, 0x24)))
            g.FillPath(fill, path);
        Draw.Glass(g, r, 24);
        Draw.Dot(g, new PointF(r.X + 24, r.Y + 24), 9, phone is null ? Palette.Warning : Palette.Success);
        Draw.Text(g, hint, _gameFont, Rectangle.FromLTRB(r.X + 42, r.Y, r.Right - 14, r.Bottom), Palette.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    private void SetTab(Tab tab)
    {
        _tab = tab;
        if (tab == Tab.Games) LoadGames();
        else DoLayout();
    }

    private string StatusText()
    {
        var count = _server.Sessions.Count;
        return count switch
        {
            0 => L.T("In attesa del telefono", "Waiting for a phone", "等待手机连接", "等待手機連接", "スマホを待機中", "Esperando um celular"),
            1 => L.T("1 telefono collegato", "1 phone connected", "已连接 1 部手机", "已連接 1 支手機", "スマホ 1 台接続中", "1 celular conectado"),
            _ => L.T($"{count} telefoni collegati", $"{count} phones connected", $"已连接 {count} 部手机", $"已連接 {count} 支手機", $"スマホ {count} 台接続中", $"{count} celulares conectados"),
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
            _guideWindow = new GuideWindow(_server, _adb);
            _guideWindow.Show(this);
        }
        if (_guideWindow.WindowState == AC.WindowState.Minimized) _guideWindow.WindowState = AC.WindowState.Normal;
        _guideWindow.Activate();
    }

    private static void UiThread(Action action) => Dispatcher.UIThread.Post(action);

    private sealed class LiveView(CompanionWindow owner) : PaintedControl
    {
        protected override void Paint(Graphics g) => owner.PaintLive(g, new Rectangle(0, 0, (int)Bounds.Width, (int)Bounds.Height));
    }

    private sealed class Surface(CompanionWindow owner) : PaintedControl
    {
        protected override void Paint(Graphics g) => owner.Paint(g);
    }
}
