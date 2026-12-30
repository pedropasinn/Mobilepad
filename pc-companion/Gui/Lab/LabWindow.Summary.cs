using System.Drawing;
using System.Globalization;
using Mobilepad.Companion.Lab;

namespace Mobilepad.Companion.Gui;

/// <summary>Summary tab: is it good to play, how late a press is against a frame of the game, where the time goes, test by test.</summary>
internal sealed partial class LabWindow
{
    private int PaintEmpty(Graphics g, int y)
    {
        var c = _content;
        string link = LabTexts.LinkLabel(_link);
        LabCharts.Text(g, string.Format(T("Ancora nessun test via {0}", "No {0} test yet", "尚无 {0} 测试", "尚無 {0} 測試", "{0} のテストはまだありません"), link), _titleFont,
            new Rectangle(c.X, y + c.Height / 3, c.Width, S(32)), Palette.Text, TextFormatFlags.HorizontalCenter);
        LabCharts.Text(g, T("Il test completo dice se il collegamento è buono per giocare.", "The full test tells whether this link is good to play with.", "全部测试会告诉你此连接是否适合游戏。", "全部測試會告訴你此連線是否適合遊戲。", "一括テストで、この接続がゲームに向くか分かります。"),
            _bodyFont, new Rectangle(c.X, y + c.Height / 3 + S(38), c.Width, S(24)), Palette.Muted, TextFormatFlags.HorizontalCenter);
        return y + c.Height;
    }

    /// <summary>Why a run has no numbers, or cannot be trusted.</summary>
    private static string ProblemText(LabRunEntry run) => run.Status switch
    {
        "stopped" => T("Test interrotto prima della fine.", "The test was stopped before the end.", "测试在结束前被停止。", "測試在結束前被停止。", "テストは終了前に停止されました。"),
        "wrong_link" => T("Il telefono stava giocando su un altro collegamento.", "The phone was playing over another link.", "手机当时使用的是另一种连接。", "手機當時使用的是另一種連線。", "スマホは別の接続を使っていました。"),
        "timeout" or "no_done" => T("Il telefono non ha finito il test in tempo.", "The phone did not finish the test in time.", "手机未能按时完成测试。", "手機未能及時完成測試。", "スマホが時間内にテストを終えませんでした。"),
        _ => T("Il test non è riuscito.", "The test failed.", "测试失败。", "測試失敗。", "テストに失敗しました。"),
    };

