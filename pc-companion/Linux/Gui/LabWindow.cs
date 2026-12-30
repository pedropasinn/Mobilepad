using System.Drawing;
using System.Globalization;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Mobilepad.Companion.Lab;
using AC = Avalonia.Controls;

namespace Mobilepad.Companion.Gui;

/// <summary>
/// Mobilepad Lab. The left card says whether the phone is ready and starts the full test or a single
/// one; the right card answers in three depths: Summary (is it good to play, LabWindow.Summary.cs),
/// Details (charts and every number of a run, LabWindow.Details.cs) and History (evolution and
/// comparison, LabWindow.History.cs). Painted like the companion window; only the boxes and the pill
/// buttons are controls. The Windows LabForm still has the previous arrangement.
/// </summary>
internal sealed partial class LabWindow : AC.Window
{
    private enum View { Summary, Details, History }

    private readonly CompanionServer _server;
    private readonly AdbBridge _adb;
    private readonly LabEngine _engine;
    private readonly string _version = typeof(LabWindow).Assembly.GetName().Version?.ToString(3) ?? "";

    private string _test = LabTests.Latency;
    private string _link = LabLinks.Usb;
    private View _view = View.Summary;
    private bool _settings;
    private string _message = "";
    private bool _messageIsError;

    // The run under way: one test, or all of them one after the other.
    private CancellationTokenSource? _stopCts;
    private List<LabRequest> _queue = [];
    private int _queueAt;
    private readonly Dictionary<string, LabLevel> _queueLevels = [];
    private bool Busy => _queue.Count > 0;

    // What is on screen.
    private List<LabRunEntry> _history = [];
    private List<LabGroup> _groups = [];
    private readonly Dictionary<string, LabSummary?> _summaries = [];
    private LabGroup? _group;
    private LabRunEntry? _run;
    private string? _chartStage;

    private LabReady _ready = LabReady.NoPhone;
    private string? _padProblem;
    private bool _checking;

    private int _scroll;
    private int _contentHeight;

    private readonly Surface _surface;
    private readonly AC.Canvas _overlay = new();
    private readonly AC.TextBox _count = new(), _seed = new(), _rate = new(), _seconds = new();
    private readonly PillButton _runAll = new(), _runOne = new(), _stop = new(), _open = new(), _copyJson = new(), _export = new(),
        _compareButton = new(), _back = new();
    private readonly (PillButton Button, string Name)[] _fileButtons;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _readyTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    // Sizes are in Avalonia's device-independent pixels: the desktop's scaling is applied for us.
    private const float _scale = 1f;
    private readonly Font _titleFont = Fonts.Px(Fonts.Display, 22, Weight.Bold), _cardTitleFont = Fonts.Px(Fonts.Display, 15, Weight.Bold),
        _bodyFont = Fonts.Px(Fonts.Body, 13), _strongFont = Fonts.Px(Fonts.Body, 13, Weight.Bold), _captionFont = Fonts.Px(Fonts.Body, 11.5f, Weight.Bold),
        _smallFont = Fonts.Px(Fonts.Body, 11.5f), _monoFont = Fonts.Px(Fonts.Mono, 12.5f), _bigFont = Fonts.Px(Fonts.Display, 40, Weight.Bold),
        _pillFont = Fonts.Px(Fonts.Body, 13, Weight.Bold);

    private Size _client;
    /// <summary>Not enough width for the two cards side by side: one over the other, and the summary's cards stand for the list of tests.</summary>
    private bool _narrow;
    private Rectangle _leftCard, _readyRect, _linkCaption, _testCaption, _settingsPill, _list, _noteRect;
    private readonly Rectangle[] _linkChips = new Rectangle[3];
    private readonly Rectangle[] _paramLabels = new Rectangle[4];
    private readonly Rectangle[] _paramWells = new Rectangle[4];
    private Rectangle _rightCard, _content;
    private readonly Rectangle[] _tabs = new Rectangle[3];

    private readonly record struct Hit(Rectangle Rect, Action? Click, bool InContent);
    private readonly List<Hit> _hits = [];

    /// <summary>False once the window has really closed (it only hides while a run is going on).</summary>
    public bool IsAlive { get; private set; } = true;

    private static string T(string it, string en, string zhs, string zht, string ja) => L.T(it, en, zhs, zht, ja, LabPortuguese.Find(en));

