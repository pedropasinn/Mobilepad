using System.Drawing;
using System.Globalization;
using Mobilepad.Companion.Lab;

namespace Mobilepad.Companion.Gui;

/// <summary>Details tab: one run with every chart, stage and count (labs/SPEC.md §3).</summary>
internal sealed partial class LabWindow
{
    private int PaintDetails(Graphics g, int y)
    {
        var c = _content;
        if (_run is null || _group is null) return PaintEmpty(g, y);

        // Which test of the group is shown.
        int cx0 = c.X;
        foreach (var run in _group.Runs)
        {
            var label = LabTexts.Label(run.Test);
            int w = Draw.Measure(label, _pillFont).Width + S(28);
            if (cx0 > c.X && cx0 + w > c.Right) { cx0 = c.X; y += S(30) + S(6); }
            var target = run;
            Chip(g, new Rectangle(cx0, y, w, S(30)), label, run.Id == _run.Id, true, () => { _run = target; if (!Busy) _test = target.Test; _chartStage = null; _scroll = 0; ApplyTestParams(); UpdateButtons(); Invalidate(); });
            _hits[^1] = _hits[^1] with { InContent = true };
            cx0 += w + S(6);
        }
        y += S(30) + S(14);

        if (Summary(_run) is not { } s)
        {
            LabCharts.Text(g, ProblemText(_run), _bodyFont, new Rectangle(c.X, y, c.Width, S(24)), Palette.Warning, TextFormatFlags.EndEllipsis);
            return y + S(30);
        }
        int smallH = Draw.Measure("X", _smallFont).Height;

        // Title lines.
        var e = _run;
        var info = new List<string>();
        {
            if (e.AppVersion.Length > 0) info.Add($"app {e.AppVersion}" + (e.AppCommit.Length > 0 ? $" ({e.AppCommit})" : ""));
            if (e.Device.Length > 0) info.Add(e.Device);
            if (e.Status.Length > 0 && e.Status != "ok") info.Add(e.Status);
        }
        info.Add(s.Sync.Available ? $"sync ±{LabCharts.Ms(s.Sync.UncertaintyMs)} ms (RTT min {LabCharts.Ms(s.Sync.RttMinMs)}, drift {LabCharts.Ms(s.Sync.DriftMs)} ms)" : "no sync");
        if (s.Rates.ObserverPollHz > 0) info.Add($"observer {s.Rates.ObserverPollHz / 1000:0.#} kHz");
        LabCharts.Text(g, string.Join("  ·  ", info), _smallFont, new Rectangle(c.X, y, c.Width, smallH), Palette.Muted, TextFormatFlags.EndEllipsis);
        y += smallH + S(6);
        foreach (var note in s.Notes)
        {
            LabCharts.Text(g, "• " + note, _smallFont, new Rectangle(c.X, y, c.Width, smallH), Palette.Warning, TextFormatFlags.EndEllipsis);
            y += smallH + S(2);
        }
        y += S(10);

        // Stage chips (choose what the histogram and CDF show).
        if (s.Stages.Count > 0)
        {
            var stage = s.Stage(_chartStage ?? "") ?? s.Stage(s.Headline.Stage) ?? s.Stages[0];
            int cx = c.X;
            foreach (var st in s.Stages)
            {
                var label = LabTexts.StageName(st.Name);
                int w = Draw.Measure(label, _bodyFont).Width + S(28);
                if (cx > c.X && cx + w > c.Right) { cx = c.X; y += S(28) + S(6); }
                var r = new Rectangle(cx, y, w, S(28));
                var name = st.Name;
                Chip(g, r, label, st.Name == stage.Name, true, () => { _chartStage = name; Invalidate(); }, _bodyFont);
                _hits[^1] = _hits[^1] with { InContent = true };
                cx += w + S(6);
            }
            y += S(28) + S(12);

            int chartGap = S(12);
            int chartW = (c.Width - chartGap) / 2, chartH = S(210);
            string tag = stage.Kind == "estimated" ? $" · ±{LabCharts.Ms(stage.UncertaintyMs)} ms" : "";
            LabCharts.Histogram(g, new Rectangle(c.X, y, chartW, chartH), $"{T("ISTOGRAMMA", "HISTOGRAM", "直方图", "直方圖", "ヒストグラム")} · {LabTexts.StageName(stage.Name)}{tag}", stage, _captionFont, _smallFont, _scale);
            LabCharts.Cdf(g, new Rectangle(c.X + chartW + chartGap, y, chartW, chartH), $"CDF · {LabTexts.StageName(stage.Name)}{tag}", stage, _captionFont, _smallFont, _scale);
            y += chartH + chartGap;
            var seriesKind = s.Stage(s.Series.Stage)?.Kind ?? "measured";
            LabCharts.Series(g, new Rectangle(c.X, y, chartW, chartH), $"{T("NEL TEMPO", "OVER TIME", "随时间", "隨時間", "時系列")} · {LabTexts.StageName(s.Series.Stage)}", s.Series, seriesKind, _captionFont, _smallFont, _scale);
            LabCharts.StageBars(g, new Rectangle(c.X + chartW + chartGap, y, chartW, chartH), T("PER FASE · P50, P95, P99", "PER STAGE · P50, P95, P99", "各阶段 · P50、P95、P99", "各階段 · P50、P95、P99", "段階別 · P50・P95・P99"), s.Stages, _captionFont, _smallFont, _scale);
            y += chartH + S(18);

            y = PaintStageTable(g, s, y);
        }
        y = PaintOtherMetrics(g, s, y + S(14));
        return y + S(10);
    }

