using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Mobilepad.Companion;
using Xunit;

namespace Mobilepad.Companion.Tests;

/// <summary>
/// Link robustness of the receiver (docs/ESTADO-CONEXAO.md): the real CompanionServer on a free
/// port with a recording fake platform, and a fake phone over loopback (the USB path).
/// </summary>
public class LinkTests
{
    [Theory]
    [InlineData(-1, 5, false)]     // nothing applied yet
    [InlineData(10, 10, false)]    // same sequence: applied (absolute state, harmless)
    [InlineData(10, 11, false)]    // newer
    [InlineData(10, 9, true)]      // one behind: reordered datagram
    [InlineData(10, 0, true)]
    [InlineData(2, 65533, true)]   // behind across the wrap (sequences are mod 65535)
    [InlineData(65534, 0, false)]  // forward across the wrap
    [InlineData(5000, 1000, false)]// far behind: the phone's counter jumped, follow it
    public void StaleStates(int last, int seq, bool stale) => Assert.Equal(stale, Protocol.IsStale(last, (ushort)seq));

    [Fact]
    public void SilentLinkSetsPadToNeutralAndReleasesKeys()
    {
        using var rig = new Rig();
        using var phone = rig.Phone(0x1111);
        phone.State(0x1000, rt: 255);
        phone.Keys(0x04);
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last.Buttons == 0x1000, 2000));
        int releasesBefore = rig.Keyboard.Releases;
        // The phone goes quiet with the TCP connection still open (Wi‑Fi lost without a FIN).
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last == default, PhoneSession.StallMs + 1500), "pad still pressed");
        Assert.True(rig.Keyboard.Releases > releasesBefore, "keys not released");
        Assert.True(rig.Server.Sessions.Single().Stalled);
        // The next state resumes normally.
        phone.State(0x2000);
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last.Buttons == 0x2000, 2000));
        Assert.False(rig.Server.Sessions.Single().Stalled);
    }

    [Fact]
    public void HeldButtonWithKeepAliveIsNeverReleased()
    {
        using var rig = new Rig();
        using var phone = rig.Phone(0x2222);
        var until = Environment.TickCount64 + 2500;
        while (Environment.TickCount64 < until) { phone.State(0x1000); Thread.Sleep(200); }
        Assert.DoesNotContain(rig.Pads[0].History.Skip(1), s => s.Buttons != 0x1000);
    }

    [Fact]
    public void HeartbeatIsAnsweredAndGivesARoundTrip()
    {
        using var rig = new Rig();
        using var phone = rig.Phone(0x3333, echo: true);
        phone.State(0);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.SingleOrDefault()?.RttMs is not null, 3000), "no round trip");
        Assert.True(phone.Heartbeats > 0);
    }

    [Fact]
    public void DropWithoutGoodbyeKeepsThePadForTheSamePhone()
    {
        using var rig = new Rig();
        var first = rig.Phone(0x4444);
        first.State(0x1000, rt: 255);
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last.Buttons == 0x1000, 2000));
        first.Abort();
        Assert.True(rig.WaitFor(() => rig.Server.ParkedPads == 1, 2000), "pad not kept");
        Assert.Equal(default, rig.Pads[0].Last);
        Assert.False(rig.Pads[0].Disposed);

        using var again = rig.Phone(0x4444);
        again.State(0x2000);
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last.Buttons == 0x2000, 2000));
        Assert.Single(rig.Pads); // same pad: same player slot in the game
        Assert.True(rig.Server.Sessions.Single().Resumed);
        Assert.Equal(0, rig.Server.ParkedPads);
    }

    [Fact]
    public void GoodbyeUnplugsThePadAtOnce()
    {
        using var rig = new Rig();
        var phone = rig.Phone(0x5555);
        phone.State(0x1000);
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last.Buttons == 0x1000, 2000));
        phone.Goodbye();
        Assert.True(rig.WaitFor(() => rig.Pads[0].Disposed, 2000), "pad not unplugged");
        Assert.Equal(0, rig.Server.ParkedPads);
    }

    [Fact]
    public void NewConnectionOfTheSamePhoneReplacesTheHalfOpenOne()
    {
        using var rig = new Rig();
        using var zombie = rig.Phone(0x6666);
        zombie.State(0x1000, rt: 255);
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last.Buttons == 0x1000, 2000));
        using var fresh = rig.Phone(0x6666);
        fresh.State(0x4000);
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last.Buttons == 0x4000, 2000));
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == 1, 2000), "old session still open");
        Assert.Single(rig.Pads);
        // The old connection cannot move the pad any more.
        zombie.TryState(0x8000);
        Thread.Sleep(200);
        Assert.Equal(0x4000, rig.Pads[0].Last.Buttons);
    }

    [Fact]
    public void OriginalAppIsNotNeutralised()
    {
        using var rig = new Rig();
        using var phone = rig.Phone(0x7777, mobilepad: false);
        phone.State(0x1000);
        Thread.Sleep(PhoneSession.StallMs + 600);
        Assert.Equal(0x1000, rig.Pads[0].Last.Buttons);
    }

    [Fact]
    public void EachPhoneGetsItsOwnSlotAndKeepsItAfterADrop()
    {
        using var rig = new Rig();
        using var first = rig.Phone(0xA1);
        var second = rig.Phone(0xB2);
        Assert.True(rig.WaitFor(() => rig.Pads.Count == 2, 2000));
        Assert.Equal(new[] { 0, 1 }, rig.Pads.Select(p => p.Slot).OrderBy(x => x));
        // The second phone drops, the first stays: when the second comes back it is in slot 2 again.
        second.Abort();
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == 1, 2000));
        using var again = rig.Phone(0xB2);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.All(s => s.Slot >= 0) && rig.Server.Sessions.Count == 2, 2000));
        Assert.Equal(1, rig.Server.Sessions.Single(s => s.DeviceId == 0xB2).Slot);
    }

    [Fact]
    public void ReplacedSessionSaysWhy()
    {
        using var rig = new Rig();
        using var zombie = rig.Phone(0x6A6A);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == 1 && rig.Server.Sessions.Single().IsIdentified, 2000));
        var old = rig.Server.Sessions.Single();
        using var fresh = rig.Phone(0x6A6A);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == 1 && rig.Server.Sessions.Single() != old, 2000));
        Assert.Contains("replaced", old.EndReason);
    }

    [Fact]
    public void MotionIsPerPhoneAndNeverMovesTheVirtualPad()
    {
        using var rig = new Rig();
        using var first = rig.Phone(91);
        using var second = rig.Phone(92);
        first.Send(Protocol.TypeMotionPreview, [7,23,0,192,0,32,220,5,0,0,0,0,232,3,24,252,0,0,120,0,56,255,10,0]);
        second.Send(Protocol.TypeMotion, new byte[16]);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count(s => s.Motion != null) == 2, 2000));
        var m = rig.Server.Sessions.Single(s => s.DeviceId == 91).Motion!;
        Assert.Equal((-16384,8192,1500,1000,-1000,120,-200,10), ((int)m.X,(int)m.Y,(int)m.ShakeMg,(int)m.Ax,(int)m.Ay,(int)m.Gx,(int)m.Gy,(int)m.Gz));
        Assert.Equal(23, m.Fresh);
        Assert.False(m.Expired(m.Received + 750));
        Assert.True(m.Expired(m.Received + 751));
        Assert.True(rig.Server.Sessions.Single(s => s.DeviceId == 92).Motion!.Legacy);
        Assert.All(rig.Server.Sessions, s => Assert.False(s.HasState));
        Assert.Null(MotionPreview.Decode(new byte[23], false, 0));
        Assert.Null(MotionPreview.Decode(new byte[17], true, 0));
    }

    [Fact]
    public void TheLogDoesNotGiveTheIdAway()
    {
        using var rig = new Rig();
        using var phone = rig.Phone(0x1234567890ABCDEF);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Any(s => s.Slot >= 0), 2000));
        var text = rig.Server.Sessions.Single().Describe();
        Assert.Contains("CDEF", text);
        Assert.DoesNotContain("1234567890AB", text);
    }
}
