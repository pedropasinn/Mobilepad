using System.Net;
using System.Net.Sockets;
using System.Text;
using Mobilepad.Companion;
using Xunit;

namespace Mobilepad.Companion.Tests;

/// <summary>Who gets in and who presses keys, with the real server and phones on the loopback.</summary>
public class AccessLinkTests
{
    [Fact]
    public void KeysFromANewPhoneOnTheNetworkWaitForAYes()
    {
        using var rig = new Rig();
        using var phone = rig.NetworkPhone(0xC001);
        phone.Keys(0x04);
        Assert.True(rig.WaitFor(() => rig.Server.AskingForKeyboard is not null, 2000), "nobody was asked");
        Assert.Equal(0, rig.Keyboard.Presses);
        // The controller works all the same.
        phone.SendUdp(Protocol.TypeState, [0, 0x10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last.Buttons == 0x1000, 2000));

        rig.Server.AllowKeyboard(rig.Server.AskingForKeyboard!);
        Assert.Null(rig.Server.AskingForKeyboard);
        phone.Keys(0x04);
        Assert.True(rig.WaitFor(() => rig.Keyboard.Presses == 1, 2000), "still blocked after the yes");
    }

    [Fact]
    public void APhoneThatCameByCableMayPressKeysOverTheNetworkToo()
    {
        using var rig = new Rig();
        using (var cable = rig.Phone(0xC002))
        {
            cable.Keys(0x04);
            Assert.True(rig.WaitFor(() => rig.Keyboard.Presses == 1, 2000));
        }
        using var phone = rig.NetworkPhone(0xC002);
        phone.Keys(0x04);
        Assert.True(rig.WaitFor(() => rig.Keyboard.Presses == 2, 2000));
        using var other = rig.NetworkPhone(0xC003);
        other.Keys(0x04);
        Assert.True(rig.WaitFor(() => rig.Server.AskingForKeyboard is not null, 2000));
        Assert.Equal(2, rig.Keyboard.Presses);
    }

