namespace Mobilepad.Companion.Lab;

/// <summary>
/// What a run must reach to be called good to play with. The ruler is the picture of the game: at 60 Hz
/// a frame lasts 16.7 ms, so an input that is late by less than one is drawn in the same or the next
/// frame. Bluetooth sends one report every 12 ms or so, and gets two frames.
/// </summary>
public static class LabVerdict
{
    public const double FrameMs = 1000.0 / 60;

    public static List<LabCheck> Check(LabSummary s)
    {
        var checks = new List<LabCheck>();
        bool bt = s.Link == LabLinks.Bluetooth, wifi = s.Link == LabLinks.Wifi;
        double frame = Math.Round(FrameMs, 1);
        void Max(string key, double value, double limit, string unit = "") => checks.Add(new LabCheck(key, value, limit, unit));
        void Min(string key, double value, double limit, string unit = "") => checks.Add(new LabCheck(key, value, limit, unit, AtLeast: true));

        bool timed = s.Test is LabTests.Latency or LabTests.Tap or LabTests.Idle or LabTests.Multi or LabTests.Analog or LabTests.Reliability;
        if (timed)
        {
            // Without the game's side there is nothing to judge.
            bool endToEnd = s.Headline.Stage == LabAnalysis.PairName(Stages.Cmd, Stages.Obs);
            Max("p50", endToEnd ? s.Headline.P50Ms : 9999, Math.Round(bt ? frame : frame / 2, 1), "ms");
            Max("p95", endToEnd ? s.Headline.P95Ms : 9999, Math.Round(bt ? 2 * FrameMs : FrameMs, 1), "ms");
        }
        if (s.Taps is { } taps) Max("missed_presses", taps.Total == 0 ? 9999 : taps.Total - taps.Seen, 0);
        if (s.Test is LabTests.Multi or LabTests.Reliability or LabTests.Throughput or LabTests.Analog)
        {
            // UDP may lose a datagram and the next state repairs it; a cable may not.
            Max("lost", s.Loss.LostPct, wifi ? 1 : 0, "%");
            Max("out_of_order", s.Loss.OutOfOrder, 0);
        }
        if (s.Test is LabTests.Multi or LabTests.Reliability)
            Min("intact", s.Integrity.ComparedObs == 0 ? 0 : s.Integrity.IntactObsPct, 100, "%");
        if (s.Test is LabTests.Analog or LabTests.Throughput)
            Min("rate", s.Rates.ObsHz, bt ? 60 : 200, "Hz");
        if (s.Test is LabTests.Reconnect or LabTests.Drop)
        {
            var r = s.Reconnect ?? new ReconnectStats();
            Max("not_back", r.Cycles == 0 ? 9999 : r.Cycles - r.Reconnected, 0);
            Max("not_released", r.Drops == 0 ? 9999 : r.Drops - r.ReleasedAfterDrop, 0);
            if (r.ReleaseMs.Count > 0) Max("release_ms", r.ReleaseMs.Max(), s.Test == LabTests.Drop ? 1500 : 500, "ms");
            if (r.PhoneDownToUpMs.Count > 0) Max("back_ms", r.MaxMs, bt ? 5000 : 2000, "ms");
        }
        Max("stuck", s.Loss.Stuck ? 1 : 0, 0);
        return checks;
    }
}
