namespace Mobilepad.Companion.Lab;

public enum LabLevel { None, Good, Warn, Bad }

/// <summary>What was run together: a full test, or a single run. One line of the history.</summary>
public sealed record LabGroup(string Id, string Link, IReadOnlyList<LabRunEntry> Runs)
{
    public DateTime When => Runs[0].When;
    public int Passed => Runs.Count(r => r.Passed == true);
    /// <summary>Runs with a verdict; those made before 23/12/2026 have none.</summary>
    public int Judged => Runs.Count(r => r.Passed is not null);
    public LabRunEntry? Of(string test) => Runs.LastOrDefault(r => r.Test == test);

    /// <summary>The run whose delay speaks for the group: the latency test, or the first timed one.</summary>
    public LabRunEntry? Main =>
        Runs.LastOrDefault(r => r.Test == LabTests.Latency && LabReport.Timed(r)) ?? Runs.FirstOrDefault(LabReport.Timed);
}

/// <summary>One change between two runs, in the reader's terms.</summary>
public sealed record LabChange(string Test, string Key, double A, double B, string Unit, double Noise)
{
    public double Delta => B - A;
    /// <summary>Within what the measurement itself varies: nothing can be said about it.</summary>
    public bool Same => Math.Abs(Delta) <= Noise;
    public bool Better => !Same && (Key is "rate" or "intact" ? Delta > 0 : Delta < 0);
}

/// <summary>From the numbers of the runs to what the Lab's first screen says. No text and no drawing here.</summary>
public static class LabReport
{
    /// <summary>Delay from the command to the game was measured, and is a delay the player feels.</summary>
    public static bool Timed(LabRunEntry r) =>
        r.Status == "ok" && r.Headline is { N: > 0 } h && h.Stage == LabAnalysis.PairName(Stages.Cmd, Stages.Obs)
        && r.Test is LabTests.Latency or LabTests.Tap or LabTests.Idle or LabTests.Multi or LabTests.Analog or LabTests.Reliability;

    /// <summary>Newest first; inside a group, in the order they were run.</summary>
    public static List<LabGroup> Groups(IEnumerable<LabRunEntry> history) => history
        .GroupBy(r => r.Battery.Length > 0 ? r.Battery : r.Id)
        .Select(g => new LabGroup(g.Key, g.First().Link, g.OrderBy(r => r.Id, StringComparer.Ordinal).ToList()))
        .OrderByDescending(g => g.Runs[0].Id, StringComparer.Ordinal)
        .ToList();

    /// <summary>What to show for a link: the newest group that measured its delay, or else the newest one.</summary>
    public static LabGroup? Latest(IReadOnlyList<LabGroup> groups, string link)
    {
        var own = groups.Where(g => g.Link == link).ToList();
        return own.FirstOrDefault(g => g.Of(LabTests.Latency) is { } r && Timed(r)) ?? own.FirstOrDefault(g => g.Main is not null) ?? own.FirstOrDefault();
    }

    /// <summary>The group before <paramref name="group"/> on the same link that also measured the same test.</summary>
    public static LabRunEntry? Previous(IReadOnlyList<LabGroup> groups, LabGroup group) =>
        group.Main is not { } main ? null : groups
            .Where(g => g.Link == group.Link && string.CompareOrdinal(g.Runs[0].Id, group.Runs[0].Id) < 0)
            .SelectMany(g => g.Runs.Reverse())
            .FirstOrDefault(r => r.Test == main.Test && Timed(r));

    // A press the game never saw or a button left held spoils the match; a slower one is only slower.
    private static readonly HashSet<string> Serious = ["missed_presses", "not_back", "not_released", "stuck", "lost", "intact", "out_of_order"];

    public static LabLevel Level(LabRunEntry run, LabSummary? summary)
    {
        if (run.Status != "ok") return run.Status == "stopped" ? LabLevel.None : LabLevel.Bad;
        if (summary is not { Checks.Count: > 0 }) return LabLevel.None;
        var failed = summary.Checks.Where(c => !c.Ok).ToList();
        return failed.Count == 0 ? LabLevel.Good : failed.Any(c => Serious.Contains(c.Key)) ? LabLevel.Bad : LabLevel.Warn;
    }

    /// <summary>The worst of the runs; None when nothing was judged.</summary>
    public static LabLevel Level(IEnumerable<LabLevel> runs) => runs.DefaultIfEmpty(LabLevel.None).Max();

    /// <summary>The check that says most about a test, for its card; a failed one comes first.</summary>
    public static LabCheck? MainCheck(LabSummary s)
    {
        if (s.Checks.FirstOrDefault(c => !c.Ok) is { } failed) return failed;
        string key = s.Test switch
        {
            LabTests.Tap => "missed_presses",
            LabTests.Multi or LabTests.Reliability => "intact",
            LabTests.Analog or LabTests.Throughput => "rate",
            LabTests.Reconnect => "back_ms",
            LabTests.Drop => "release_ms",
            _ => "p50",
        };
        return s.Checks.FirstOrDefault(c => c.Key == key) ?? s.Checks.FirstOrDefault();
    }