    /// <summary>Small "measured"/"estimated" tag.</summary>
    private void DrawTag(Graphics g, Point at, string kind, bool alignRight = false)
    {
        var text = kind == "estimated" ? T("stimato", "estimated", "估计", "估計", "推定") : T("misurato", "measured", "测量", "量測", "実測");
        var size = Draw.Measure(text, _smallFont);
        var r = new Rectangle(alignRight ? at.X - size.Width - S(14) : at.X, at.Y, size.Width + S(14), size.Height + S(4));
        var color = LabCharts.KindColor(kind);
        using (var path = Draw.Rounded(r, r.Height / 2f))
        using (var fill = new SolidBrush(Color.FromArgb(36, color)))
            g.FillPath(fill, path);
        LabCharts.Text(g, text, _smallFont, r, color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    private int PaintStageTable(Graphics g, LabSummary s, int y)
    {
        var c = _content;
        string[] head = ["", "", "n", "P50", "P90", "P95", "P99", T("media", "mean", "均值", "平均", "平均"), "σ", "min", "max", T("IC 95% mediana", "median 95% CI", "中位数 95% CI", "中位數 95% CI", "中央値 95% CI")];
        float[] weights = [2.1f, 1.2f, 0.7f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 0.8f, 1.6f];
        if (c.Width < S(640)) (weights[4], weights[7], weights[8], weights[9], weights[11]) = (0, 0, 0, 0, 0);
        float total = weights.Sum();
        var xs = new int[weights.Length + 1];
        xs[0] = c.X + S(12);
        for (int i = 0; i < weights.Length; i++) xs[i + 1] = xs[i] + (int)((c.Width - S(24)) * weights[i] / total);
        int rowH = S(30);
        Draw.Well(g, new Rectangle(c.X, y, c.Width, rowH * (s.Stages.Count + 1) + S(8)), S(12));
        y += S(4);
        for (int i = 0; i < head.Length; i++)
            if (weights[i] > 0)
            LabCharts.Text(g, head[i], _captionFont, new Rectangle(xs[i], y, xs[i + 1] - xs[i] - S(6), rowH), Palette.Faint,
                TextFormatFlags.VerticalCenter | (i >= 2 ? TextFormatFlags.Right : 0));
        y += rowH;
        foreach (var st in s.Stages)
        {
            string ci = st.MedianCi95Ms.Length == 2 ? $"{LabCharts.Ms(st.MedianCi95Ms[0])} – {LabCharts.Ms(st.MedianCi95Ms[1])}" : "—";
            string[] cells = ["", "", st.N.ToString("N0", CultureInfo.CurrentCulture), LabCharts.Ms(st.P50Ms), LabCharts.Ms(st.P90Ms), LabCharts.Ms(st.P95Ms),
                LabCharts.Ms(st.P99Ms), LabCharts.Ms(st.MeanMs), LabCharts.Ms(st.StdevMs), LabCharts.Ms(st.MinMs), LabCharts.Ms(st.MaxMs), ci];
            LabCharts.Text(g, LabTexts.StageName(st.Name), _strongFont, new Rectangle(xs[0], y, xs[1] - xs[0], rowH), Palette.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            DrawTag(g, new Point(xs[1], y + (rowH - Draw.Measure("X", _smallFont).Height - S(4)) / 2), st.Kind);
            for (int i = 2; i < cells.Length; i++)
                if (weights[i] > 0)
                LabCharts.Text(g, cells[i], _monoFont, new Rectangle(xs[i], y, xs[i + 1] - xs[i] - S(6), rowH), i == 3 ? Palette.Text : Palette.Muted,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            y += rowH;
        }
        var estimated = s.Stages.FirstOrDefault(x => x.Kind == "estimated");
        y += S(10);
        if (estimated is not null)
        {
            LabCharts.Text(g, T($"Le fasi stimate attraversano telefono→PC: incertezza ±{LabCharts.Ms(estimated.UncertaintyMs)} ms (RTT min/2 + deriva). Tutti i valori in ms.",
                    $"Estimated stages cross phone→PC: uncertainty ±{LabCharts.Ms(estimated.UncertaintyMs)} ms (min RTT/2 + drift). All values in ms.",
                    $"估计阶段跨越手机→电脑：不确定度 ±{LabCharts.Ms(estimated.UncertaintyMs)} ms（最小 RTT/2 + 漂移）。单位均为 ms。",
                    $"估計階段跨越手機→電腦：不確定度 ±{LabCharts.Ms(estimated.UncertaintyMs)} ms（最小 RTT/2 + 漂移）。單位皆為 ms。",
                    $"推定の段階はスマホ→PC をまたぐ：不確かさ ±{LabCharts.Ms(estimated.UncertaintyMs)} ms（最小 RTT/2 + ドリフト）。単位はすべて ms。"),
                _smallFont, new Rectangle(c.X, y, c.Width, S(18)), Palette.Faint, TextFormatFlags.EndEllipsis);
            y += S(18);
        }
        return y;
    }

    private int PaintOtherMetrics(Graphics g, LabSummary s, int y)
    {
        var c = _content;
        var items = new List<(string Key, string Value, bool Warn)>();
        var l = s.Loss;
        items.Add((T("Passi comandati", "Steps commanded", "指令步数", "指令步數", "指令ステップ"), l.Expected.ToString("N0"), false));
        items.Add(("send / recv / submit / obs", $"{l.Sent:N0} / {l.Received:N0} / {l.Submitted:N0} / {(l.ObserverRan ? l.Observed.ToString("N0") : "—")}", false));
        if (l.Merged > 0) items.Add((T("Uniti prima di partire", "Merged before leaving", "发送前合并", "傳送前合併", "送信前に統合"), l.Merged.ToString("N0"), false));
        items.Add((T("Persi nel collegamento", "Lost on the link", "连接中丢失", "連線中遺失", "接続中の欠落"), $"{l.LostOnLink + l.LostAtPad:N0} ({l.LostPct:0.##}%)", l.LostOnLink + l.LostAtPad > 0));
        if (l.KeepAlives > 0) items.Add((T("Ripetuti per tenere vivo il collegamento", "Repeated to keep alive", "保活重复", "保活重複", "維持のための再送"), l.KeepAlives.ToString("N0"), false));
        if (s.Taps is { } taps)
        {
            items.Add((T("Tocchi visti", "Presses seen", "识别的按键", "辨識的按鍵", "認識した押下"), $"{taps.Seen:N0} / {taps.Total:N0}", taps.Seen < taps.Total));
            items.Add((T("Tocco più breve visto", "Shortest press seen", "识别的最短按键", "辨識的最短按鍵", "認識した最短の押下"), $"{LabCharts.Ms(taps.ShortestSeenMs)} ms", false));
        }
        items.Add((T("Duplicati (send / recv)", "Duplicates (send / recv)", "重复 (send / recv)", "重複 (send / recv)", "重複 (send / recv)"), $"{l.DuplicatesSend} / {l.DuplicatesRecv}", l.DuplicatesRecv > 0));
        items.Add((T("Fuori ordine", "Out of order", "乱序", "亂序", "順序違い"), l.OutOfOrder.ToString("N0"), l.OutOfOrder > 0));
        items.Add((T("Senza marca (recv / obs)", "Unmarked (recv / obs)", "无标记 (recv / obs)", "無標記 (recv / obs)", "マークなし (recv / obs)"), $"{l.UnmarkedRecv} / {l.UnmarkedObs}", false));
        items.Add((T("Bloccati alla fine", "Stuck at the end", "结束时卡住", "結束時卡住", "終了時の押しっぱなし"),
            (l.Stuck ? T("sì", "yes", "是", "是", "はい") : T("no", "no", "否", "否", "いいえ")) + $" (submit {Dash(l.FinalSubmitButtons)}, obs {Dash(l.FinalObsButtons)})", l.Stuck));
        var r = s.Rates;
        items.Add((T("Frequenza send / recv", "Rate send / recv", "频率 send / recv", "頻率 send / recv", "レート send / recv"), $"{r.SendHz:0.#} / {r.RecvHz:0.#} Hz", false));
        items.Add((T("Frequenza submit / obs", "Rate submit / obs", "频率 submit / obs", "頻率 submit / obs", "レート submit / obs"), $"{r.SubmitHz:0.#} / {r.ObsHz:0.#} Hz", false));
        items.Add((T("Polling osservatore", "Observer polling", "观察器轮询", "觀察器輪詢", "オブザーバーのポーリング"), r.ObserverPollHz > 0 ? $"{r.ObserverPollHz:N0} Hz" : "—", false));
        var i = s.Integrity;
        if (i.ComparedRecv > 0)
            items.Add((T("Integri a recv", "Intact at recv", "recv 完整", "recv 完整", "recv で完全"), $"{i.IntactRecv:N0} / {i.ComparedRecv:N0} ({i.IntactRecvPct:0.##}%)" + Mismatch(i.MismatchRecv), i.IntactRecv < i.ComparedRecv));
        if (i.ComparedObs > 0)
            items.Add((T("Integri a obs", "Intact at obs", "obs 完整", "obs 完整", "obs で完全"), $"{i.IntactObs:N0} / {i.ComparedObs:N0} ({i.IntactObsPct:0.##}%)" + Mismatch(i.MismatchObs), i.IntactObs < i.ComparedObs));
        foreach (var a in s.Axes)
        {
            var text = $"{T("passo", "step", "步长", "步長", "刻み")} {a.ResolutionObserved}, {a.DistinctValues:N0} {T("valori", "values", "个值", "個值", "値")}";
            if (a.Compared > 0) text += $", |err| {a.MeanAbsError:0.#} (P95 {a.P95AbsError:0.#}, max {a.MaxAbsError:0})";
            items.Add(($"{T("Asse", "Axis", "轴", "軸", "軸")} {a.Axis}", text, a.ResolutionObserved > 1));
        }
        if (s.Reconnect is { } rc)
        {
            var times = rc.PhoneDownToUpMs.Count > 0 ? rc.PhoneDownToUpMs : rc.LinkDownToUpMs.Count > 0 ? rc.LinkDownToUpMs : rc.ObsGoneToBackMs;
            items.Add((T("Riconnessione (media / max)", "Reconnect (mean / max)", "重连（平均 / 最大）", "重新連線（平均 / 最大）", "再接続（平均 / 最大）"),
                times.Count > 0 ? $"{LabCharts.Ms(rc.MeanMs)} / {LabCharts.Ms(rc.MaxMs)} ms ({times.Count})" : "—", false));
            if (rc.Cycles > 0)
                items.Add((T("Cicli riconnessi", "Cycles reconnected", "已重连的循环", "已重新連線的循環", "再接続したサイクル"), $"{rc.Reconnected} / {rc.Cycles}", rc.Reconnected < rc.Cycles));
            if (rc.ReleaseMs.Count > 0)
                items.Add((T("Rilasciato dopo", "Released after", "松开用时", "放開用時", "離れるまで"), $"{LabCharts.Ms(rc.ReleaseMs.Average())} / {LabCharts.Ms(rc.ReleaseMs.Max())} ms", false));
            items.Add((T("Rilasciato dopo la caduta", "Released after the drop", "断开后已释放", "中斷後已放開", "切断後に解放"),
                $"obs {rc.ReleasedAfterDrop} / {rc.Drops}" + (rc.Cycles > 0 ? $", app {rc.ReleasedAfterReconnectPhone} / {rc.Cycles}" : ""), rc.ReleasedAfterDrop < rc.Drops));
        }

        int cols = c.Width > S(760) ? 2 : 1;
        int colW = (c.Width - (cols - 1) * S(16)) / cols;
        int rowH = Draw.Measure("X", _bodyFont).Height + S(10);
        int rows = (items.Count + cols - 1) / cols;
        LabCharts.Text(g, T("ALTRE MISURE", "OTHER MEASUREMENTS", "其他测量", "其他量測", "その他の計測"), _captionFont, new Rectangle(c.X, y, c.Width, S(18)), Palette.AccentLight);
        LabCharts.Text(g, T("tutte misurate", "all measured", "均为测量值", "皆為量測值", "すべて実測"), _smallFont, new Rectangle(c.X, y, c.Width, S(18)), Palette.Faint, TextFormatFlags.Right);
        y += S(24);
        for (int k = 0; k < items.Count; k++)
        {
            int col = k / rows, row = k % rows;
            var rect = new Rectangle(c.X + col * (colW + S(16)), y + row * rowH, colW, rowH);
            using (var line = new Pen(Color.FromArgb(18, Color.White)))
                g.DrawLine(line, rect.X, rect.Bottom - 1, rect.Right, rect.Bottom - 1);
            int keyW = colW * 42 / 100;
            LabCharts.Text(g, items[k].Key, _bodyFont, new Rectangle(rect.X, rect.Y, keyW, rect.Height), Palette.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            LabCharts.Text(g, items[k].Value, _bodyFont, new Rectangle(rect.X + keyW, rect.Y, colW - keyW, rect.Height), items[k].Warn ? Palette.Warning : Palette.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
        }
        return y + rows * rowH;
    }

    private static string Dash(string s) => s.Length == 0 ? "—" : s;

    private static string Mismatch(Dictionary<string, int> m) =>
        m.Count == 0 ? "" : " · " + string.Join(", ", m.OrderByDescending(kv => kv.Value).Take(3).Select(kv => $"{kv.Key} {kv.Value}"));
}
