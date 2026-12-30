using System.Drawing;
using System.Globalization;
using Mobilepad.Companion.Lab;

namespace Mobilepad.Companion.Gui;

/// <summary>History tab: how the chosen link evolved, every full test or single run on one line, and two of them side by side.</summary>
internal sealed partial class LabWindow
{
    private readonly List<string> _selected = [];
    private bool _allLinks;
    private List<LabChange>? _compare;
    private LabGroup? _compareA, _compareB;

    private int PaintHistory(Graphics g, int y)
    {
        var c = _content;
        int fx = c.X;
        foreach (var all in new[] { false, true })
        {
            string label = all ? T("Tutti i collegamenti", "Every link", "所有连接", "所有連線", "すべての接続") : LabTexts.LinkLabel(_link);
            int w = Draw.Measure(label, _pillFont).Width + S(28);
            var value = all;
            Chip(g, new Rectangle(fx, y, w, S(30)), label, _allLinks == all, true, () => { _allLinks = value; _scroll = 0; Invalidate(); });
            _hits[^1] = _hits[^1] with { InContent = true };
            fx += w + S(6);
        }
        if (c.Width >= S(700))
        LabCharts.Text(g, T("Tocca una riga per aprirla; seleziona due caselle per confrontare.", "Click a line to open it; tick two boxes to compare.", "点击一行打开；勾选两项进行比较。", "點擊一列開啟；勾選兩項進行比較。", "行をクリックで開く、2 つ選んで比較。"),
            _smallFont, new Rectangle(fx + S(10), y, c.Right - fx - S(10), S(30)), Palette.Faint, TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
        y += S(42);

        if (!_allLinks && LabReport.Trend(_history, _link) is { Count: >= 2 } trend)
        {
            PaintTrend(g, new Rectangle(c.X, y, c.Width, S(170)), trend);
            y += S(170) + S(14);
        }

        var groups = _allLinks ? _groups : _groups.Where(x => x.Link == _link).ToList();
        if (groups.Count == 0)
        {
            LabCharts.Text(g, T("Nessuna esecuzione salvata.", "No saved runs yet.", "还没有保存的运行。", "尚無已儲存的執行。", "保存された実行はまだありません。"),
                _bodyFont, new Rectangle(c.X, y + S(40), c.Width, S(30)), Palette.Faint, TextFormatFlags.HorizontalCenter);
            return y + S(80);
        }

        bool tight = c.Width < S(640);
        string[] head = ["", T("Quando", "When", "时间", "時間", "日時"), T("Test", "Test", "测试", "測試", "テスト"), T("Link", "Link", "连接", "連線", "接続"), "App",
            T("Tipico", "Typical", "典型", "典型", "通常"), "95%", T("Superati", "Passed", "通过", "通過", "合格")];
        float[] weights = [0.45f, 1.7f, 2f, 1f, 0.8f, 0.9f, 0.9f, 1f];
        // The link is the filter's, unless every link is listed; the app's version is in the summary too.
        if (tight) (weights[1], weights[3], weights[4]) = (2.2f, _allLinks ? 1.1f : 0, 0);
        float total = weights.Sum();
        var xs = new int[weights.Length + 1];
        xs[0] = c.X + S(12);
        for (int i = 0; i < weights.Length; i++) xs[i + 1] = xs[i] + (int)((c.Width - S(24)) * weights[i] / total);
        int rowH = S(38);
        for (int i = 1; i < head.Length; i++)
            if (weights[i] > 0)
            LabCharts.Text(g, head[i], _captionFont, new Rectangle(xs[i], y, xs[i + 1] - xs[i] - S(6), S(22)), Palette.Faint, i >= 5 ? TextFormatFlags.Right : 0);
        y += S(24);
        foreach (var group in groups)
        {
            var row = new Rectangle(c.X, y, c.Width, rowH - S(4));
            int sel = _selected.IndexOf(group.Id);
            using (var path = Draw.Rounded(row, S(10)))
            using (var fill = new SolidBrush(sel >= 0 ? Color.FromArgb(70, Palette.Accent) : Color.FromArgb(_group?.Id == group.Id ? 26 : 10, Color.White)))
                g.FillPath(fill, path);
            var box = new Rectangle(xs[0], row.Y + (row.Height - S(20)) / 2, S(20), S(20));
            using (var path = Draw.Rounded(box, S(6)))
            {
                using var fill = new SolidBrush(sel >= 0 ? Palette.Accent : Color.FromArgb(20, Color.White));
                g.FillPath(fill, path);
                using var pen = new Pen(Color.FromArgb(90, Color.White));
                g.DrawPath(pen, path);
            }
            if (sel >= 0) Icons.Draw(g, Glyph.Check, new RectangleF(box.X + S(3), box.Y + S(3), S(14), S(14)), Color.White);

            var main = group.Main;
            string name = group.Runs.Count == 1 ? LabTexts.Label(group.Runs[0].Test)
                : group.Runs.Count >= 5 ? LabTexts.Battery : string.Join(", ", group.Runs.Select(r => LabTexts.Label(r.Test)));
            string[] cells = ["", When(group.When), name, LabTexts.LinkLabel(group.Link), group.Runs[0].AppVersion.Length > 0 ? group.Runs[0].AppVersion : "—",
                main is null ? "—" : $"{One(main.Headline!.P50Ms)} ms", main is null ? "—" : $"{One(main.Headline!.P95Ms)} ms", group.Judged == 0 ? "—" : $"{group.Passed} / {group.Judged}"];
            for (int i = 1; i < cells.Length; i++)
            {
                if (weights[i] == 0) continue;
                var color = i == 7 ? group.Judged == 0 ? Palette.Faint : LevelColor(LabReport.Level(group.Runs.Select(LevelOf))) : i is 1 or 5 ? Palette.Text : Palette.Muted;
                LabCharts.Text(g, cells[i], i == 7 ? _strongFont : _bodyFont, new Rectangle(xs[i], row.Y, xs[i + 1] - xs[i] - S(6), row.Height), color,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | (i >= 5 ? TextFormatFlags.Right : 0));
            }
            var target = group;
            _hits.Add(new Hit(row, () => { ShowGroup(target); SetView(View.Summary); }, true));
            // The whole left end of the line ticks the box, not only its 20 pixels.
            _hits.Add(new Hit(Rectangle.FromLTRB(row.X, row.Y, xs[1] - S(4), row.Bottom), () => ToggleSelect(target.Id), true));
            y += rowH;
        }
        return y;
    }

    private void PaintTrend(Graphics g, Rectangle r, List<LabRunEntry> runs)
    {
        Draw.Well(g, r, S(14));
        int x = r.X + S(16), w = r.Width - S(32);
        LabCharts.Text(g, string.Format(T("RITARDO NEL TEMPO · {0}", "DELAY OVER TIME · {0}", "延迟变化 · {0}", "延遲變化 · {0}", "遅延の推移 · {0}"), LabTexts.LinkLabel(_link)), _captionFont, new Rectangle(x, r.Y + S(12), w, S(18)), Palette.AccentLight);

        // Legend, on the right of the title.
        string typical = T("Tipico", "Typical", "典型", "典型", "通常"), slow = T("95 su 100", "95 in 100", "95%", "95%", "95%");
        int lx = r.Right - S(16);
        foreach (var (text, color) in new[] { (slow, Palette.Warning), (typical, LabCharts.Estimated) })
        {
            int tw = Draw.Measure(text, _smallFont).Width;
            lx -= tw;
            LabCharts.Text(g, text, _smallFont, new Rectangle(lx, r.Y + S(12), tw + S(2), S(18)), Palette.Muted);
            lx -= S(14);
            using var dot = new SolidBrush(color);
            g.FillEllipse(dot, lx, r.Y + S(16), S(8), S(8));
            lx -= S(14);
        }

        int most = Math.Clamp(r.Width / S(96), 2, 12);
        if (runs.Count > most) runs = runs.Skip(runs.Count - most).ToList();
        var plot = Rectangle.FromLTRB(x + S(34), r.Y + S(48), r.Right - S(34), r.Bottom - S(34));
        double max = Math.Max(LabVerdict.FrameMs * 1.1, runs.Max(e => e.Headline!.P95Ms) * 1.1);
        float Y(double ms) => plot.Bottom - (float)(ms / max * plot.Height);
        float X(int i) => plot.X + plot.Width * (i + 0.5f) / runs.Count;
        using (var pen = new Pen(Color.FromArgb(90, Color.White), 1f) { DashStyle = DashStyle.Dash }) g.DrawLine(pen, plot.X, Y(LabVerdict.FrameMs), plot.Right, Y(LabVerdict.FrameMs));
        using (var pen = new Pen(Color.FromArgb(30, Color.White), 1f)) g.DrawLine(pen, plot.X, plot.Bottom, plot.Right, plot.Bottom);
        LabCharts.Text(g, "16.7", _smallFont, new Rectangle(x - S(4), (int)Y(LabVerdict.FrameMs) - S(9), S(34), S(18)), Palette.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        LabCharts.Text(g, "0", _smallFont, new Rectangle(x - S(4), plot.Bottom - S(9), S(34), S(18)), Palette.Faint, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        foreach (var (pick, color, above) in new (Func<Headline, double>, Color, bool)[] { (h => h.P95Ms, Palette.Warning, true), (h => h.P50Ms, LabCharts.Estimated, false) })
        {
            var points = runs.Select((e, i) => new PointF(X(i), Y(pick(e.Headline!)))).ToArray();
            using (var pen = new Pen(Color.FromArgb(150, color), 2f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, points);
            for (int i = 0; i < points.Length; i++)
            {
                using var dot = new SolidBrush(color);
                g.FillEllipse(dot, points[i].X - S(4), points[i].Y - S(4), S(8), S(8));
                LabCharts.Text(g, One(pick(runs[i].Headline!)), _smallFont, new Rectangle((int)points[i].X + S(7), (int)points[i].Y - (above ? S(17) : S(9)), S(40), S(18)), Palette.Text, TextFormatFlags.VerticalCenter);
            }
        }
        for (int i = 0; i < runs.Count; i++)
            LabCharts.Text(g, $"{runs[i].When.ToString(L.Code is "pt" or "it" ? "dd/MM" : "MM-dd", CultureInfo.InvariantCulture)} · {runs[i].AppVersion}", _smallFont, new Rectangle((int)X(i) - S(50), plot.Bottom + S(8), S(100), S(18)), Palette.Faint, TextFormatFlags.HorizontalCenter);
    }

    private void ToggleSelect(string id)
    {
        if (!_selected.Remove(id))
        {
            _selected.Add(id);
            if (_selected.Count > 2) _selected.RemoveAt(0);
        }
        UpdateButtons();
        Invalidate();
    }

    private void CompareSelected()
    {
        if (_selected.Count != 2) return;
        // The older one on the left.
        var pair = _selected.Select(id => _groups.First(x => x.Id == id)).OrderBy(x => x.Runs[0].Id, StringComparer.Ordinal).ToList();
        (_compareA, _compareB) = (pair[0], pair[1]);
        Dictionary<string, LabSummary> Of(LabGroup group) => group.Runs.Where(r => r.Status == "ok" && Summary(r) is not null).GroupBy(r => r.Test).ToDictionary(x => x.Key, x => Summary(x.Last())!);
        _compare = LabReport.Compare(Of(pair[0]), Of(pair[1]));
        _scroll = 0;
        DoLayout();
    }

    private int PaintCompare(Graphics g, int y)
    {
        var c = _content;
        if (_compare is null || _compareA is null || _compareB is null) return y;
        string Name(LabGroup x) => (_compareA.Link == _compareB.Link ? "" : LabTexts.LinkLabel(x.Link) + " · ") + $"{(_narrow ? ShortWhen(x.When) : When(x.When))} · {x.Runs[0].AppVersion}";
        int better = _compare.Count(r => r.Better), same = _compare.Count(r => r.Same), worse = _compare.Count - better - same;
        string title = _compare.Count == 0 ? T("Nessun test in comune", "No test in common", "没有相同的测试", "沒有相同的測試", "共通のテストがありません")
            : string.Format(T("Migliorati {0} · peggiorati {1} · uguali {2}", "Better {0} · worse {1} · same {2}", "{0} 项更好，{1} 项更差，{2} 项相同", "{0} 項更好，{1} 項更差，{2} 項相同", "改善 {0}、悪化 {1}、同じ {2}"), better, worse, same);
        LabCharts.Text(g, title, _titleFont, new Rectangle(c.X, y, c.Width, S(30)), Palette.Text, TextFormatFlags.EndEllipsis);
        y += S(40);
        if (_compare.Count == 0) return y;

        int nameW = c.Width * 28 / 100, colW = (c.Width - nameW) / 3;
        void Cells(string a, string b, string d, Font font, Color color, Color last, int h)
        {
            string[] values = [a, b, d];
            for (int i = 0; i < 3; i++)
                LabCharts.Text(g, values[i], i == 2 ? _strongFont : font, new Rectangle(c.X + nameW + i * colW, y, colW - S(12), h), i == 2 ? last : color, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
        Cells(Name(_compareA), Name(_compareB), T("Differenza", "Difference", "差异", "差異", "差"), _smallFont, Palette.Muted, Palette.Muted, S(22));
        y += S(28);
        string test = "";
        foreach (var row in _compare)
        {
            if (row.Test != test)
            {
                test = row.Test;
                y += S(6);
                LabCharts.Text(g, LabTexts.Label(test), _strongFont, new Rectangle(c.X + S(4), y, nameW, S(22)), Palette.AccentLight);
                y += S(24);
            }
            string N(double v) => v.ToString(row.Unit == "ms" ? "0.0" : "0.#", CultureInfo.CurrentCulture) + (row.Unit.Length > 0 ? " " + row.Unit : "");
            using (var line = new Pen(Color.FromArgb(18, Color.White))) g.DrawLine(line, c.X, y + S(27), c.Right, y + S(27));
            LabCharts.Text(g, LabTexts.CheckName(row.Key), _bodyFont, new Rectangle(c.X + S(4), y, nameW - S(4), S(28)), Palette.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            Cells(N(row.A), N(row.B), row.Same ? T("uguale", "same", "相同", "相同", "同じ") : (row.Delta > 0 ? "+" : "−") + N(Math.Abs(row.Delta)), _bodyFont, Palette.Text,
                row.Same ? Palette.Muted : row.Better ? Palette.Success : Palette.Danger, S(28));
            y += S(28);
        }
        y += S(10);
        LabCharts.Text(g, T("\"Uguale\": la differenza rientra nel margine della misura.", "\"Same\": the difference is within what the measurement varies.", "“相同”：差异在测量误差范围内。", "「相同」：差異在量測誤差範圍內。", "「同じ」：差は測定のばらつきの範囲内。"),
            _smallFont, new Rectangle(c.X + S(4), y, c.Width, S(18)), Palette.Faint);
        return y + S(24);
    }
}
