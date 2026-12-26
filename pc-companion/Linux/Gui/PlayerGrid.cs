using System.Drawing;
using Avalonia.Input;
using AC = Avalonia.Controls;

namespace Mobilepad.Companion.Gui;

internal sealed partial class CompanionWindow
{
    private readonly Dictionary<PhoneSession, string> _names = [];
    private int _page, _pages;
    private Rectangle _next;
    private readonly string _name = L.T("Nome", "Name", "名字", "名字", "名前", "Nome");
    private static string Label(PhoneSession p) => L.T("G", "P", "P", "P", "P", "J") + (p.Slot + 1);
    private static string NamePath(PhoneSession p) => Path.Combine(Launchers.ConfigDir, $"player-{p.DeviceId:X16}.txt");

    private void LayoutPlayers(List<PhoneSession> sessions)
    {
        foreach (var old in _names.Keys.Where(p => !sessions.Contains(p)).ToList()) _names.Remove(old);
        _pages = Math.Max(1, (sessions.Count + 3) / 4);
        _page = Math.Min(_page, _pages - 1);
        var players = sessions.Skip(4 * _page).Take(4).ToArray();
        var area = Rectangle.Inflate(_mainCard, -12, -12);
        if (_pages > 1)
        {
            area.Height -= 32;
            _next = new Rectangle(area.X, area.Bottom + 4, area.Width, 28);
        }
        int columns = players.Length >= 2 ? 2 : 1, rows = players.Length >= 3 ? 2 : 1;
        int w = (area.Width + 10) / columns, h = (area.Height + 10) / rows;
        for (int i = 0; i < _views.Length; i++)
        {
            var view = _views[i];
            view.Phone = players.ElementAtOrDefault(i);
            view.IsVisible = _tab == Tab.Controller && i < Math.Max(1, players.Length);
            if (!view.IsVisible) continue;
            int x = players.Length == 3 && i == 2 ? w / 2 : i % columns * w;
            view.Cell = new Rectangle(area.X + x, area.Y + i / columns * h, w - 10, h - 10);
            var body = Rectangle.Inflate(view.Cell, -8, -8);
            if (view.Phone is { } p)
            {
                body.Y += 36;
                body.Height -= 36;
                if (_names.TryAdd(p, "") && p.DeviceId != 0 && File.Exists(NamePath(p)))
                {
                    try { _names[p] = File.ReadAllText(NamePath(p)).Trim(); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write(e.Message); }
                }
            }
            PaintedControl.Place(view, body);
            view.InvalidateVisual();
        }
    }

    private void PaintPlayers(Graphics g)
    {
        const TextFormatFlags line = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        if (_pages > 1)
        {
            Draw.Text(g, $"{_page + 1} / {_pages}   →", _pillFont, _next, Palette.AccentLight, line | TextFormatFlags.HorizontalCenter);
            _hits.Add(new Hit(_next, () => { _page = (_page + 1) % _pages; DoLayout(); }));
        }
        foreach (var view in _views)
        {
            if (!view.IsVisible || view.Phone is not { } p) continue;
            var r = view.Cell;
            var header = new Rectangle(r.X, r.Y, r.Width, 40);
            using var path = Draw.Rounded(r, 16);
            using var fill = new SolidBrush(Color.FromArgb(header == _hover ? 24 : 10, Color.White));
            g.FillPath(fill, path);
            bool selected = p == _selected;
            using var border = new Pen(selected ? Palette.Accent : Color.FromArgb(30, Color.White), selected ? 1.5f : 1);
            g.DrawPath(border, path);
            var ink = Hues[p.Slot % Hues.Length].Top;
            Draw.Text(g, Label(p), _seatFont, new Rectangle(r.X + 12, r.Y, 34, 40), ink, line);
            string link = p.IsUsb ? "USB" : "Wi-Fi";
            if (p.RttMs is { } ms) link += $"  {(ms < 1 ? "<1" : Math.Round(ms).ToString())} ms";
            int width = Draw.Measure(link, _captionFont).Width + 4;
            var status = new Rectangle(r.Right - width - 10, r.Y, width, 40);
            Draw.Dot(g, new PointF(status.X - 9, r.Y + 20), 7, p.HasState ? Palette.Success : Palette.Warning);
            Draw.Text(g, link, _captionFont, status, Palette.Muted, line);
            var name = Rectangle.FromLTRB(r.X + 46, r.Y, status.X - 17, header.Bottom);
            Draw.Text(g, _names[p] == "" ? "+ " + _name : _names[p], _gameFont, name,
                header == _hover ? ink : Palette.Text, line | TextFormatFlags.EndEllipsis);
            _hits.Add(new Hit(r, () => { _selected = p; _surface.InvalidateVisual(); }));
            _hits.Add(new Hit(header, () => EditName(p)));
        }
    }

