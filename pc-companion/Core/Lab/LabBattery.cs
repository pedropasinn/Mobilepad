namespace Mobilepad.Companion.Lab;

/// <summary>Every test of the Lab on one link, in sequence, short enough to be run after each change (about two minutes).</summary>
public static class LabBattery
{
    public static IEnumerable<LabRequest> Requests(string link, string id) =>
        LabTests.All.Where(t => LabTests.Fits(t, link)).Select(test => new LabRequest
        {
            Test = test,
            Link = link,
            Battery = id,
            Count = test switch
            {
                LabTests.Latency => 80,
                LabTests.Tap => 120,
                LabTests.Idle => 8,
                LabTests.Multi => 200,
                LabTests.Reliability => 5000,
                LabTests.Reconnect or LabTests.Drop => 3,
                _ => null,
            },
            Seconds = test == LabTests.Throughput ? 5 : null,
            // Reading the phone's battery goes over the very cable being measured.
            PhoneResources = false,
        });

    public static string NewId(string link) => $"{DateTime.Now:yyyyMMdd-HHmmss}-{link}";

    /// <summary>Runs them all; a test that fails does not stop the others, <paramref name="stop"/> does.</summary>
    public static async Task RunAsync(LabEngine engine, string link, IEnumerable<LabRequest> requests, Action<LabRequest, LabRunResult> done, CancellationToken stop)
    {
        foreach (var request in requests)
        {
            if (stop.IsCancellationRequested) return;
            var result = await engine.RunAsync(request, stop);
            done(request, result);
            // The app writes its files and shows its message; the link may still be coming back.
            await Task.Delay(1500, CancellationToken.None);
        }
    }
}