    public LabWindow(CompanionServer server, AdbBridge adb)
    {
        _server = server;
        _adb = adb;
        _engine = new LabEngine(new LabHost
        {
            AdbPath = adb.AdbPath,
            CompanionVersion = _version,
            CreateObserver = LinuxLab.CreateObserver,
            CheckLink = link => LinuxLab.CheckLink(server, link),
        });

        Title = $"Mobilepad Lab {_version}";
        Icon = App.WindowIcon();
        Background = new Avalonia.Media.SolidColorBrush(Gdi.C(Palette.Background));
        Width = 1240;
        Height = 820;
        // A tiling desktop gives whatever it has: below 860 the two cards are stacked.
        MinWidth = 480;
        MinHeight = 480;

        _surface = new Surface(this);
        Content = new AC.Panel { Children = { _surface, _overlay } };

        foreach (var box in new[] { _count, _seed, _rate, _seconds })
        {
            App.StyleField(box);
            box.FontFamily = new Avalonia.Media.FontFamily(Fonts.Mono);
            box.FontSize = 12.5;
            box.PropertyChanged += (_, e) =>
            {
                if (e.Property == InputElement.IsEnabledProperty) Invalidate();
            };
        }

        Setup(_runAll, "", Glyph.Play, primary: true, () => RunQueue(FullTest()));
        Setup(_runOne, "", "", primary: false, RunSelected);
        Setup(_stop, T("Ferma", "Stop", "停止", "停止", "停止"), Glyph.Stop, primary: false, () => _stopCts?.Cancel());
        Setup(_open, T("Cartella", "Folder", "文件夹", "資料夾", "フォルダー"), Glyph.Folder, primary: false, OpenFolder);
        Setup(_copyJson, "JSON", Glyph.Copy, primary: false, CopyJson);
        Setup(_export, T("Esporta…", "Export…", "导出…", "匯出…", "エクスポート…"), Glyph.Save, primary: false, Export);
        Setup(_compareButton, T("Confronta", "Compare", "比较", "比較", "比較"), Glyph.Compare, primary: true, CompareSelected);
        Setup(_back, T("Torna all'elenco", "Back to the list", "返回列表", "返回列表", "一覧に戻る"), "", primary: false, () => { _compare = null; _scroll = 0; DoLayout(); });

        _fileButtons = [(_open, _open.Text), (_copyJson, _copyJson.Text), (_export, _export.Text)];
        _overlay.Children.AddRange([_count, _seed, _rate, _seconds, _runAll, _runOne, _stop, _open, _copyJson, _export, _compareButton, _back]);

        _link = _server.Sessions.Any(s => s.IsUsb) ? LabLinks.Usb : _server.Sessions.Count > 0 ? LabLinks.Wifi : LabLinks.Usb;
        ApplyTestParams();

        _timer.Tick += (_, _) => Invalidate();
        _readyTimer.Tick += (_, _) => CheckReady();
        ReloadHistory();
        ShowLatest();
        Opened += (_, _) => { CheckReady(); _readyTimer.Start(); };

        SizeChanged += (_, e) =>
        {
            _client = new Size((int)e.NewSize.Width, (int)e.NewSize.Height);
            DoLayout();
        };
        _surface.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left) return;
            var p = e.GetPosition(_surface);
            FindHit(new Point((int)p.X, (int)p.Y))?.Click?.Invoke();
        };
        _surface.PointerMoved += (_, e) =>
        {
            var p = e.GetPosition(_surface);
            _surface.Cursor = FindHit(new Point((int)p.X, (int)p.Y)) is { Click: not null } ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        };
        _surface.PointerWheelChanged += (_, e) =>
        {
            var p = e.GetPosition(_surface);
            if (!_rightCard.Contains((int)p.X, (int)p.Y)) return;
            _scroll -= (int)Math.Round(e.Delta.Y * 60);
            ClampScroll();
            Invalidate();
        };
    }

    private void Setup(PillButton b, string text, string glyph, bool primary, Action click)
    {
        b.Text = text;
        b.Glyph = glyph;
        b.Primary = primary;
        b.Font = _pillFont;
        b.IconSize = 13;
        b.Click += click;
    }

    private static int S(float v) => (int)Math.Round(v);

    private void Invalidate() => _surface.InvalidateVisual();

    /// <summary>A run keeps going when the window is closed: it only hides, and reopening shows it.</summary>
    protected override void OnClosing(AC.WindowClosingEventArgs e)
    {
        if (Busy && !e.IsProgrammatic)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        IsAlive = false;
        _timer.Stop();
        _readyTimer.Stop();
        base.OnClosed(e);
    }

    // ------------------------------------------------------------------ layout

    private void DoLayout()
    {
        if (_client.Width <= 0 || _client.Height <= 0) return;
        _narrow = _client.Width < S(860);
        if (_narrow) _settings = false;
        bool roomy = _client.Height >= S(740) && !_narrow;
        int margin = S(roomy ? 20 : 14), gap = S(14), pad = S(roomy ? 18 : 12);
        int top = margin, bottom = _client.Height - margin;

        // ---- Left card: is it ready, link, tests, run ----
        _leftCard = new Rectangle(margin, top, _narrow ? _client.Width - 2 * margin : S(316), bottom - top);
        int x = _leftCard.X + pad, inner = _leftCard.Width - 2 * pad, y = _leftCard.Y + pad;
        int capH = Draw.Measure("X", _captionFont).Height, smallH = Draw.Measure("X", _smallFont).Height;
        _readyRect = new Rectangle(x, y, inner, S(24) + (_narrow ? 1 : 3) * smallH);
        y = _readyRect.Bottom + S(roomy ? 14 : _narrow ? 10 : 4);
        _linkCaption = new Rectangle(x, y, inner, capH);
        y += capH + S(6);
        int chipGap = S(6), linkW = (inner - 2 * chipGap) / 3, chipH = S(32);
        for (int i = 0; i < 3; i++) _linkChips[i] = new Rectangle(x + i * (linkW + chipGap), y, linkW, chipH);
        y += chipH + S(roomy ? 18 : 10);
        int toggleW = Draw.Measure(SettingsText, _smallFont).Width + S(22);
        _settingsPill = new Rectangle(x + inner - toggleW, y - S(4), toggleW, capH + S(8));
        _testCaption = new Rectangle(x, y, inner - toggleW, capH);
        y += capH + S(10);

        // From the bottom up: buttons, then the note about the chosen test, then the list takes the rest.
        int by = _leftCard.Bottom - pad, bigH = S(40), oneH = S(34);
        PaintedControl.Place(_stop, new Rectangle(x, by - bigH, inner, bigH));
        PaintedControl.Place(_runOne, new Rectangle(x, by - oneH, inner, oneH));
        by -= oneH + S(8);
        PaintedControl.Place(_runAll, new Rectangle(x, by - bigH, inner, bigH));
        by -= bigH + S(10);
        _noteRect = new Rectangle(x, by - 3 * smallH, inner, 3 * smallH);
        by = _noteRect.Y - S(6);
        _list = Rectangle.FromLTRB(x, y, x + inner, by);

        if (_narrow)
        {
            // Under the links: both buttons on one line, then a line for messages.
            y = _linkChips[0].Bottom + S(10);
            int half = (inner - S(8)) / 2;
            PaintedControl.Place(_runAll, new Rectangle(x, y, half, bigH));
            PaintedControl.Place(_runOne, new Rectangle(x + half + S(8), y, inner - half - S(8), bigH));
            PaintedControl.Place(_stop, new Rectangle(x, y, inner, bigH));
            y += bigH;
            _noteRect = new Rectangle(x, y + S(8), inner, _message.Length > 0 ? 2 * smallH : 0);
            if (_message.Length > 0) y = _noteRect.Bottom;
            _leftCard.Height = y + pad - _leftCard.Y;
        }

        int rowH = S(32), labelW = inner * 45 / 100;
        var boxes = new[] { _count, _seed, _rate, _seconds };
        for (int i = 0; i < 4; i++)
        {
            int ry = _list.Y + i * (rowH + S(6));
            _paramLabels[i] = new Rectangle(x, ry, labelW, rowH);
            _paramWells[i] = new Rectangle(x + labelW, ry, inner - labelW, rowH);
            PaintedControl.Place(boxes[i], Rectangle.FromLTRB(_paramWells[i].X + S(4), ry + 1, _paramWells[i].Right - S(4), ry + rowH - 1));
            boxes[i].IsVisible = _settings;
        }

        // ---- Right card: tabs + actions, content ----
        int rx = _narrow ? margin : _leftCard.Right + gap, ry0 = _narrow ? _leftCard.Bottom + gap : top;
        _rightCard = new Rectangle(rx, ry0, _client.Width - margin - rx, bottom - ry0);
        int tabH = S(34), tx = _rightCard.X + pad;
        for (int i = 0; i < 3; i++)
        {
            int w = Draw.Measure(TabText((View)i), _pillFont).Width + S(32);
            _tabs[i] = new Rectangle(tx, _rightCard.Y + pad, w, tabH);
            tx += w + S(6);
        }
        PillButton[] actions = _view switch
        {
            View.Details => [_export, _copyJson, _open],
            View.History => _compare is null ? [_compareButton] : [_back],
            _ => [],
        };
        foreach (var b in new[] { _open, _copyJson, _export, _compareButton, _back }) b.IsVisible = actions.Contains(b);
        int bx = _rightCard.Right - pad;
        // The names of the files' buttons give way to their icons.
        foreach (var (b, name) in _fileButtons) b.Text = _narrow ? "" : name;
        foreach (var b in actions)
        {
            int bh = S(30), bw = b.PreferredWidth(bh);
            bx -= bw;
            PaintedControl.Place(b, new Rectangle(bx, _tabs[0].Y + (tabH - bh) / 2, bw, bh));
            bx -= S(8);
        }
        _content = Rectangle.FromLTRB(_rightCard.X + pad, _tabs[0].Bottom + S(14), _rightCard.Right - pad, _rightCard.Bottom - S(12));
        UpdateButtons();
        ClampScroll();
        Invalidate();
    }

    // ------------------------------------------------------------------ paint

    private sealed class Surface(LabWindow owner) : PaintedControl
    {
        protected override void Paint(Graphics g) => owner.Paint(g);
    }

    private void Paint(Graphics g)
    {
        if (_client.Width <= 0) return;
        Draw.Backdrop(g, _client);
        _hits.Clear();
        PaintLeft(g);
        PaintRight(g);
    }

    private static string TabText(View view) => view switch
    {
        View.Summary => T("Riepilogo", "Summary", "摘要", "摘要", "概要"),
        View.Details => T("Dettagli", "Details", "详情", "詳細", "詳細"),
        _ => T("Cronologia", "History", "历史", "歷史", "履歴"),
    };

    private string SettingsText => _settings ? T("Elenco dei test", "Test list", "测试列表", "測試列表", "テスト一覧") : T("Regola", "Adjust", "调整", "調整", "調整");

    private void Chip(Graphics g, Rectangle r, string text, bool selected, bool enabled, Action click, Font? font = null)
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
        LabCharts.Text(g, text, font ?? _pillFont, r, selected ? Color.White : enabled ? Palette.Muted : Palette.Faint,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (enabled) _hits.Add(new Hit(r, click, false));
    }

    private string TestDescription(string test) => LabTexts.Description(test) ?? test switch
    {
        LabTests.Latency => T("Impulsi di un pulsante a intervalli casuali: latenza per fase, perdite, duplicati.",
            "Pulses of one button at random intervals: latency per stage, losses, duplicates.",
            "以随机间隔按下一个按钮：各阶段延迟、丢失、重复。", "以隨機間隔按下一個按鈕：各階段延遲、遺失、重複。", "ランダムな間隔でボタンを押す：段階ごとの遅延、欠落、重複。"),
        LabTests.Multi => T("Combinazioni casuali di 1–6 pulsanti, grilletti e stick sinistro: lo stato arriva intero?",
            "Random combos of 1–6 buttons, triggers and left stick: does the whole state arrive?",
            "随机组合 1–6 个按钮、扳机和左摇杆：状态是否完整到达？", "隨機組合 1–6 個按鈕、扳機和左搖桿：狀態是否完整送達？", "1～6 個のボタン・トリガー・左スティックをランダムに組み合わせ：状態は完全に届くか？"),
        LabTests.Analog => T("Rotazione dello stick sinistro (cerchio + rampe): frequenza effettiva, risoluzione, errore.",
            "Left-stick sweep (circle + ramps): effective rate, resolution, value error.",
            "左摇杆扫动（圆 + 斜坡）：有效频率、分辨率、数值误差。", "左搖桿掃動（圓 + 斜坡）：有效頻率、解析度、數值誤差。", "左スティックのスイープ（円＋ランプ）：実効レート、分解能、値の誤差。"),
        LabTests.Throughput => T("Il più veloce possibile per N secondi: stati/s consegnati, perdite sotto carico.",
            "As fast as possible for N seconds: states/s delivered, losses under load.",
            "在 N 秒内尽可能快：每秒送达状态数、负载下的丢失。", "在 N 秒內盡可能快：每秒送達狀態數、負載下的遺失。", "N 秒間できるだけ速く：毎秒の到達状態数、負荷時の欠落。"),
        LabTests.Reliability => T("N stati casuali rapidi, fine in neutro: persi, duplicati, fuori ordine, pulsanti bloccati.",
            "N fast random states ending in neutral: lost, duplicated, out of order, stuck buttons.",
            "N 个快速随机状态，以中立结束：丢失、重复、乱序、卡住的按钮。", "N 個快速隨機狀態，以中立結束：遺失、重複、亂序、卡住的按鈕。", "N 個の高速ランダム状態、最後はニュートラル：欠落、重複、順序違い、押しっぱなし。"),
        _ => T("Interrompe e ripristina il collegamento N volte con un pulsante premuto: tempo di riconnessione, rilascio.",
            "Drops and restores the link N times with a button held: reconnect time, release after the drop.",
            "按住按钮时断开并恢复连接 N 次：重连时间、断开后是否释放。", "按住按鈕時中斷並恢復連線 N 次：重新連線時間、中斷後是否放開。", "ボタンを押したまま接続を N 回切断・復帰：再接続時間、切断後の解放。"),
    };

    /// <summary>Whether a run can start now, and the one thing to do when it cannot.</summary>
    private (string Title, string Hint, Color Color) ReadyText()
    {
        if (Busy)
            return (T("Test in corso", "Test running", "测试进行中", "測試進行中", "テスト実行中"),
                T("Non toccare lo schermo del telefono.", "Leave the phone's screen alone.", "请勿触摸手机屏幕。", "請勿觸碰手機螢幕。", "スマホの画面に触れないでください。"), Palette.Accent);
        if (_padProblem is not null)
            return (T("Controller virtuale non disponibile", "Virtual pad not available", "虚拟手柄不可用", "虛擬手把無法使用", "仮想パッドが使えません"), _padProblem, Palette.Danger);
        return _ready switch
        {
            LabReady.NoAdb => (T("ADB non trovato", "ADB not found", "未找到 ADB", "找不到 ADB", "ADB が見つかりません"),
                T("Installa Android platform-tools e riapri il companion.", "Install Android platform-tools and reopen the companion.", "请安装 Android platform-tools 并重新打开伴侣程序。", "請安裝 Android platform-tools 並重新開啟伴侶程式。", "Android platform-tools を入れてコンパニオンを開き直してください。"), Palette.Danger),
            LabReady.NoPhone => (T("Collega il telefono con il cavo", "Plug the phone in", "请用数据线连接手机", "請用傳輸線連接手機", "スマホをケーブルでつないでください"),
                T("Con il debug USB attivo. Serve il cavo anche per provare Wi‑Fi e Bluetooth.", "With USB debugging on. The cable is needed for Wi‑Fi and Bluetooth tests too.", "需开启 USB 调试。测试 Wi‑Fi 和蓝牙也需要数据线。", "需開啟 USB 偵錯。測試 Wi‑Fi 和藍牙也需要傳輸線。", "USB デバッグをオンに。Wi‑Fi と Bluetooth のテストにもケーブルが必要です。"), Palette.Warning),
            LabReady.NotConnected when _link == LabLinks.Usb => (T("Apri il controller nel telefono", "Open the controller on the phone", "请在手机上打开手柄", "請在手機上開啟手把", "スマホでコントローラーを開いてください"),
                T("Il cavo c'è: in Mobilepad scegli questo PC, via cavo.", "The cable is there: in Mobilepad pick this PC, by cable.", "数据线已连接：在 Mobilepad 中选择此电脑（数据线）。", "傳輸線已連接：在 Mobilepad 中選擇此電腦（傳輸線）。", "ケーブルは接続済み：Mobilepad でこの PC をケーブルで選んでください。"), Palette.Warning),
            LabReady.NotConnected when _link == LabLinks.Wifi => (T("Collega il telefono via Wi‑Fi", "Connect the phone over Wi‑Fi", "请通过 Wi‑Fi 连接手机", "請透過 Wi‑Fi 連接手機", "スマホを Wi‑Fi で接続してください"),
                T("In Mobilepad tocca Wi‑Fi e scegli questo PC. Lascia anche il cavo.", "In Mobilepad tap Wi‑Fi and pick this PC. Leave the cable in too.", "在 Mobilepad 中点按 Wi‑Fi 并选择此电脑，同时保留数据线。", "在 Mobilepad 中點按 Wi‑Fi 並選擇此電腦，同時保留傳輸線。", "Mobilepad で Wi‑Fi をタップしてこの PC を選択。ケーブルはそのままに。"), Palette.Warning),
            LabReady.NotConnected => (T("Collega il telefono via Bluetooth", "Connect the phone over Bluetooth", "请通过蓝牙连接手机", "請透過藍牙連接手機", "スマホを Bluetooth で接続してください"),
                T("In Mobilepad tocca Bluetooth e abbina questo PC. Lascia anche il cavo.", "In Mobilepad tap Bluetooth and pair this PC. Leave the cable in too.", "在 Mobilepad 中点按蓝牙并与此电脑配对，同时保留数据线。", "在 Mobilepad 中點按藍牙並與此電腦配對，同時保留傳輸線。", "Mobilepad で Bluetooth をタップしてこの PC とペアリング。ケーブルはそのままに。"), Palette.Warning),
            _ => (T("Tutto pronto", "Ready to test", "可以测试", "可以測試", "準備完了"),
                T("Durante il test non toccare lo schermo del telefono.", "During the test, leave the phone's screen alone.", "测试期间请勿触摸手机屏幕。", "測試期間請勿觸碰手機螢幕。", "テスト中はスマホの画面に触れないでください。"), Palette.Success),
        };
    }

    private void PaintLeft(Graphics g)
    {
        Draw.Glass(g, _leftCard, S(20));
        var (title, hint, color) = ReadyText();
        Draw.Dot(g, new PointF(_readyRect.X + S(8), _readyRect.Y + S(10)), S(9), color);
        LabCharts.Text(g, title, _cardTitleFont, new Rectangle(_readyRect.X + S(24), _readyRect.Y, _readyRect.Width - S(24), S(22)), Palette.Text, TextFormatFlags.EndEllipsis);
        Draw.Text(g, hint, _smallFont, Rectangle.FromLTRB(_readyRect.X + S(24), _readyRect.Y + S(24), _readyRect.Right, _readyRect.Bottom), Palette.Muted, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);

        Draw.Text(g, T("COLLEGAMENTO", "LINK", "连接", "連線", "接続"), _captionFont, _linkCaption, Palette.AccentLight, TextFormatFlags.SingleLine);
        for (int i = 0; i < 3; i++)
        {
            var link = LabLinks.All[i];
            Chip(g, _linkChips[i], LabTexts.LinkLabel(link), _link == link, !Busy, () => SetLink(link));
        }

        if (_narrow)
        {
            Draw.Text(g, _message, _smallFont, _noteRect, _messageIsError ? Palette.Danger : Palette.Muted, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
            return;
        }
        Draw.Text(g, _settings ? LabTexts.Label(_test).ToUpper(CultureInfo.CurrentCulture) : T("TEST", "TESTS", "测试", "測試", "テスト"), _captionFont, _testCaption, Palette.AccentLight, TextFormatFlags.SingleLine);
        if (!Busy) Chip(g, _settingsPill, SettingsText, false, true, () => { _settings = !_settings; DoLayout(); }, _smallFont);
        if (_settings) PaintSettings(g);
        else PaintTests(g);

        var note = _message.Length > 0 ? _message : _settings
            ? T("Vuoto = valore dell'app. Vale solo per il test singolo.", "Empty = the app's own value. Used by the single test only.", "留空 = 应用默认值。仅用于单项测试。", "留空 = App 預設值。僅用於單項測試。", "空欄 = アプリの既定値。単独テストだけに使います。")
            : Busy ? "" : TestDescription(_test);
        Draw.Text(g, note, _smallFont, _noteRect, _message.Length > 0 && _messageIsError ? Palette.Danger : Palette.Muted, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
    }

    /// <summary>The tests, each with its latest result on this link.</summary>
    private void PaintTests(Graphics g)
    {
        int rowH = Math.Min(S(42), _list.Height / LabTests.All.Length);
        for (int i = 0; i < LabTests.All.Length; i++)
        {
            var test = LabTests.All[i];
            bool chosen = test == (Busy ? _queue[Math.Min(_queueAt, _queue.Count - 1)].Test : _test);
            bool fits = LabTests.Fits(test, _link);
            var r = new Rectangle(_list.X, _list.Y + i * rowH, _list.Width, rowH - S(3));
            using (var path = Draw.Rounded(r, S(10)))
            using (var fill = new SolidBrush(chosen ? Color.FromArgb(90, Palette.Accent) : Color.FromArgb(10, Color.White)))
                g.FillPath(fill, path);
            LabCharts.Text(g, LabTexts.Label(test), chosen ? _strongFont : _bodyFont, new Rectangle(r.X + S(12), r.Y, r.Width / 2, r.Height), fits ? Palette.Text : Palette.Faint, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            var last = _history.FirstOrDefault(h => h.Test == test && h.Link == _link && h.Status == "ok");
            var level = last is null ? LabLevel.None : LevelOf(last);
            string value = last is null ? "—" : LabReport.Timed(last) ? $"{last.Headline!.P50Ms.ToString("0.0", CultureInfo.CurrentCulture)} ms" : "";
            LabCharts.Text(g, value, _bodyFont, new Rectangle(r.X + r.Width / 2, r.Y, r.Width / 2 - S(34), r.Height), Palette.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            if (level != LabLevel.None) Mark(g, new RectangleF(r.Right - S(26), r.Y + (r.Height - S(14)) / 2f, S(14), S(14)), level);
            if (fits && !Busy) _hits.Add(new Hit(r, () => { _test = test; _message = ""; ApplyTestParams(); UpdateButtons(); Invalidate(); }, false));
        }
    }

    private void PaintSettings(Graphics g)
    {
        string[] labels =
        [
            _test is LabTests.Latency or LabTests.Tap or LabTests.Idle ? T("Impulsi", "Pulses", "次数", "次數", "回数") : T("Passi / cicli", "Steps / cycles", "步数 / 循环", "步數 / 循環", "ステップ / 回"),
            T("Seme", "Seed", "种子", "種子", "シード"),
            T("Frequenza (Hz)", "Rate (Hz)", "频率 (Hz)", "頻率 (Hz)", "レート (Hz)"),
            T("Secondi", "Seconds", "秒", "秒", "秒"),
        ];
        var boxes = new[] { _count, _seed, _rate, _seconds };
        for (int i = 0; i < 4; i++)
        {
            Draw.Text(g, labels[i], _bodyFont, _paramLabels[i], boxes[i].IsEnabled ? Palette.Text : Palette.Faint, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            Draw.Well(g, _paramWells[i], S(10));
        }
    }

    /// <summary>The companion runs without the system's locale data: day first where the language writes it so.</summary>
    private static string When(DateTime t) => t.ToString(L.Code is "pt" or "it" ? "dd/MM/yyyy HH:mm" : "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string ShortWhen(DateTime t) => t.ToString(L.Code is "pt" or "it" ? "dd/MM HH:mm" : "MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static Color LevelColor(LabLevel level) => level switch
    {
        LabLevel.Good => Palette.Success,
        LabLevel.Warn => Palette.Warning,
        LabLevel.Bad => Palette.Danger,
        _ => Palette.Muted,
    };

    /// <summary>Tick, cross or exclamation: the verdict does not rest on colour alone.</summary>
    private static void Mark(Graphics g, RectangleF box, LabLevel level)
    {
        if (level is LabLevel.Good or LabLevel.Bad)
        {
            Icons.Draw(g, level == LabLevel.Good ? Glyph.Check : Glyph.Clear, box, LevelColor(level));
            return;
        }
        using var pen = new Pen(LevelColor(level), Math.Max(1.5f, box.Width * 0.12f));
        float cx = box.X + box.Width / 2;
        if (level == LabLevel.None)
        {
            g.DrawLine(pen, box.X + box.Width * 0.25f, box.Y + box.Height / 2, box.Right - box.Width * 0.25f, box.Y + box.Height / 2);
            return;
        }
        g.DrawLine(pen, cx, box.Y + box.Height * 0.12f, cx, box.Y + box.Height * 0.6f);
        g.DrawLine(pen, cx, box.Y + box.Height * 0.76f, cx, box.Y + box.Height * 0.88f);
    }

    private string PhaseText(string phase) => phase switch
    {
        "" => T("In attesa", "Idle", "空闲", "閒置", "待機中"),
        "adb" => T("Controllo del telefono…", "Checking the phone…", "检查手机…", "檢查手機…", "スマホを確認中…"),
        "sync" => T("Sincronizzo gli orologi…", "Syncing clocks…", "同步时钟…", "同步時鐘…", "時計を同期中…"),
        "running" => T("In esecuzione sul telefono…", "Running on the phone…", "手机上运行中…", "手機上執行中…", "スマホで実行中…"),
        "finishing" => T("Ultimi stati…", "Last states…", "最后的状态…", "最後的狀態…", "最後の状態…"),
        "collect" => T("Raccolgo i file…", "Collecting files…", "收集文件…", "收集檔案…", "ファイルを収集中…"),
        "analyse" => T("Analizzo…", "Analysing…", "分析中…", "分析中…", "分析中…"),
        "done" => T("Fatto", "Done", "完成", "完成", "完了"),
        "stopped" => T("Fermato", "Stopped", "已停止", "已停止", "停止しました"),
        "error" => T("Errore", "Error", "错误", "錯誤", "エラー"),
        _ => phase,
    };

    private void PaintRight(Graphics g)
    {
        Draw.Glass(g, _rightCard, S(20));
        for (int i = 0; i < 3; i++)
        {
            var view = (View)i;
            Chip(g, _tabs[i], TabText(view), _view == view, true, () => SetView(view));
        }

        int y0 = _content.Y - _scroll;
        using (g.Clip(_content))
        {
            int end = _view switch
            {
                View.Summary => Busy ? PaintRunning(g, y0) : PaintSummary(g, y0),
                View.Details => PaintDetails(g, y0),
                _ => _compare is null ? PaintHistory(g, y0) : PaintCompare(g, y0),
            };
            _contentHeight = end - y0;
        }

        // Scroll hint: a thin thumb on the right edge of the content.
        if (_contentHeight > _content.Height)
        {
            float frac = _content.Height / (float)_contentHeight;
            float h = Math.Max(S(24), _content.Height * frac);
            float t = _content.Y + (_content.Height - h) * (_scroll / (float)Math.Max(1, _contentHeight - _content.Height));
            using var thumb = Draw.Rounded(new RectangleF(_rightCard.Right - S(9), t, S(4), h), S(2));
            using var brush = new SolidBrush(Color.FromArgb(60, Color.White));
            g.FillPath(brush, thumb);
        }
    }

    private void SetView(View view)
    {
        _view = view;
        _scroll = 0;
        if (view == View.History) ReloadHistory();
        else _compare = null;
        DoLayout();
    }

    private Hit? FindHit(Point p)
    {
        for (int i = _hits.Count - 1; i >= 0; i--)
        {
            var h = _hits[i];
            if (h.InContent && !_content.Contains(p)) continue;
            if (h.Rect.Contains(p)) return h;
        }
        return null;
    }

    private void ClampScroll() => _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _contentHeight - _content.Height));

    // ------------------------------------------------------------------ data

    private LabSummary? Summary(LabRunEntry run)
    {
        if (!_summaries.TryGetValue(run.Id, out var s)) _summaries[run.Id] = s = LabHistory.LoadSummary(run.Folder);
        return s;
    }

    private LabLevel LevelOf(LabRunEntry run) => LabReport.Level(run, Summary(run));

    private void ReloadHistory()
    {
        _history = LabHistory.Load();
        _groups = LabReport.Groups(_history);
        _selected.RemoveAll(id => _groups.All(x => x.Id != id));
    }

    private void ShowLatest() => ShowGroup(LabReport.Latest(_groups, _link));

    private void ShowGroup(LabGroup? group, LabRunEntry? run = null)
    {
        _group = group;
        _run = run ?? group?.Main ?? group?.Runs[0];
        _chartStage = null;
        _scroll = 0;
    }

    private void SetLink(string link)
    {
        _link = link;
        _message = "";
        _ready = LabReady.NotConnected;
        if (!LabTests.Fits(_test, link)) _test = LabTests.Latency;
        ApplyTestParams();
        ShowLatest();
        CheckReady();
        DoLayout();
    }

    /// <summary>Is there a phone over ADB, and is it connected the way that will be tested?</summary>
    private async void CheckReady()
    {
        if (_checking || Busy || !IsVisible) return;
        _checking = true;
        var link = _link;
        try
        {
            var (ready, pad) = await Task.Run(async () =>
            {
                int phones = 0;
                if (_adb.AdbPath is { } path)
                    try { phones = (await LabAdb.DevicesAsync(path)).Count; }
                    catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
                bool connected = link switch
                {
                    LabLinks.Usb => _server.Sessions.Any(s => s.IsUsb),
                    LabLinks.Wifi => _server.Sessions.Any(s => !s.IsUsb),
                    _ => EvdevObserver.FindBluetooth() is not null,
                };
                var state = LabReadiness.Of(_adb.AdbPath is not null, phones, connected);
                return (state, state == LabReady.Ready && link != LabLinks.Bluetooth ? EvdevObserver.VirtualPadProblem() : null);
            });
            if (link != _link) return;
            if (ready == _ready && pad == _padProblem) return;
            (_ready, _padProblem) = (ready, pad);
            UpdateButtons();
            Invalidate();
        }
        finally { _checking = false; }
    }

    // ------------------------------------------------------------------ actions

    private List<LabRequest> FullTest() => LabBattery.Requests(_link, LabBattery.NewId(_link)).ToList();

    private void ApplyTestParams()
    {
        // Which parameters each test reads (SPEC §4); the others are greyed out.
        bool count = _test is not (LabTests.Analog or LabTests.Throughput);
        bool rate = _test is LabTests.Analog or LabTests.Throughput or LabTests.Reliability;
        bool seconds = _test is LabTests.Analog or LabTests.Throughput;
        _count.IsEnabled = count;
        _rate.IsEnabled = rate;
        _seconds.IsEnabled = seconds;
        _count.Watermark = count ? LabEngine.DefaultCount(_test).ToString(CultureInfo.InvariantCulture) : "";
        _rate.Watermark = _test switch { LabTests.Analog => "250", LabTests.Reliability => "500", LabTests.Throughput => T("ciclo chiuso", "closed loop", "闭环", "閉環", "クローズドループ"), _ => "" };
        _seconds.Watermark = _test switch { LabTests.Analog => "8", LabTests.Throughput => "10", _ => "" };
        _seed.Watermark = T("casuale", "random", "随机", "隨機", "ランダム");
    }

    private bool TryReadRequest(out LabRequest request, out string error)
    {
        request = new LabRequest { Test = _test, Link = _link };
        error = "";
        bool Int(AC.TextBox box, string name, int min, int max, out int? value)
        {
            value = null;
            var text = (box.Text ?? "").Trim();
            if (!box.IsEnabled || text.Length == 0) return true;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) && v >= min && v <= max)
            {
                value = v;
                return true;
            }
            return false;
        }
        if (!Int(_count, "count", 1, 1_000_000, out var count)) { error = T("Numero non valido", "Invalid count", "次数无效", "次數無效", "回数が無効です"); return false; }
        if (!Int(_rate, "rate", 1, 10_000, out var rate)) { error = T("Frequenza non valida", "Invalid rate", "频率无效", "頻率無效", "レートが無効です"); return false; }
        if (!Int(_seconds, "seconds", 1, 3600, out var seconds)) { error = T("Secondi non validi", "Invalid seconds", "秒数无效", "秒數無效", "秒数が無効です"); return false; }
        long? seed = null;
        if ((_seed.Text ?? "").Trim().Length > 0)
        {
            if (!long.TryParse((_seed.Text ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s)) { error = T("Seed non valido", "Invalid seed", "种子无效", "種子無效", "シードが無効です"); return false; }
            seed = s;
        }
        request.Count = count;
        request.RateHz = rate;
        request.Seconds = seconds;
        request.Seed = seed;
        return true;
    }

    public void AutoRun(LabRequest request)
    {
        _test = request.Test;
        _link = request.Link;
        ApplyTestParams();
        RunQueue([request]);
    }

    private void RunSelected()
    {
        if (TryReadRequest(out var request, out var error)) RunQueue([request]);
        else SetMessage(error, true);
    }

    /// <summary>One test or all of them, one after the other; each is a run of its own in the history.</summary>
    private async void RunQueue(List<LabRequest> requests)
    {
        if (Busy || _engine.Running || requests.Count == 0) return;
        _queue = requests;
        _queueAt = 0;
        _queueLevels.Clear();
        _stopCts = new CancellationTokenSource();
        var stop = _stopCts.Token;
        _settings = false;
        _view = View.Summary;
        _scroll = 0;
        SetMessage("", false);
        _timer.Start();
        DoLayout();
        string? problem = null;
        LabRunEntry? last = null;
        try
        {
            await Task.Run(() => LabBattery.RunAsync(_engine, _link, requests, (request, result) =>
            {
                var entry = result.Folder.Length > 0 ? LabHistory.ReadEntry(result.Folder) : null;
                Dispatcher.UIThread.Post(() =>
                {
                    _queueLevels[request.Test] = entry is null ? LabLevel.Bad : LabReport.Level(entry, result.Summary);
                    if (result.Error is { Length: > 0 } && result.Status != "stopped") problem = $"{LabTexts.Label(request.Test)}: {result.Error}";
                    last = entry ?? last;
                    // It could not even start (phone gone): the others would only fail one by one.
                    if (entry is null) _stopCts?.Cancel();
                    _queueAt++;
                    Invalidate();
                });
            }, stop));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { problem = e.Message; }
        // After the results posted above.
        Dispatcher.UIThread.Post(() =>
        {
            _queue = [];
            _timer.Stop();
            ReloadHistory();
            ShowGroup(last is null ? _group : _groups.FirstOrDefault(x => x.Runs.Any(r => r.Id == last.Id)) ?? _group);
            _message = problem ?? "";
            _messageIsError = problem is not null;
            CheckReady();
            DoLayout();
        });
    }

    private void SetMessage(string message, bool error)
    {
        _message = message;
        _messageIsError = error;
        if (_narrow) DoLayout();
        else Invalidate();
    }

    private void UpdateButtons()
    {
        bool can = !Busy && _ready == LabReady.Ready && _padProblem is null;
        _runAll.Text = $"{LabTexts.Battery} · {Duration(LabReport.Seconds(FullTest()))}";
        _runOne.Text = string.Format(T("Solo {0}", "Only {0}", "仅 {0}", "僅 {0}", "{0} のみ"), LabTexts.Label(_test));
        _runAll.IsEnabled = _runOne.IsEnabled = can;
        _runAll.IsVisible = _runOne.IsVisible = !Busy;
        _stop.IsVisible = Busy;
        _open.IsEnabled = _copyJson.IsEnabled = _export.IsEnabled = _run is not null;
        _compareButton.IsEnabled = _selected.Count == 2;
    }

    /// <summary>"~3 min" or "~20 s".</summary>
    private static string Duration(double seconds) => seconds >= 90 ? $"~{Math.Ceiling(seconds / 60):0} min" : $"~{Math.Max(5, Math.Ceiling(seconds / 5) * 5):0} s";

    private void OpenFolder()
    {
        if (_run is null) return;
        if (Desktop.Open(_run.Folder) is { } error) SetMessage(error, true);
    }

    private async void CopyJson()
    {
        if (_run is null || Clipboard is null) return;
        var path = Path.Combine(_run.Folder, "summary.json");
        try
        {
            await Clipboard.SetTextAsync(await File.ReadAllTextAsync(path));
            SetMessage(T("summary.json copiato", "summary.json copied", "已复制 summary.json", "已複製 summary.json", "summary.json をコピーしました"), false);
        }
        catch (IOException e) { SetMessage(e.Message, true); }
    }

    private async void Export()
    {
        if (_run is null) return;
        // The desktop's own folder picker (xdg-desktop-portal when there is one).
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Mobilepad Lab", AllowMultiple = false });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { } selected) return;
        try
        {
            var target = Path.Combine(selected, Path.GetFileName(_run.Folder));
            Directory.CreateDirectory(target);
            foreach (var file in Directory.GetFiles(_run.Folder))
                File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
            SetMessage(target, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetMessage(e.Message, true); }
    }
}
