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
    public void ABrokenFileAllowsNobody()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Saved)!);
        File.WriteAllText(Saved, "{ nope");
        Assert.False(new KeyboardAccess(path: Saved, known: [0xAB]).Allows(0xAB, usb: false));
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