    private int PaintSummary(Graphics g, int y)
    {
        if (_group is not { } group || _run is null) return PaintEmpty(g, y);
        var c = _content;
        bool roomy = c.Height >= S(560);
        int gap = S(roomy ? 14 : 10);

        // ---- The answer ----
        var levels = group.Runs.Select(LevelOf).ToList();
        var level = LabReport.Level(levels);
        string title = level switch
        {
            LabLevel.Good => group.Runs.Count >= 5 ? T("Pronto per giocare", "Ready to play", "适合游戏", "適合遊戲", "ゲームに十分です")
                : T("Quello che è stato provato va bene", "What was tested is fine", "已测试的项目均正常", "已測試的項目均正常", "試した項目は問題ありません"),
            LabLevel.Warn => T("Si gioca, con qualcosa da migliorare", "Playable, with something to improve", "可以游戏，但有待改善", "可以遊戲，但有待改善", "遊べますが、改善の余地があります"),
            LabLevel.Bad => T("C'è un problema da risolvere", "There is a problem to solve", "存在需要解决的问题", "存在需要解決的問題", "解決すべき問題があります"),
            _ => T("Misurato, senza giudizio", "Measured, without a verdict", "已测量，无评价", "已量測，無評價", "計測のみ（判定なし）"),
        };
        var head = new Rectangle(c.X, y, c.Width, S(66));
        using (var path = Draw.Rounded(head, S(16)))
        using (var fill = new SolidBrush(Color.FromArgb(34, LevelColor(level))))
            g.FillPath(fill, path);
        using (var disc = new SolidBrush(Color.FromArgb(50, LevelColor(level))))
            g.FillEllipse(disc, head.X + S(16), head.Y + S(13), S(40), S(40));
        Mark(g, new RectangleF(head.X + S(25), head.Y + S(22), S(22), S(22)), level);
        LabCharts.Text(g, title, _titleFont, new Rectangle(head.X + S(70), head.Y + S(8), head.Width - S(84), S(28)), Palette.Text, TextFormatFlags.EndEllipsis);
        var info = new List<string> { LabTexts.LinkLabel(group.Link), When(group.When) };
        if (group.Judged > 0) info.Add(string.Format(T("{0} di {1} test superati", "{0} of {1} tests passed", "{1} 项测试中通过 {0} 项", "{1} 項測試中通過 {0} 項", "{1} 件中 {0} 件合格"), group.Passed, group.Judged));
        if (_run.AppVersion.Length > 0) info.Add($"app {_run.AppVersion}");
        if (_run.Device.Length > 0) info.Add(_run.Device);
        LabCharts.Text(g, string.Join("  ·  ", info), _smallFont, new Rectangle(head.X + S(70), head.Y + S(38), head.Width - S(84), S(18)), Palette.Muted, TextFormatFlags.EndEllipsis);
        y = head.Bottom + S(8);

        // ---- What to do about it ----
        var advice = group.Runs.Select(Summary).OfType<LabSummary>().SelectMany(s => s.Checks.Where(k => !k.Ok).Select(k => LabTexts.Advice(k.Key, group.Link))).FirstOrDefault(a => a is not null);
        if (advice is not null)
        {
            int ah = Draw.Measure(advice, _bodyFont, c.Width - S(8), TextFormatFlags.WordBreak).Height;
            Draw.Text(g, advice, _bodyFont, new Rectangle(c.X + S(4), y, c.Width - S(8), ah + S(2)), Palette.Text, TextFormatFlags.WordBreak | TextFormatFlags.PreserveGraphicsClipping);
            y += ah + S(8);
        }
        y += gap - S(8);

        // ---- How late, and where the time goes ----
        if (group.Main is { } main && Summary(main) is { } s)
        {
            bool wide = c.Width >= S(700);
            int h = S(168), leftW = wide ? (c.Width - gap) * 58 / 100 : c.Width;
            PaintDelay(g, new Rectangle(c.X, y, leftW, h), group, main);
            var second = wide ? new Rectangle(c.X + leftW + gap, y, c.Width - leftW - gap, h) : new Rectangle(c.X, y + h + gap, c.Width, h);
            PaintSplit(g, second, s);
            y = second.Bottom + gap;
        }

        // ---- Test by test ----
        var tests = LabTests.All.Where(t => LabTests.Fits(t, group.Link)).ToList();
        int cols = c.Width >= S(560) ? 3 : 2, cg = S(8), w = (c.Width - (cols - 1) * cg) / cols, rows = (tests.Count + cols - 1) / cols;
        int rh = Math.Clamp((_content.Bottom - (y + _scroll) - (rows - 1) * cg) / rows, S(58), S(100));
        for (int i = 0; i < tests.Count; i++)
            PaintTestCard(g, new Rectangle(c.X + i % cols * (w + cg), y + i / cols * (rh + cg), w, rh), tests[i], group.Of(tests[i]));
        return y + rows * (rh + cg) - cg;
    }

