using System.Globalization;

namespace Mobilepad.Companion.Lab;

/// <summary>The Lab battery without a window: <c>--battery usb|wifi|bt [test[:count] …]</c>. Exit code 0 when every check held.</summary>
public static class BatteryCommand
{
    public static async Task<int> RunAsync(CompanionServer server, AdbBridge adb, string[] args)
    {
        int at = Array.IndexOf(args, "--battery");
        string link = at + 1 < args.Length ? args[at + 1] : "";
        if (!LabLinks.All.Contains(link))
        {
            Console.Error.WriteLine("--battery usb|wifi|bt [test[:count] …]   " + string.Join(' ', LabTests.All));
            return 2;
        }
        var engine = new LabEngine(new LabHost
        {
            AdbPath = adb.AdbPath,
            CompanionVersion = typeof(BatteryCommand).Assembly.GetName().Version?.ToString(3) ?? "",
            CreateObserver = LinuxLab.CreateObserver,
            CheckLink = l => LinuxLab.CheckLink(server, l),
        });
        // The phone finds this companion by itself: up to 30 s, then a moment to settle.
        string? problem = null;
        for (int i = 0; i < 60 && (problem = LinuxLab.CheckLink(server, link)) is not null; i++) await Task.Delay(500);
        if (problem is not null)
        {
            Console.Error.WriteLine(problem);
            return 2;
        }
        await Task.Delay(1500);

        var requests = LabBattery.Requests(link, LabBattery.NewId(link)).ToList();
        var asked = args.Skip(at + 2).TakeWhile(a => !a.StartsWith("--")).Select(a => a.Split(':')).ToList();
        if (asked.Count > 0) requests = requests.Where(r => asked.Any(a => a[0] == r.Test)).ToList();
        foreach (var a in asked.Where(a => a.Length > 1))
            if (requests.FirstOrDefault(r => r.Test == a[0]) is { } r && int.TryParse(a[1], out var n))
            {
                if (r.Test == LabTests.Throughput) r.Seconds = n;
                else r.Count = n;
            }

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        int bad = 0;
        await LabBattery.RunAsync(engine, link, requests, (request, result) =>
        {
            var checks = result.Summary?.Checks ?? [];
            bool ok = result.Status == "ok" && checks.Count > 0 && checks.All(c => c.Ok);
            if (!ok) bad++;
            var h = result.Summary?.Headline;
            string N(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
            Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {link,-4} {request.Test,-11} " +
                (h is { N: > 0 } ? $"P50 {N(h.P50Ms),5}  P95 {N(h.P95Ms),5}  P99 {N(h.P99Ms),5}  ±{N(h.UncertaintyMs)} ms   " : "") +
                string.Join("  ", checks.Select(c => $"{(c.Ok ? "" : "!!")}{c.Key} {c.Value.ToString("0.##", CultureInfo.InvariantCulture)}{(c.AtLeast ? "≥" : "≤")}{c.Limit.ToString("0.##", CultureInfo.InvariantCulture)}")) +
                (result.Error is { Length: > 0 } e ? $"  {result.Status}: {e}" : ""));
        }, stop.Token);
        return bad == 0 ? 0 : 1;
    }
}
