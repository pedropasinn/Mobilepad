using System.Text.Json;
using Xunit;

namespace Mobilepad.Companion.Tests;

public class LangAndLaunchersTests
{
    private static Func<string, string?> Env(params (string, string)[] v) => name => v.FirstOrDefault(x => x.Item1 == name).Item2;

    [Fact]
    public void SavedChoiceWinsOverTheSystem() => Assert.Equal("pt", L.Detect("pt", Env(("LANG", "en_US.UTF-8")), "it-IT"));

    [Theory]
    [InlineData("pt_BR.UTF-8", "pt")]
    [InlineData("zh_TW.UTF-8", "zh-Hant")]
    [InlineData("zh_CN.UTF-8", "zh-Hans")]
    [InlineData("fr_FR.UTF-8", "en")]
    public void LanguageComesFromTheEnvironment(string lang, string code) => Assert.Equal(code, L.Detect(null, Env(("LANG", lang)), ""));

    [Fact]
    public void WithoutEnvironmentTheCultureDecides() => Assert.Equal("it", L.Detect("nonsense", Env(("LANG", "C.UTF-8")), "it-IT"));

    [Fact]
    public void AddingKeepsTheOtherEntriesAndGivesUniqueIds()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(dir.FullName, "launchers.json");
            File.WriteAllText(file, """[{ "id": "a", "name": "Pokémon", "command": "x && y", "layout": "NINTENDO_3DS", "mine": 1 }]""");
            Assert.Null(Launchers.Add("/opt/It's a Game.AppImage", file));
            Assert.Null(Launchers.Add("/opt/It's a Game.AppImage", file));
            var text = File.ReadAllText(file);
            var list = JsonDocument.Parse(text).RootElement;
            Assert.Equal(3, list.GetArrayLength());
            Assert.Equal(1, list[0].GetProperty("mine").GetInt32());
            Assert.Equal("x && y", list[0].GetProperty("command").GetString());
            Assert.Contains("Pokémon", text);
            Assert.NotEqual(list[1].GetProperty("id").GetString(), list[2].GetProperty("id").GetString());
            if (!OperatingSystem.IsWindows()) Assert.Equal(@"'/opt/It'\''s a Game.AppImage'", list[1].GetProperty("command").GetString());
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void ABrokenListIsNotReplaced()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "[{ half");
            Assert.NotNull(Launchers.Add("/bin/true", file));
            Assert.Equal("[{ half", File.ReadAllText(file));
        }
        finally { File.Delete(file); }
    }
}