    private async void EditName(PhoneSession p)
    {
        if (!_names.TryGetValue(p, out var current)) return;
        var field = new AC.TextBox { Text = current, MaxLength = 24, Watermark = _name };
        var save = new AC.Button { Content = L.T("Salva", "Save", "保存", "儲存", "保存", "Salvar"), IsDefault = true };
        var dialog = new AC.Window
        {
            Title = $"{Label(p)} · {_name}", Width = 320, Height = 130, CanResize = false,
            WindowStartupLocation = AC.WindowStartupLocation.CenterOwner,
            Content = new AC.StackPanel { Margin = new Avalonia.Thickness(18), Spacing = 12, Children = { field, save } }
        };
        dialog.Opened += (_, _) => { field.Focus(); field.SelectAll(); };
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
        save.Click += (_, _) => dialog.Close(true);
        if (!await dialog.ShowDialog<bool>(this)) return;
        string value = field.Text?.Trim() ?? "";
        if (_names.ContainsKey(p)) _names[p] = value;
        _surface.InvalidateVisual();
        if (p.DeviceId == 0) return;
        try
        {
            Directory.CreateDirectory(Launchers.ConfigDir);
            File.WriteAllText(NamePath(p), value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            new MessageWindow("Mobilepad", L.T("Nome non salvato", "Name not saved", "名字未保存", "名字未儲存", "保存できません", "Nome não salvo"), e.Message).Show(this);
        }
    }

    private sealed class LiveView(CompanionWindow owner) : PaintedControl
    {
        public PhoneSession? Phone;
        public Rectangle Cell;
        private MotionPreview? _motion;
        private bool _expired;
        private (bool Live, ControllerState State, int? Rtt) _shown;
        private (bool Live, ControllerState State, int? Rtt) Snapshot() =>
            Phone is { } p ? (p.HasState, p.State, p.RttMs is { } ms ? (int)Math.Round(ms) : null) : default;

        public void Refresh()
        {
            if (!IsVisible) return;
            var now = Snapshot();
            if (now.Live != _shown.Live || now.Rtt != _shown.Rtt) owner._surface.InvalidateVisual();
            var motion = Phone?.Motion;
            if (now != _shown || !ReferenceEquals(_motion, motion) || _expired != (motion?.Expired(Environment.TickCount64) ?? false))
                InvalidateVisual();
        }

        protected override void Paint(Graphics g)
        {
            var area = new Rectangle(0, 0, (int)Bounds.Width, (int)Bounds.Height);
            _shown = Snapshot();
            _motion = Phone?.Motion;
            _expired = _motion?.Expired(Environment.TickCount64) ?? false;
            if (Phone is not null) area = owner.PaintSensors(g, area, _motion, _expired);
            using (_shown.Live ? null : g.Opacity(0.35))
                ControllerPainter.Paint(g, area, _shown.State, _shown.Live, owner.RenderScaling);
            if (!_shown.Live && (Phone is null || owner._views[1].Phone is null))
                owner.PaintHint(g, area, Phone);
        }
    }
}