    /// <summary>The typical press and the slowest 5 % on a ruler whose unit is one frame of a 60 Hz game.</summary>
    private void PaintDelay(Graphics g, Rectangle r, LabGroup group, LabRunEntry main)
    {
        var h = main.Headline!;
        Draw.Well(g, r, S(14));
        int x = r.X + S(16), w = r.Width - S(32), y = r.Y + S(12);
        LabCharts.Text(g, T("DAL TOCCO AL GIOCO", "FROM TOUCH TO GAME", "从触摸到游戏", "從觸控到遊戲", "タッチからゲームまで"), _captionFont, new Rectangle(x, y, w, S(18)), Palette.AccentLight);
        if (LabReport.Previous(_groups, group) is { Headline: { } before } previous)
        {
            double noise = Summary(main) is { } now && Summary(previous) is { } then ? LabReport.MedianNoise(now, then) : Math.Max(h.UncertaintyMs, before.UncertaintyMs), delta = h.P50Ms - before.P50Ms;
            string was = string.Format(T("prima {0} ms", "before {0} ms", "之前 {0} ms", "之前 {0} ms", "前回 {0} ms"), One(before.P50Ms));
            LabCharts.Text(g, was, _smallFont, new Rectangle(x, y, w, S(18)), Math.Abs(delta) <= noise ? Palette.Muted : delta < 0 ? Palette.Success : Palette.Warning, TextFormatFlags.Right);
        }
        y += S(20);
        string number = One(h.P50Ms);
        int nw = Draw.Measure(number, _bigFont).Width;
        LabCharts.Text(g, number, _bigFont, new Rectangle(x, y, nw + S(8), S(50)), Palette.Text, TextFormatFlags.VerticalCenter);
        LabCharts.Text(g, "ms", _cardTitleFont, new Rectangle(x + nw + S(6), y + S(18), S(30), S(22)), Palette.Muted);
        int tx = x + nw + S(46);
        LabCharts.Text(g, T("metà dei tocchi arriva entro questo tempo", "half of the presses arrive within this time", "一半的按键在此时间内到达", "一半的按鍵在此時間內送達", "半分の入力がこの時間内に届きます"),
            _smallFont, new Rectangle(tx, y + S(9), r.Right - S(12) - tx, S(18)), Palette.Muted, TextFormatFlags.EndEllipsis);
        LabCharts.Text(g, string.Format(T("95 su 100 entro {0} ms", "95 in 100 within {0} ms", "95% 在 {0} ms 内", "95% 在 {0} ms 內", "95% は {0} ms 以内"), One(h.P95Ms)),
            _strongFont, new Rectangle(tx, y + S(26), r.Right - S(12) - tx, S(20)), h.P95Ms <= LabVerdict.FrameMs ? Palette.Text : Palette.Warning, TextFormatFlags.EndEllipsis);
        y = r.Bottom - S(58);

        // The ruler.
        double max = Math.Max(LabVerdict.FrameMs * 1.25, h.P95Ms * 1.12);
        float X(double ms) => x + (float)(Math.Clamp(ms / max, 0, 1) * w);
        var track = new RectangleF(x, y, w, S(14));
        using (var path = Draw.Rounded(track, S(7)))
        using (var fill = new SolidBrush(Color.FromArgb(18, Color.White)))
            g.FillPath(fill, path);
        void Bar(double to, Color color)
        {
            using var path = Draw.Rounded(new RectangleF(x, y, Math.Max(S(14), X(to) - x), S(14)), S(7));
            using var fill = new SolidBrush(color);
            g.FillPath(fill, path);
        }
        Bar(h.P95Ms, Color.FromArgb(90, h.P95Ms <= LabVerdict.FrameMs ? LabCharts.Estimated : Palette.Warning));
        Bar(h.P50Ms, LabCharts.Estimated);
        float frame = X(LabVerdict.FrameMs);
        using (var pen = new Pen(Palette.Text, 2f)) g.DrawLine(pen, frame, y - S(5), frame, y + S(19));
        string label = string.Format(T("1 fotogramma a 60 Hz: {0} ms", "1 frame at 60 Hz: {0} ms", "60 Hz 下 1 帧：{0} ms", "60 Hz 下 1 影格：{0} ms", "60 Hz の 1 フレーム：{0} ms"), One(LabVerdict.FrameMs));
        int lw = Draw.Measure(label, _smallFont).Width;
        LabCharts.Text(g, label, _smallFont, new Rectangle((int)Math.Clamp(frame - lw / 2f, x, x + w - lw), y + S(24), lw + S(4), S(18)), Palette.Muted);
    }

    private static string One(double v) => v.ToString("0.0", CultureInfo.CurrentCulture);

