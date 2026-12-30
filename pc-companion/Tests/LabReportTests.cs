using Mobilepad.Companion.Lab;
using Xunit;

namespace Mobilepad.Companion.Tests;

public class LabReportTests
{
    private static LabRunEntry Run(string id, string test, string link = "usb", string battery = "", double p50 = 2, string status = "ok", bool? passed = true) => new()
    {
        Id = id, Test = test, Link = link, Battery = battery, Status = status, Passed = passed,
        Headline = new Headline { Stage = "cmd→obs", N = 10, P50Ms = p50, P95Ms = p50 * 2, UncertaintyMs = 0.2 },
    };

    private static LabSummary Summary(string test, double p50, params LabCheck[] checks) => new()
    {
        Test = test, Checks = [.. checks],
        Headline = new Headline { Stage = "cmd→obs", N = 10, P50Ms = p50, P95Ms = p50 * 2, UncertaintyMs = 0.2 },
    };

    private const string Dev = LabAdb.PackageDev, Release = LabAdb.PackageRelease;
    private static readonly HashSet<string> Both = [Dev, Release];

    [Fact]
    public void Tests_the_app_on_screen_when_both_are_installed()
    {
        string release = $"topResumedActivity=ActivityRecord{{1 u0 {Release}/.MainActivity t5}}";
        string dev = $"topResumedActivity=ActivityRecord{{1 u0 {Dev}/{Release}.MainActivity t5}}";
        Assert.Equal(Release, LabAdb.PickPackage(Both, release, ""));
        Assert.Equal(Dev, LabAdb.PickPackage(Both, dev, ""));
    }

    [Fact]
    public void Then_the_app_that_holds_a_connection_then_the_development_one()
    {
        string launcher = "ResumedActivity: ActivityRecord{1 u0 some.launcher/.Main t1}";
        Assert.Equal(Release, LabAdb.PickPackage(Both, launcher, $"* ServiceRecord{{2 u0 {Release}/.LinkService}}"));
        Assert.Equal(Dev, LabAdb.PickPackage(Both, launcher, ""));
        Assert.Equal(Release, LabAdb.PickPackage(new HashSet<string> { Release }, launcher, ""));
        Assert.Null(LabAdb.PickPackage(new HashSet<string>(), launcher, ""));
    }

    [Fact]
    public void A_full_test_is_one_line_and_the_newest_comes_first()
    {
        var groups = LabReport.Groups([Run("3", "latency"), Run("2", "tap", battery: "B"), Run("1", "latency", battery: "B", passed: false)]);
        Assert.Equal(2, groups.Count);
        Assert.Equal("3", groups[0].Id);
        Assert.Equal(["latency", "tap"], groups[1].Runs.Select(r => r.Test));
        Assert.Equal((1, 2), (groups[1].Passed, groups[1].Judged));
    }

    [Fact]
    public void Shows_the_newest_run_with_a_delay_not_a_failed_one()
    {
        var groups = LabReport.Groups([Run("3", "tap", status: "wrong_link"), Run("2", "latency"), Run("1", "latency"), Run("4", "latency", "wifi")]);
        Assert.Equal("2", LabReport.Latest(groups, "usb")!.Id);
        Assert.Equal("1", LabReport.Previous(groups, groups.First(g => g.Id == "2"))!.Id);
        Assert.Null(LabReport.Previous(groups, groups.First(g => g.Id == "4")));
        Assert.Null(LabReport.Latest(groups, "bt"));
    }

    [Fact]
    public void A_missed_press_is_a_problem_a_late_one_only_a_warning()
    {
        var run = Run("1", "tap");
        LabCheck late = new("p95", 20, 16.7, "ms"), missed = new("missed_presses", 1, 0, "");
        Assert.Equal(LabLevel.Warn, LabReport.Level(run, Summary("tap", 2, late)));
        Assert.Equal(LabLevel.Bad, LabReport.Level(run, Summary("tap", 2, late, missed)));
        Assert.Equal(LabLevel.Good, LabReport.Level(run, Summary("tap", 2, new LabCheck("p95", 9, 16.7, "ms"))));
        Assert.Equal(LabLevel.None, LabReport.Level(run, Summary("tap", 2)));
        Assert.Equal(LabLevel.Bad, LabReport.Level(Run("1", "tap", status: "timeout"), null));
        Assert.Equal(LabLevel.Bad, LabReport.Level([LabLevel.Good, LabLevel.Bad, LabLevel.Warn]));
    }

