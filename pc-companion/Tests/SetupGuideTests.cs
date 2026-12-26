using Mobilepad.Companion;
using Xunit;

namespace Mobilepad.Companion.Tests;

/// <summary>The setup guide shared by the Windows and the Linux window (tests run in English).</summary>
public class SetupGuideTests
{
    [Theory]
    [InlineData(GuideOs.Linux)]
    [InlineData(GuideOs.Windows)]
    public void EveryStepHasTextAndAUniqueId(GuideOs os)
    {
        var steps = SetupGuide.Steps(os);
        Assert.Equal(6, steps.Count);
        Assert.Equal(steps.Count, steps.Select(s => s.Id).Distinct().Count());
        Assert.All(steps, s =>
        {
            Assert.False(string.IsNullOrWhiteSpace(s.Title));
            Assert.False(string.IsNullOrWhiteSpace(s.Body));
        });
        // Install the app first, then the three links, the system requirement, the check.
        Assert.Equal(["app", "usb", "wifi", "bluetooth", os == GuideOs.Linux ? "uinput" : "vigembus", "test"], steps.Select(s => s.Id));
    }

    [Theory]
    [InlineData(GuideOs.Linux)]
    [InlineData(GuideOs.Windows)]
    public void SharedStepsSayTheSameFacts(GuideOs os)
    {
        var steps = SetupGuide.Steps(os).ToDictionary(s => s.Id);
        Assert.Equal("https://github.com/pedropasinn/Mobilepad/releases", steps["app"].Url);
        Assert.Contains("USB debugging", steps["usb"].Body);
        // On Linux the cable works without debugging; Windows still goes through ADB.
        Assert.Contains(os == GuideOs.Windows ? "adb reverse" : "USB debugging is not needed", steps["usb"].Body);
        // The ports come from the server's constants, so the guide cannot drift from the code.
        Assert.Contains($"TCP {CompanionServer.PreferredPort}", steps["wifi"].Body);
        Assert.Contains($"UDP {CompanionServer.DiscoveryPort}", steps["wifi"].Body);
        Assert.Contains("UDP 47802–47805", steps["wifi"].Body);
        Assert.Contains("Needs no companion", steps["bluetooth"].Body);
        Assert.Contains("Xbox 360", steps["test"].Body);
    }

    [Fact]
    public void LinuxExplainsUinputAndWindowsViGEmBus()
    {
        var linux = SetupGuide.Steps(GuideOs.Linux).Single(s => s.Id == "uinput");
        Assert.Contains("70-mobilepad-uinput.rules", linux.Body);
        Assert.NotNull(linux.Commands);
        Assert.Contains(linux.Commands!, c => c.Contains("70-mobilepad-uinput.rules") && c.Contains("/etc/udev/rules.d/"));
        Assert.Contains(linux.Commands!, c => c.Contains("usermod -aG input"));
        Assert.Contains("Microsoft X-Box 360 pad", SetupGuide.Steps(GuideOs.Linux).Single(s => s.Id == "test").Body);

        var windows = SetupGuide.Steps(GuideOs.Windows).Single(s => s.Id == "vigembus");
        Assert.Equal("https://github.com/nefarius/ViGEmBus/releases", windows.Url);
        Assert.Null(windows.Commands);
        Assert.DoesNotContain(SetupGuide.Steps(GuideOs.Windows), s => s.Body.Contains("uinput"));
        Assert.DoesNotContain(SetupGuide.Steps(GuideOs.Linux), s => s.Body.Contains("ViGEm"));
    }

    [Fact]
    public void PlainTextNumbersTheStepsAndKeepsLinksAndCommands()
    {
        var text = SetupGuide.PlainText(GuideOs.Linux);
        var steps = SetupGuide.Steps(GuideOs.Linux);
        for (int i = 0; i < steps.Count; i++) Assert.Contains($"{i + 1}. {steps[i].Title}", text);
        Assert.Contains(SetupGuide.ReleasesUrl, text);
        Assert.All(SetupGuide.UinputCommands, c => Assert.Contains(c, text));
        Assert.Contains("--guide", SetupGuide.TerminalHint("mobilepad-companion"));
        Assert.Contains(SetupGuide.ReadmeUrl, SetupGuide.TerminalHint("mobilepad-companion"));
    }

    [Fact]
    public void FirstRunEndsOnceTheGuideWasSeen()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mobilepad-guide-" + Guid.NewGuid().ToString("N"), "config");
        try
        {
            Assert.True(SetupGuide.IsFirstRun(dir));
            SetupGuide.MarkSeen(dir); // creates the folder
            Assert.False(SetupGuide.IsFirstRun(dir));
            SetupGuide.MarkSeen(dir); // twice is fine
            Assert.False(SetupGuide.IsFirstRun(dir));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(dir)!, recursive: true);
        }
    }
}

public class DiscoveryAnswerTests
{
    [Theory]
    [InlineData("MBP-HERE 47800 galaxybook", 47800)]
    [InlineData("MBP-HERE 51234 my pc", 51234)]
    public void ReadsThePort(string answer, int port) => Assert.Equal(port, Mobilepad.Companion.CompanionServer.ParseDiscoveryAnswer(answer));

    [Theory]
    [InlineData("MBP-HERE")]
    [InlineData("MBP-HERE x name")]
    [InlineData("HELLO 47800")]
    [InlineData("MBP-HERE 0 name")]
    public void RejectsAnythingElse(string answer) => Assert.Null(Mobilepad.Companion.CompanionServer.ParseDiscoveryAnswer(answer));
}