    private void PaintSplit(Graphics g, Rectangle r, LabSummary s)
    {
        Draw.Well(g, r, S(14));
        int x = r.X + S(16), w = r.Width - S(32), y = r.Y + S(12);
        LabCharts.Text(g, T("DOVE VA IL TEMPO", "WHERE THE TIME GOES", "时间花在哪里", "時間花在哪裡", "時間の内訳"), _captionFont, new Rectangle(x, y, w, S(18)), Palette.AccentLight);
        y += S(26);
        var (phone, way, pc) = LabReport.Split(s);
        (string Label, double? Value)[] parts =
        [
            (T("Telefono", "Phone", "手机", "手機", "スマホ"), phone),
            (LabTexts.LinkLabel(s.Link), way),
            (T("Computer", "Computer", "电脑", "電腦", "PC"), pc),
        ];
        if (s.Link == LabLinks.Bluetooth) parts = parts[..2]; // no companion on that way
        double max = Math.Max(0.1, parts.Max(p => p.Value ?? 0));
        foreach (var (label, value) in parts)
        {
            LabCharts.Text(g, label, _bodyFont, new Rectangle(x, y, w - S(70), S(18)), Palette.Text);
            LabCharts.Text(g, value is { } v ? v < 0.05 ? "< 0.1 ms" : $"{One(v)} ms" : "—", _strongFont, new Rectangle(x, y, w, S(18)), Palette.Text, TextFormatFlags.Right);
            using (var path = Draw.Rounded(new RectangleF(x, y + S(21), w, S(7)), S(3.5f)))
            using (var fill = new SolidBrush(Color.FromArgb(18, Color.White)))
                g.FillPath(fill, path);
            if (value is > 0)
            {
                using var path = Draw.Rounded(new RectangleF(x, y + S(21), Math.Max(S(7), (float)(w * value.Value / max)), S(7)), S(3.5f));
                using var fill = new SolidBrush(Palette.AccentLight);
                g.FillPath(fill, path);
            }
            y += S(42);
        }
    }