    /// <summary>
    /// Median time inside the phone, on the way and inside the PC. The phone's part is the sum of its two
    /// stages' medians. Bluetooth has no companion in the middle: its way goes from the phone straight to
    /// the controller that Linux shows, and there is no part of the PC.
    /// </summary>
    public static (double? Phone, double? Way, double? Pc) Split(LabSummary s)
    {
        double? P50(string from, string to) => s.Stage(LabAnalysis.PairName(from, to)) is { N: > 0 } st ? st.P50Ms : null;
        double? phone = P50(Stages.Cmd, Stages.State) is { } a && P50(Stages.State, Stages.Send) is { } b ? a + b : null;
        double? pc = P50(Stages.Recv, Stages.Submit) is { } r
            ? Math.Max(r, 0) + Math.Max(0, (P50(Stages.SubmitStart, Stages.Obs) ?? 0) - (P50(Stages.SubmitStart, Stages.Submit) ?? 0)) : null;
        var way = P50(Stages.Send, Stages.Recv);
        if (way is null && s.Link == LabLinks.Bluetooth && phone is { } p && s.Headline.N > 0) way = Math.Max(0, s.Headline.P50Ms - p);
        return (phone, way, pc);
    }

    /// <summary>Typical delay and delay of the slowest 5 %, oldest first: how the link went from version to version.</summary>
    public static List<LabRunEntry> Trend(IEnumerable<LabRunEntry> history, string link) => history
        .Where(r => r.Link == link && r.Test == LabTests.Latency && Timed(r))
        .OrderBy(r => r.Id, StringComparer.Ordinal).ToList();

    /// <summary>The tests both groups have, measure by measure (B − A).</summary>
    public static List<LabChange> Compare(IReadOnlyDictionary<string, LabSummary> a, IReadOnlyDictionary<string, LabSummary> b)
    {
        var rows = new List<LabChange>();
        foreach (var test in LabTests.All)
        {
            if (!a.TryGetValue(test, out var sa) || !b.TryGetValue(test, out var sb)) continue;
            if (test is not (LabTests.Reconnect or LabTests.Drop or LabTests.Throughput) && sa.Headline.N > 0 && sb.Headline.N > 0 && sa.Headline.Stage == sb.Headline.Stage)
            {
                rows.Add(new LabChange(test, "p50", sa.Headline.P50Ms, sb.Headline.P50Ms, "ms", MedianNoise(sa, sb)));
                rows.Add(new LabChange(test, "p95", sa.Headline.P95Ms, sb.Headline.P95Ms, "ms", Math.Max(MedianNoise(sa, sb), TailNoise * Math.Max(sa.Headline.P95Ms, sb.Headline.P95Ms))));
            }
            foreach (var ca in sa.Checks.Where(c => c.Key is not ("p50" or "p95" or "stuck" or "out_of_order") && c.Value != 9999))
                if (sb.Checks.FirstOrDefault(c => c.Key == ca.Key) is { } cb && cb.Value != 9999)
                    rows.Add(new LabChange(test, ca.Key, ca.Value, cb.Value, ca.Unit, 1e-9));
        }
        return rows;
    }

    /// <summary>The slowest 5 % of a hundred presses are five of them: they move by themselves from run to run.</summary>
    public const double TailNoise = 0.2;

    /// <summary>How far two medians may be apart without meaning anything: the clocks' uncertainty, or their confidence intervals.</summary>
    public static double MedianNoise(LabSummary a, LabSummary b)
    {
        static double Half(LabSummary s) => s.Stage(s.Headline.Stage)?.MedianCi95Ms is { Length: 2 } ci ? (ci[1] - ci[0]) / 2 : 0;
        return Math.Max(Math.Max(a.Headline.UncertaintyMs, b.Headline.UncertaintyMs), Half(a) + Half(b));
    }

    /// <summary>Seconds a list of tests takes, with the clock sync and the pause around each.</summary>
    public static double Seconds(IEnumerable<LabRequest> requests) => requests.Sum(r => LabEngine.EstimateSeconds(r) + 3);
}

/// <summary>What still stands between the user and a run, checked while the Lab is open.</summary>
public enum LabReady { Ready, NoAdb, NoPhone, NotConnected }

public static class LabReadiness
{
    /// <summary>ADB is needed on every link: it sets the clocks and starts the test.</summary>
    public static LabReady Of(bool haveAdb, int phones, bool connected) =>
        !haveAdb ? LabReady.NoAdb : phones == 0 ? LabReady.NoPhone : connected ? LabReady.Ready : LabReady.NotConnected;
}