    [Fact]
    public void DatagramsCarryNothingButTheController()
    {
        using var rig = new Rig(new KeyboardAccess(KeyboardAccess.Mode.All));
        using var phone = rig.NetworkPhone(0xC004);
        phone.SendUdp(Protocol.TypeKeyboard, [8, 1, 0x15]); // Win+R
        phone.SendUdp(Protocol.TypeGoodbye, []);
        phone.SendUdp(Protocol.TypeState, [0, 0x20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        Assert.True(rig.WaitFor(() => rig.Pads[0].Last.Buttons == 0x2000, 2000));
        Assert.Equal(0, rig.Keyboard.Presses);
        phone.Abort();
        Assert.True(rig.WaitFor(() => rig.Server.ParkedPads == 1, 2000), "the goodbye by datagram was believed");
    }

    [Fact]
    public void AConnectionThatSaysNothingIsClosed()
    {
        using var rig = new Rig();
        using var silent = new TcpClient(AddressFamily.InterNetwork);
        silent.Connect(IPAddress.Loopback, rig.Server.Port);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == 1, 2000));
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == 0, PhoneSession.HelloMs + 2000), "still open");
        Assert.Empty(rig.Pads);
    }

    [Fact]
    public void MadeUpPhonesDoNotFillTheComputerWithPads()
    {
        using var rig = new Rig();
        for (ulong id = 1; id <= PadParking.MaxParked + 3; id++)
        {
            rig.Phone(0xD000 + id).Abort();
            Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == 0, 2000));
        }
        Assert.True(rig.WaitFor(() => rig.Pads.Count(p => !p.Disposed) == PadParking.MaxParked, 2000));
        Assert.Equal(PadParking.MaxParked, rig.Server.ParkedPads);
        // The ones that left first gave their place up; whoever dropped last may still come back.
        Assert.Equal(Enumerable.Range(0, rig.Pads.Count).Select(i => i < 3), rig.Pads.Select(p => p.Disposed));
    }

    private static bool IsRefused(Rig rig, string from)
    {
        using var caller = new TcpClient(new IPEndPoint(IPAddress.Parse(from), 0));
        caller.Connect(IPAddress.Loopback, rig.Server.Port);
        caller.ReceiveTimeout = 1000;
        // Turned away: the connection ends at once. Let in, it stays open waiting for the hello.
        try { return caller.GetStream().ReadByte() < 0; }
        catch (IOException e) { return e.InnerException is not SocketException { SocketErrorCode: SocketError.TimedOut }; }
    }

    [Fact]
    public void OnlyTheLocalNetworkGetsIn()
    {
        using var rig = new Rig();
        Assert.True(IsRefused(rig, "127.9.9.9"));
        Assert.False(IsRefused(rig, "127.0.0.9"));
        Assert.False(IsRefused(rig, "127.0.0.1"));
    }

    [Fact]
    public void TheNetworkHasALimitAndTheCableDoesNot()
    {
        using var rig = new Rig();
        var phones = new List<FakePhone>();
        for (int i = 0; i < CompanionServer.MaxSessions; i++)
            phones.Add(rig.NetworkPhone((ulong)(0xE00 + i), (byte)(10 + i / CompanionServer.MaxPerAddress)));
        Assert.True(IsRefused(rig, "127.0.0.99"));
        for (ulong i = 0; i < CompanionServer.MaxPerAddress + 2; i++) phones.Add(rig.Phone(0xF00 + i));
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == phones.Count, 2000));
        phones.ForEach(p => p.Dispose());
    }

    [Fact]
    public void OneDeviceDoesNotTakeEverybodysPlace()
    {
        using var rig = new Rig();
        var greedy = Enumerable.Range(0, CompanionServer.MaxPerAddress).Select(i => rig.NetworkPhone((ulong)(0xE00 + i), 20)).ToList();
        Assert.True(IsRefused(rig, "127.0.0.20"));
        using var other = rig.NetworkPhone(0xEFF, 21);
        // One leaves: its place is free again.
        greedy[0].Goodbye();
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == CompanionServer.MaxPerAddress, 2000));
        Assert.False(IsRefused(rig, "127.0.0.20"));
        greedy.ForEach(p => p.Dispose());
    }

    [Theory]
    [InlineData("127.0.0.5", true)]
    [InlineData("127.9.9.9", false)]
    public async Task DiscoveryAnswersTheLocalNetworkOnly(string from, bool answered)
    {
        using var rig = new Rig(discovery: true);
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Parse(from), 0));
        udp.Send("MBP-DISCOVER"u8.ToArray(), rig.Server.DiscoveryEndPoint!);
        using var patience = new CancellationTokenSource(answered ? 3000 : 700);
        string? answer = null;
        try { answer = Encoding.ASCII.GetString((await udp.ReceiveAsync(patience.Token)).Buffer); }
        catch (OperationCanceledException) { }
        Assert.Equal(answered ? rig.Server.Port : null, answer is null ? null : CompanionServer.ParseDiscoveryAnswer(answer));
    }

    /// <summary>An operating system that fails to accept the first connections, or every one.</summary>
    private sealed class Failing(int times) : Loopback
    {
        public int Calls;
        public override ValueTask<TcpClient> AcceptAsync(TcpListener listener, CancellationToken token) =>
            Interlocked.Increment(ref Calls) <= times ? throw new SocketException((int)SocketError.TooManyOpenSockets) : base.AcceptAsync(listener, token);
    }

    [Fact]
    public void AnErrorWhileAcceptingDoesNotCloseTheDoorForGood()
    {
        using var rig = new Rig(network: new Failing(2));
        using var phone = rig.Phone(0xAC1);
        phone.State(0x1000);
        Assert.True(rig.WaitFor(() => rig.Pads.Count == 1 && rig.Pads[0].Last.Buttons == 0x1000, 3000));
    }

    [Fact]
    public void AnErrorThatStaysDoesNotKeepTheProcessorBusy()
    {
        var network = new Failing(int.MaxValue);
        using var rig = new Rig(network: network);
        Thread.Sleep(650);
        Assert.InRange(network.Calls, 2, 4);
        Assert.Equal([100, 200, 400, 5000, 5000], new[] { 1, 2, 3, 7, 1000 }.Select(CompanionServer.AcceptRetryMs));
    }

    // ---- the question in the window ----

    private static KeyboardQuestion Ask(Rig rig, params FakePhone[] phones)
    {
        foreach (var phone in phones) phone.Keys(0x04);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count(rig.Server.IsAsking) == phones.Length, 2000), "not all of them asked");
        var question = new KeyboardQuestion(rig.Server);
        question.Refresh(0);
        return question;
    }

    private const int Later = KeyboardQuestion.SettleMs;

    [Fact]
    public void TheYesIsForThePhoneOnScreen()
    {
        using var rig = new Rig();
        using var first = rig.NetworkPhone(0xB1);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Any(s => s.Slot == 0), 2000));
        using var second = rig.NetworkPhone(0xB2, 3);
        // The second asks alone and is on screen when the first, with a lower place, asks too.
        var question = Ask(rig, second);
        Assert.Equal(0xB2ul, question.Phone!.DeviceId);
        first.Keys(0x04);
        Assert.True(rig.WaitFor(() => rig.Server.AskingForKeyboard?.DeviceId == 0xB1, 2000), "the lowest place asks first");
        Assert.Equal(0xB2ul, question.Refresh(Later)!.DeviceId);
        Assert.True(question.Allow(Later));
        second.Keys(0x05);
        Assert.True(rig.WaitFor(() => rig.Keyboard.Presses == 1, 2000));
        first.Keys(0x05);
        Thread.Sleep(200);
        Assert.Equal(1, rig.Keyboard.Presses);
    }

    [Fact]
    public void APhoneThatLeftIsNotReplacedByAnotherUnderTheClick()
    {
        using var rig = new Rig();
        var mine = rig.NetworkPhone(0xB1);
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Any(s => s.Slot == 0), 2000));
        using var stranger = rig.NetworkPhone(0xB2, 3);
        var question = Ask(rig, mine, stranger);
        Assert.Equal(0xB1ul, question.Phone!.DeviceId);
        mine.Goodbye();
        Assert.True(rig.WaitFor(() => rig.Server.AskingForKeyboard?.DeviceId == 0xB2, 2000));
        // The window has not drawn the change yet, then has just drawn it: neither click is for the stranger.
        Assert.False(question.Allow(Later));
        question.Refresh(Later);
        Assert.False(question.Allow(Later + KeyboardQuestion.SettleMs - 1));
        Assert.Equal(0xB2ul, rig.Server.AskingForKeyboard!.DeviceId);
        Assert.True(question.Allow(Later + KeyboardQuestion.SettleMs));
    }

    [Fact]
    public void ANoIsKeptWhenThePhoneComesBack()
    {
        using var rig = new Rig();
        var phone = rig.NetworkPhone(0xB1);
        var question = Ask(rig, phone);
        Assert.True(question.Refuse(Later));
        Assert.Null(question.Refresh(Later));
        phone.Goodbye();
        Assert.True(rig.WaitFor(() => rig.Server.Sessions.Count == 0, 2000));
        using var again = rig.NetworkPhone(0xB1);
        again.Keys(0x04);
        Thread.Sleep(200);
        Assert.Null(rig.Server.AskingForKeyboard);
        Assert.Equal(0, rig.Keyboard.Presses);
    }

    [Theory]
    [InlineData(KeyboardAccess.Mode.Ask, true)]
    [InlineData(KeyboardAccess.Mode.Usb, false)]
    public void TheLogOffersTheButtonOnlyWhereThereIsOne(KeyboardAccess.Mode mode, bool offered)
    {
        var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
        Action<string> keep = lines.Enqueue;
        Log.Written += keep;
        try
        {
            using var rig = new Rig(new KeyboardAccess(mode));
            ulong id = mode == KeyboardAccess.Mode.Ask ? 0xC0DAul : 0xC0DBul;
            using var phone = rig.NetworkPhone(id);
            phone.Keys(0x04);
            bool Mine(string l) => l.Contains($"{id:X4}") && l.Contains("blocked");
            Assert.True(rig.WaitFor(() => lines.Any(Mine), 2000));
            Assert.Equal(offered, lines.First(Mine).Contains("Allow keyboard"));
            Assert.Equal(offered, rig.Server.AskingForKeyboard is not null);
        }
        finally { Log.Written -= keep; }
    }
}