    private void PaintTestCard(Graphics g, Rectangle r, string test, LabRunEntry? run)
    {
        var level = run is null ? LabLevel.None : LevelOf(run);
        bool ran = run is not null;
        using (var path = Draw.Rounded(r, S(12)))
        using (var fill = new SolidBrush(level is LabLevel.Bad or LabLevel.Warn ? Color.FromArgb(34, LevelColor(level)) : Color.FromArgb(ran ? 18 : 7, Color.White)))
            g.FillPath(fill, path);
        int x = r.X + S(14), w = r.Width - S(28), y = r.Y + (r.Height - S(40)) / 2;
        LabCharts.Text(g, LabTexts.Label(test), _cardTitleFont, new Rectangle(x, y, w - S(20), S(20)), ran ? Palette.Text : Palette.Faint, TextFormatFlags.EndEllipsis);
        if (ran) Mark(g, new RectangleF(r.Right - S(30), y + S(2), S(16), S(16)), level);
        string text = !ran ? T("non provato", "not tested", "未测试", "未測試", "未テスト")
            : run!.Status != "ok" ? ProblemText(run)
            : Summary(run) is { } s && LabReport.MainCheck(s) is { } check ? $"{LabTexts.CheckName(check.Key)}: {LabTexts.CheckValue(check)}"
            : LabReport.Timed(run) ? $"{LabTexts.CheckName("p50")}: {One(run.Headline!.P50Ms)} ms" : "—";
        LabCharts.Text(g, text, _smallFont, new Rectangle(x, y + S(22), w, S(18)), !ran ? Palette.Faint : level is LabLevel.Bad or LabLevel.Warn ? LevelColor(level) : Palette.Muted, TextFormatFlags.EndEllipsis);
        if (_narrow && test == _test)
        {
            using var path = Draw.Rounded(new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), S(12));
            using var pen = new Pen(Palette.Accent, 2f);
            g.DrawPath(pen, path);
        }
        // Without the list on the left, a card also chooses the test of the second button.
        _hits.Add(new Hit(r, () =>
        {
            if (!Busy) _test = test;
            ApplyTestParams();
            if (ran) { _run = run; _chartStage = null; SetView(View.Details); }
            else { UpdateButtons(); Invalidate(); }
        }, true));
    }

    // ------------------------------------------------------------------ while it runs

    private int PaintRunning(Graphics g, int y)
    {
        var c = _content;
        var p = _engine.Progress;
        int at = Math.Min(_queueAt, _queue.Count - 1);
        var now = _queue[at];
        double total = LabReport.Seconds(_queue), before = LabReport.Seconds(_queue.Take(_queueAt));
        // The phase between two tests still shows the one that ended.
        double inside = _engine.Running && _queueAt < _queue.Count ? p.Fraction * (LabEngine.EstimateSeconds(now) + 3) : 0;
        double done = Math.Clamp((before + inside) / total, 0, 1);

        LabCharts.Text(g, LabTexts.Label(now.Test), _titleFont, new Rectangle(c.X, y, c.Width, S(30)), Palette.Text, TextFormatFlags.EndEllipsis);
        if (_queue.Count > 1)
            LabCharts.Text(g, string.Format(T("Test {0} di {1}", "Test {0} of {1}", "测试 {0} / {1}", "測試 {0} / {1}", "テスト {0} / {1}"), at + 1, _queue.Count), _bodyFont, new Rectangle(c.X, y + S(6), c.Width, S(20)), Palette.Muted, TextFormatFlags.Right);
        y += S(34);
        LabCharts.Text(g, TestDescription(now.Test), _bodyFont, new Rectangle(c.X, y, c.Width, S(20)), Palette.Muted, TextFormatFlags.EndEllipsis);
        y += S(34);

        var track = new Rectangle(c.X, y, c.Width, S(12));
        using (var path = Draw.Rounded(track, S(6)))
        using (var fill = new SolidBrush(Color.FromArgb(22, Color.White)))
            g.FillPath(fill, path);
        var bar = new RectangleF(track.X, track.Y, Math.Max(track.Height, (float)(track.Width * done)), track.Height);
        using (var path = Draw.Rounded(bar, S(6)))
        using (var brush = new LinearGradientBrush(new RectangleF(bar.X - 1, bar.Y, bar.Width + 2, bar.Height), Palette.PrimaryTop, Palette.GlowTeal, 0f))
            g.FillPath(brush, path);
        y += S(22);
        LabCharts.Text(g, PhaseText(p.Phase), _bodyFont, new Rectangle(c.X, y, c.Width, S(20)), Palette.Text);
        LabCharts.Text(g, string.Format(T("mancano {0}", "{0} left", "剩余 {0}", "剩餘 {0}", "残り {0}"), Duration(total * (1 - done))), _bodyFont, new Rectangle(c.X, y, c.Width, S(20)), Palette.Muted, TextFormatFlags.Right);
        y += S(20);
        if (p.Recv > 0)
            LabCharts.Text(g, string.Format(T("{0} comandi ricevuti", "{0} inputs received", "已收到 {0} 个输入", "已收到 {0} 個輸入", "{0} 件の入力を受信"), p.Recv.ToString("N0", CultureInfo.CurrentCulture)), _smallFont, new Rectangle(c.X, y, c.Width, S(18)), Palette.Faint);
        y += S(38);
        if (_queue.Count == 1) return y;

        int cols = 3, gap = S(8), w = (c.Width - (cols - 1) * gap) / cols, h = S(54);
        for (int i = 0; i < _queue.Count; i++)
        {
            var test = _queue[i].Test;
            var r = new Rectangle(c.X + i % cols * (w + gap), y + i / cols * (h + gap), w, h);
            bool current = i == _queueAt;
            var level = _queueLevels.GetValueOrDefault(test);
            using (var path = Draw.Rounded(r, S(12)))
            using (var fill = new SolidBrush(current ? Color.FromArgb(90, Palette.Accent) : Color.FromArgb(i < _queueAt ? 20 : 8, Color.White)))
                g.FillPath(fill, path);
            LabCharts.Text(g, LabTexts.Label(test), current ? _strongFont : _bodyFont, new Rectangle(r.X + S(14), r.Y, r.Width - S(50), r.Height), i <= _queueAt ? Palette.Text : Palette.Faint, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (i < _queueAt) Mark(g, new RectangleF(r.Right - S(32), r.Y + (r.Height - S(16)) / 2f, S(16), S(16)), level);
        }
        return y + (_queue.Count + cols - 1) / cols * (h + gap);
    }
}