    [Fact]
    public void Differences_inside_the_margin_are_the_same()
    {
        Dictionary<string, LabSummary> One(double p50, double rate) => new() { ["analog"] = Summary("analog", p50, new LabCheck("rate", rate, 200, "Hz", AtLeast: true)) };
        var near = LabReport.Compare(One(2.0, 200), One(2.1, 200));
        Assert.All(near, r => Assert.True(r.Same));
        var far = LabReport.Compare(One(2, 200), One(5, 240));
        Assert.False(far.Single(r => r.Key == "p50").Better);
        Assert.True(far.Single(r => r.Key == "rate").Better);
        Assert.Empty(LabReport.Compare(One(2, 200), new Dictionary<string, LabSummary>()));
    }

    [Fact]
    public void The_time_is_split_between_phone_way_and_computer()
    {
        var s = Summary("latency", 3);
        s.Stages = [Stage("cmd→state", 0.2), Stage("state→send", 1), Stage("send→recv", 0.9)];
        var (phone, way, pc) = LabReport.Split(s);
        Assert.Equal(1.2, phone!.Value, 6);
        Assert.Equal(0.9, way);
        Assert.Null(pc);
        static StageStats Stage(string name, double p50) => new() { Name = name, N = 5, P50Ms = p50 };
    }

    [Fact]
    public void Bluetooth_time_is_the_rest_of_the_way()
    {
        var s = new LabSummary { Link = LabLinks.Bluetooth, Test = LabTests.Latency };
        s.Stages.Add(new() { Name = LabAnalysis.PairName(Stages.Cmd, Stages.State), N = 5, P50Ms = 0.4 });
        s.Stages.Add(new() { Name = LabAnalysis.PairName(Stages.State, Stages.Send), N = 5, P50Ms = 1.0 });
        s.Headline.N = 5;
        s.Headline.P50Ms = 6.7;
        var (phone, way, pc) = LabReport.Split(s);
        Assert.Equal(1.4, phone!.Value, 6);
        Assert.Equal(5.3, way!.Value, 6);
        Assert.Null(pc);
    }

    [Theory]
    [InlineData(false, 1, true, LabReady.NoAdb)]
    [InlineData(true, 0, true, LabReady.NoPhone)]
    [InlineData(true, 1, false, LabReady.NotConnected)]
    [InlineData(true, 1, true, LabReady.Ready)]
    public void Says_what_is_missing_before_the_run(bool adb, int phones, bool connected, LabReady expected) =>
        Assert.Equal(expected, LabReadiness.Of(adb, phones, connected));

    /// <summary>Portuguese is looked up by the English text: a changed text would silently fall back to English.</summary>
    [Fact]
    public void Every_text_of_the_Linux_Lab_has_its_Portuguese()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Gui", "Lab", "LabWindow.cs"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException();
        var files = Directory.GetFiles(Path.Combine(root, "Gui", "Lab"), "*.cs").Concat([Path.Combine(root, "Windows", "Lab", "LabWindow.Windows.cs"), Path.Combine(root, "Core", "Lab", "LabTexts.cs"), Path.Combine(root, "Linux", "Lab", "LinuxLab.cs")]);
        const string text = "\"((?:[^\"\\\\]|\\\\.)*)\"";
        var missing = files.SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), $@"\bT\(\s*{text},\s*{text},"))
            .Select(m => m.Groups[2].Value.Replace("\\\"", "\"")).Distinct().Where(en => LabPortuguese.Find(en) is null).ToList();
        Assert.True(missing.Count == 0, string.Join("\n", missing));
    }
}
