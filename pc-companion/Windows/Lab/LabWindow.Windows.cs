using System.Diagnostics;
using Mobilepad.Companion.Lab;

namespace Mobilepad.Companion.Gui;

/// <summary>The Lab on Windows: a WinForms window, XInput and Windows.Gaming.Input.</summary>
internal sealed partial class LabWindow : Form
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 }, _readyTimer = new() { Interval = 2000 };

    private float _scale = 1f;
    private Font _titleFont = null!, _cardTitleFont = null!, _bodyFont = null!, _strongFont = null!, _captionFont = null!,
        _smallFont = null!, _monoFont = null!, _bigFont = null!, _pillFont = null!, _iconFont = null!;
    private Bitmap? _backdrop;
    private bool _built;

    private TextBox[] Boxes => [_count, _seed, _rate, _seconds];
    private PillButton[] Buttons => [_runAll, _runOne, _stop, _open, _copyJson, _export, _compareButton, _back];

    public LabWindow(CompanionServer server, AdbBridge adb)
    {
        _server = server;
        _adb = adb;
        _engine = new LabEngine(new LabHost
        {
            AdbPath = adb.AdbPath,
            CompanionVersion = _version,
            CreateObserver = CreateObserver,
            CheckLink = CheckLink,
        });

        AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Text = $"Mobilepad Lab {_version}";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (ArgumentException) { }
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        KeyPreview = true;
        foreach (var box in Boxes)
        {
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.Well;
            box.ForeColor = Theme.Text;
        }
        Controls.AddRange([.. Boxes, .. Buttons]);

        ApplyScale();
        // Never larger than the screen's working area (laptops at 125% have only ~830 px of height).
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        var frame = SizeFromClientSize(Size.Empty);
        ClientSize = new Size(Math.Min(S(1240), work.Width - frame.Width - S(16)), Math.Min(S(820), work.Height - frame.Height - S(8)));
        StartPosition = FormStartPosition.CenterScreen;

        WarmUpGamingInput();
        Begin();
        _built = true;
        _client = ClientSize;
        DoLayout();
        Shown += (_, _) => { CheckReady(); _readyTimer.Start(); };
    }

    private void Setup(PillButton b, string text, string glyph, bool primary, Action click)
    {
        b.Text = text;
        b.Glyph = glyph;
        b.Primary = primary;
        b.Click += (_, _) => click();
    }

    private int S(float v) => (int)Math.Round(v * _scale);

    private void ApplyScale()
    {
        _scale = DeviceDpi / 96f;
        foreach (var f in new[] { _titleFont, _cardTitleFont, _bodyFont, _strongFont, _captionFont, _smallFont, _monoFont, _bigFont, _pillFont, _iconFont })
            f?.Dispose();
        _titleFont = Fonts.Px(Fonts.Display, S(22), FontStyle.Bold);
        _cardTitleFont = Fonts.Px(Fonts.Display, S(15), FontStyle.Bold);
        _bodyFont = Fonts.Px(Fonts.Body, S(13));
        _strongFont = Fonts.Px(Fonts.Body, S(13), FontStyle.Bold);
        _captionFont = Fonts.Px(Fonts.Body, S(11.5f), FontStyle.Bold);
        _smallFont = Fonts.Px(Fonts.Body, S(11.5f));
        _monoFont = Fonts.Px(Fonts.Mono, S(12.5f));
        _bigFont = Fonts.Px(Fonts.Display, S(38), FontStyle.Bold);
        _pillFont = Fonts.Px(Fonts.Body, S(13), FontStyle.Bold);
        _iconFont = Fonts.Px(Fonts.Icons, S(13));
        foreach (var box in Boxes) box.Font = _monoFont;
        foreach (var b in Buttons)
        {
            b.Font = _pillFont;
            b.IconFont = _iconFont;
        }
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        var min = SizeFromClientSize(new Size(S(480), S(480)));
        MinimumSize = new Size(Math.Min(min.Width, area.Width), Math.Min(min.Height, area.Height));
    }

    private bool OnScreen => Visible;

    private void Post(Action action)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(action);
    }

    private static void Place(Control c, Rectangle r)
    {
        // A borderless text box is as tall as its font: centre it in its well.
        if (c is TextBox box) r = new Rectangle(r.X + 4, r.Y + (r.Height - box.PreferredHeight) / 2, Math.Max(0, r.Width - 8), box.PreferredHeight);
        c.Bounds = r;
    }

    private static void Show(Control c, bool visible) => c.Visible = visible;
    private static void Enable(Control c, bool enabled)
    {
        c.Enabled = enabled;
        if (c is TextBox) c.BackColor = enabled ? Theme.Well : Theme.BackgroundLow;
    }
    private static bool IsOn(Control c) => c.Enabled;
    private static void Hint(TextBox box, string text) => box.PlaceholderText = text;

    private static bool BluetoothPadSeen()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299)) return false;
        try { return WgiObserver.FindName() is not null; }
        catch (Exception) { return false; /* no WinRT gaming input on this system */ }
    }

    /// <summary>Without its driver the companion does not even open: a session always has its pad.</summary>
    private static string? PadProblem() => null;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.DarkTitleBar(Handle, Theme.Background);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        ApplyScale();
        _client = ClientSize;
        DoLayout();
    }

    protected override void OnResize(EventArgs e)
    {
        _backdrop?.Dispose();
        _backdrop = null;
        base.OnResize(e);
        if (!_built) return;
        _client = ClientSize;
        DoLayout();
    }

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
        Draw.HighQuality(e.Graphics);
        PaintScreen(e.Graphics);
    }

    /// <summary>On release, as on Linux: MouseClick skips the second of two quick clicks.</summary>
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left) ClickAt(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = FindHit(e.Location) is { Click: not null } ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Wheel(e.Location, e.Delta * S(60) / 120);
    }

    /// <summary>A run keeps going when the window is closed: it only hides, and reopening shows it.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (Busy && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    private void OpenFolder()
    {
        if (_run is null) return;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_run.Folder}\"") { UseShellExecute = true }); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { SetMessage(e.Message, true); }
    }

    private void CopyJson()
    {
        if (_run is null) return;
        try
        {
            Clipboard.SetText(File.ReadAllText(Path.Combine(_run.Folder, "summary.json")));
            SetMessage(JsonCopied, false);
        }
        catch (Exception e) when (e is IOException or System.Runtime.InteropServices.ExternalException) { SetMessage(e.Message, true); }
    }

    private void Export()
    {
        if (_run is null) return;
        using var dialog = new FolderBrowserDialog { Description = "Mobilepad Lab", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) ExportTo(dialog.SelectedPath);
    }

    // ------------------------------------------------------------------ engine hooks

    private ILabObserver? CreateObserver(string link, string mark)
    {
        if (link == LabLinks.Bluetooth)
            return OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299) ? new WgiObserver() : null;
        // The ViGEm pad of the session on this link; its slot comes from the LED feedback (−1 = find it by the mark).
        var session = _server.Sessions.FirstOrDefault(s => link == LabLinks.Usb ? s.IsUsb : !s.IsUsb);
        return new XInputObserver(session?.PlayerIndex ?? -1, mark);
    }

    private string? CheckLink(string link)
    {
        switch (link)
        {
            case LabLinks.Usb when !_server.Sessions.Any(s => s.IsUsb):
                return T("Collega prima il telefono via USB nell'app.", "Connect the phone over USB in the app first.", "请先在应用中通过 USB 连接手机。", "請先在 App 中透過 USB 連接手機。", "まずアプリで USB 接続してください。");
            case LabLinks.Wifi when !_server.Sessions.Any(s => !s.IsUsb):
                return T("Collega prima il telefono via Wi‑Fi nell'app (ADB serve comunque, anche via cavo).", "Connect the phone over Wi‑Fi in the app first (ADB is still needed, by cable is fine).",
                    "请先在应用中通过 Wi‑Fi 连接手机（仍需要 ADB，可用数据线）。", "請先在 App 中透過 Wi‑Fi 連接手機（仍需要 ADB，可用傳輸線）。", "まずアプリで Wi‑Fi 接続してください（ADB は必要、ケーブルで可）。");
            case LabLinks.Bluetooth:
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299)) return "Windows.Gaming.Input needs Windows 10";
                // Windows enumerates game controllers lazily: give it a moment.
                for (int i = 0; i < 20; i++)
                {
                    if (WgiObserver.FindName() is not null) return null;
                    Thread.Sleep(100);
                }
                return T("Windows non vede il gamepad Bluetooth: associa Mobilepad via Bluetooth e attivalo nell'app.",
                    "Windows does not see the Bluetooth gamepad: pair Mobilepad over Bluetooth and turn it on in the app.",
                    "Windows 未检测到蓝牙手柄：请通过蓝牙配对 Mobilepad 并在应用中开启。", "Windows 未偵測到藍牙手把：請透過藍牙配對 Mobilepad 並在 App 中開啟。",
                    "Windows が Bluetooth ゲームパッドを認識していません：Mobilepad を Bluetooth でペアリングし、アプリで有効にしてください。");
        }
        return null;
    }

    /// <summary>The first access to Windows.Gaming.Input starts the enumeration; do it before a run needs it.</summary>
    private static void WarmUpGamingInput()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299)) return;
        Task.Run(() =>
        {
            try { _ = WgiObserver.FindName(); } catch (Exception) { /* no WinRT gaming input on this system */ }
        });
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _readyTimer.Dispose();
            _backdrop?.Dispose();
            _stopCts?.Dispose();
        }
        base.Dispose(disposing);
    }
}
