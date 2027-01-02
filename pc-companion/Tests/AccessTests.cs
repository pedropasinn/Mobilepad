using System.Net;
using Mobilepad.Companion;
using Xunit;

namespace Mobilepad.Companion.Tests;

/// <summary>Who may reach the companion and who may press keys on the computer.</summary>
public sealed class AccessTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("mobilepad-test").FullName;
    private string Saved => Path.Combine(_folder, "config", KeyboardAccess.FileName);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("192.168.1.20", true)]
    [InlineData("10.0.0.7", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("169.254.3.4", true)]
    [InlineData("100.100.1.2", true)]
    [InlineData("100.128.0.1", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("::ffff:192.168.1.20", true)]
    [InlineData("::ffff:8.8.8.8", false)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd12:3456::1", true)]
    [InlineData("2001:db8::1", false)]
    public void OnlyAddressesThatAreNotOfTheInternet(string address, bool isPrivate) =>
        Assert.Equal(isPrivate, LocalNetwork.IsPrivate(IPAddress.Parse(address)));

    [Theory]
    [InlineData("2001:db8:1:2::50", "2001:db8:1:2::1", 64, true)]
    [InlineData("2001:db8:1:3::50", "2001:db8:1:2::1", 64, false)]
    [InlineData("143.107.1.9", "143.107.3.1", 22, true)]
    [InlineData("143.107.4.9", "143.107.3.1", 22, false)]
    [InlineData("8.8.8.8", "143.107.3.1", 0, false)]
    [InlineData("2001:db8::1", "143.107.3.1", 24, false)]
    public void APublicAddressOfThisVeryNetworkCounts(string address, string own, int prefix, bool same) =>
        Assert.Equal(same, LocalNetwork.SameNetwork(IPAddress.Parse(address), IPAddress.Parse(own), prefix));

    [Fact]
    public void AnAllowedPhoneStaysAllowed()
    {
        new KeyboardAccess(path: Saved).Allow(0xAB);
        var again = new KeyboardAccess(path: Saved);
        Assert.True(again.Allows(0xAB, usb: false));
        Assert.False(again.Allows(0xAC, usb: false));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Saved));
    }

    [Fact]
    public void PhonesFromBeforeTheUpdateKeepTheirKeysAndNewOnesDoNotSlipIn()
    {
        Assert.True(new KeyboardAccess(path: Saved, known: [0xAB]).Allows(0xAB, usb: false));
        // The next start: a phone that connected meanwhile is known too, and that is not a yes.
        var next = new KeyboardAccess(path: Saved, known: [0xAB, 0xEE]);
        Assert.True(next.Allows(0xAB, usb: false));
        Assert.False(next.Allows(0xEE, usb: false));
    }

    [Fact]
    public void TheRealCompanionCarriesThePhonesOverFromTheSlots()
    {
        var slots = new PlayerSlots(null);
        slots.Assign(0xAB01, []);
        var access = KeyboardAccess.FromArgs([], slots);
        Assert.True(access.Allows(0xAB01, usb: false));
        Assert.False(access.Allows(0xAB02, usb: false));
        // Options: a misspelt one opens no more than none at all.
        Assert.False(KeyboardAccess.FromArgs(["--keyboard", "al"], null).Allows(0xAB02, usb: false));
        Assert.False(KeyboardAccess.FromArgs(["--keyboard"], null).Allows(0xAB02, usb: false));
        Assert.True(KeyboardAccess.FromArgs(["--keyboard", "ALL"], null).Allows(0xAB02, usb: false));
        Assert.False(KeyboardAccess.FromArgs(["--keyboard", "usb"], null).Allows(0xAB01, usb: false));
    }

    [Fact]
    public void DeletingTheListTakesThePermissionsBack()
    {
        new KeyboardAccess(path: Saved, known: [0xAB]).Allow(0xAC);
        File.Delete(Saved);
        var next = new KeyboardAccess(path: Saved, known: [0xAB, 0xAC]);
        Assert.False(next.Allows(0xAB, usb: false));
        Assert.False(next.Allows(0xAC, usb: false));
    }

    [Fact]
    public void WithoutAWayToRememberTheCarryingOverNobodyIsCarriedOver()
    {
        // The folder's name is taken by a file, so nothing can be written.
        File.WriteAllText(Path.GetDirectoryName(Saved)!, "");
        Assert.False(new KeyboardAccess(path: Saved, known: [0xAB]).Allows(0xAB, usb: false));
    }

    [Theory]
    [InlineData("{ nope")]
    [InlineData("")]
    [InlineData("[\"00000000000000AB\", 7]")]
    public void ABrokenListAllowsNobody(string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Saved)!);
        File.WriteAllText(Saved, text);
        Assert.False(new KeyboardAccess(path: Saved, known: [0xAB]).Allows(0xAB, usb: false));
        Assert.False(new KeyboardAccess(path: Saved, known: [0xAB]).Allows(0xAB, usb: false));
    }

    [Fact]
    public void OnePhonePerLineSoThatOneCanBeTakenOut()
    {
        var access = new KeyboardAccess(path: Saved);
        access.Allow(0xAB);
        access.Allow(0xCD);
        var lines = File.ReadAllLines(Saved);
        Assert.Single(lines, l => l.Contains("00000000000000AB"));
        File.WriteAllLines(Saved, lines.Where(l => !l.Contains("00000000000000CD")).Select(l => l.Replace(",", "")));
        var next = new KeyboardAccess(path: Saved);
        Assert.True(next.Allows(0xAB, usb: false));
        Assert.False(next.Allows(0xCD, usb: false));
    }

    [Fact]
    public void PlayerNamesMoveOutOfFilesNamedAfterTheId()
    {
        var old = Path.Combine(_folder, "player-1234567890ABCDEF.txt");
        var other = Path.Combine(_folder, "player-notes.txt");
        File.WriteAllText(old, "Ana\n");
        File.WriteAllText(other, "mine");
        var names = new PlayerNames(_folder);
        Assert.Equal("Ana", names[0x1234567890ABCDEF]);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(other));
        Assert.True(names.Set(0xAB, "Bia"));
        var again = new PlayerNames(_folder);
        Assert.Equal(("Ana", "Bia", ""), (again[0x1234567890ABCDEF], again[0xAB], again[0xCD]));
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(_folder, PlayerNames.FileName)));
    }

    [Fact]
    public void FilesOfOlderVersionsStopBeingReadableByOthers()
    {
        if (OperatingSystem.IsWindows()) return;
        var path = Path.Combine(_folder, "slots.json");
        File.WriteAllText(path, "{\"00000000000000AB\":[3,1]}");
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        Assert.Equal(3, new PlayerSlots(path).Assign(0xAB, []));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
    }

    [Fact]
    public void TheModes()
    {
        var usb = new KeyboardAccess(KeyboardAccess.Mode.Usb);
        usb.Allow(0xAB);
        Assert.True(usb.Allows(0xAB, usb: true));
        Assert.False(usb.Allows(0xAB, usb: false));
        Assert.False(usb.CanAllow(0xAB));
        Assert.True(new KeyboardAccess(KeyboardAccess.Mode.All).Allows(0, usb: false));
        // A phone that does not say who it is cannot be told from any other.
        var ask = new KeyboardAccess();
        ask.Allow(0);
        Assert.False(ask.Allows(0, usb: false));
        Assert.False(ask.CanAllow(0));
    }

    [Fact]
    public void WhatThePhoneNamesCannotFakeTheLog()
    {
        Assert.Equal("a?b", Launchers.ForLog("a\nb"));
        Assert.Equal(64, Launchers.ForLog(new string('x', 5000)).Length);
    }
}
