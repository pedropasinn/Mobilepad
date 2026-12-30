global using TextBox = Avalonia.Controls.TextBox;
using System.Drawing;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Mobilepad.Companion.Lab;
using AC = Avalonia.Controls;

namespace Mobilepad.Companion.Gui;

/// <summary>The Lab on Linux: an Avalonia window, evdev and the desktop's own dialogs.</summary>
internal sealed partial class LabWindow : AC.Window
{
    private readonly Surface _surface;
    private readonly AC.Canvas _overlay = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _readyTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    // Sizes are in Avalonia's device-independent pixels: the desktop's scaling is applied for us.
    private const float _scale = 1f;
    private readonly Font _titleFont = Fonts.Px(Fonts.Display, 22, Weight.Bold), _cardTitleFont = Fonts.Px(Fonts.Display, 15, Weight.Bold),
        _bodyFont = Fonts.Px(Fonts.Body, 13), _strongFont = Fonts.Px(Fonts.Body, 13, Weight.Bold), _captionFont = Fonts.Px(Fonts.Body, 11.5f, Weight.Bold),
        _smallFont = Fonts.Px(Fonts.Body, 11.5f), _monoFont = Fonts.Px(Fonts.Mono, 12.5f), _bigFont = Fonts.Px(Fonts.Display, 40, Weight.Bold),
        _pillFont = Fonts.Px(Fonts.Body, 13, Weight.Bold);

    /// <summary>False once the window has really closed (it only hides while a run is going on).</summary>
    public bool IsAlive { get; private set; } = true;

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
        _overlay.Children.AddRange([_count, _seed, _rate, _seconds, _runAll, _runOne, _stop, _open, _copyJson, _export, _compareButton, _back]);
        Begin();
        Opened += (_, _) => { CheckReady(); _readyTimer.Start(); };

        SizeChanged += (_, e) =>
        {
            _client = new Size((int)e.NewSize.Width, (int)e.NewSize.Height);
            DoLayout();
        };
        Point At(PointerEventArgs e) => e.GetPosition(_surface) is var p ? new Point((int)p.X, (int)p.Y) : default;
        _surface.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left) ClickAt(At(e));
        };
        _surface.PointerMoved += (_, e) => _surface.Cursor = FindHit(At(e)) is { Click: not null } ? new Cursor(StandardCursorType.Hand) : Cursor.Default;
        _surface.PointerWheelChanged += (_, e) => Wheel(At(e), (int)Math.Round(e.Delta.Y * 60));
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

    private bool OnScreen => IsVisible;

    private static void Post(Action action) => Dispatcher.UIThread.Post(action);

    private static void Place(AC.Control c, Rectangle r) => PaintedControl.Place(c, r);
    private static void Show(AC.Control c, bool visible) => c.IsVisible = visible;
    private static void Enable(AC.Control c, bool enabled) => c.IsEnabled = enabled;
    private static bool IsOn(AC.Control c) => c.IsEnabled;
    private static void Hint(AC.TextBox box, string text) => box.Watermark = text;

    private static bool BluetoothPadSeen() => EvdevObserver.FindBluetooth() is not null;
    private static string? PadProblem() => EvdevObserver.VirtualPadProblem();

    private sealed class Surface(LabWindow owner) : PaintedControl
    {
        protected override void Paint(Graphics g)
        {
            Draw.Backdrop(g, owner._client);
            owner.PaintScreen(g);
        }
    }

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

    private async void CopyJson()
    {
        if (_run is null || Clipboard is null) return;
        try
        {
            await Clipboard.SetTextAsync(await File.ReadAllTextAsync(Path.Combine(_run.Folder, "summary.json")));
            SetMessage(JsonCopied, false);
        }
        catch (IOException e) { SetMessage(e.Message, true); }
    }

    private void OpenFolder()
    {
        if (_run is not null && Desktop.Open(_run.Folder) is { } error) SetMessage(error, true);
    }

    private async void Export()
    {
        if (_run is null) return;
        // The desktop's own folder picker (xdg-desktop-portal when there is one).
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Mobilepad Lab", AllowMultiple = false });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } selected) ExportTo(selected);
    }
}
