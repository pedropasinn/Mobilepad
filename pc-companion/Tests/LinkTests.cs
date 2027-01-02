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

    // ---- rig ----

    private sealed class Rig : IDisposable
    {
        public readonly RecordingPlatform Platform = new();
        public readonly CompanionServer Server;
        public List<RecordingPad> Pads => Platform.Pads.ToList();
        public RecordingKeyboard Keyboard => Platform.Keyboard;

        public Rig(KeyboardAccess? keyboard = null) => Server = new CompanionServer(Platform, preferredPort: 0, discovery: false, keyboard: keyboard);

        public FakePhone Phone(ulong id, bool mobilepad = true, bool echo = false) => new(Server.Port, id, mobilepad, echo);

        /// <summary>The same phone over the network: through this computer's own address, not the loopback of the cable.</summary>
        public FakePhone NetworkPhone(ulong id) => new(Server.Port, id, true, false, OwnAddress());

        private static IPAddress OwnAddress() => System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(a => a.Address)
            .First(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));

        public bool WaitFor(Func<bool> condition, int ms)
        {
            long end = Environment.TickCount64 + ms;
            while (Environment.TickCount64 < end) { if (condition()) return true; Thread.Sleep(10); }
            return condition();
        }

        public void Dispose() => Server.Dispose();
    }

    private sealed class RecordingPlatform : IPlatform
    {
        public readonly ConcurrentQueue<RecordingPad> Pads = new();
        public readonly RecordingKeyboard Keyboard = new();
        public byte OsCode => Protocol.OsLinux;
        public IVirtualPad CreatePad() => CreatePad(-1);
        public IVirtualPad CreatePad(int slot) { var p = new RecordingPad { Slot = slot }; Pads.Enqueue(p); return p; }
        public IKeyboardOutput CreateKeyboard() => Keyboard;
    }

    private sealed class RecordingKeyboard : IKeyboardOutput
    {
        public volatile int Releases;
        public volatile int Presses;
        public void Apply(ReadOnlySpan<byte> payload) => Interlocked.Increment(ref Presses);
        public void ReleaseAll() => Interlocked.Increment(ref Releases);
    }

    private sealed class RecordingPad : IVirtualPad
    {
        private readonly List<ControllerState> _history = new();
        public volatile bool Disposed;
        public int Slot;
        public ControllerState Last { get { lock (_history) return _history.Count == 0 ? default : _history[^1]; } }
        public List<ControllerState> History { get { lock (_history) return _history.ToList(); } }
        public event Action<byte, byte, byte>? Feedback { add { } remove { } }
        public void Update(ControllerState state) { lock (_history) _history.Add(state); }
        public void Dispose() => Disposed = true;
    }

    private sealed class FakePhone : IDisposable
    {
        private readonly TcpClient _tcp;
        private readonly NetworkStream _stream;
        private readonly bool _echo;
        private ushort _seq = 1;
        public volatile int Heartbeats;

        public FakePhone(int port, ulong id, bool mobilepad, bool echo, IPAddress? address = null)
        {
            _echo = echo;
            _tcp = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
            _tcp.Connect(address ?? IPAddress.Loopback, port);
            _stream = _tcp.GetStream();
            var hello = new byte[mobilepad ? 12 : 8];
            BinaryPrimitives.WriteUInt64BigEndian(hello, id);
            if (mobilepad) { Protocol.ExtensionMagic.CopyTo(hello, 8); hello[11] = Protocol.ExtensionVersion; }
            Send(Protocol.TypeHello, hello);
            while (Read(out var reply) != Protocol.TypeHello || Keep(reply)) { }
            new Thread(ReadLoop) { IsBackground = true }.Start();
        }

        /// <summary>Where the companion takes this phone's states over the network; 0 over the cable.</summary>
        public int UdpPort { get; private set; }

        private bool Keep(byte[] reply)
        {
            UdpPort = BinaryPrimitives.ReadUInt16LittleEndian(reply);
            return false;
        }

        public void SendUdp(byte type, byte[] payload)
        {
            var to = new IPEndPoint(((IPEndPoint)_tcp.Client.RemoteEndPoint!).Address, UdpPort);
            using var udp = new UdpClient(new IPEndPoint(((IPEndPoint)_tcp.Client.LocalEndPoint!).Address, 0));
            udp.Send(Frame(type, payload), to);
        }

        private byte Read() => Read(out _);

        private byte Read(out byte[] payload)
        {
            var len = new byte[2];
            _stream.ReadExactly(len);
            var rest = new byte[BinaryPrimitives.ReadUInt16LittleEndian(len) - 2];
            _stream.ReadExactly(rest);
            if (rest[2] == Protocol.TypeHeartbeat)
            {
                Heartbeats++;
                if (_echo) Send(Protocol.TypeHeartbeatEcho, rest.AsSpan(3, 4).ToArray());
            }
            payload = rest[3..];
            return rest[2];
        }

        private void ReadLoop()
        {
            try { while (true) Read(); } catch { /* closed */ }
        }

        public void Send(byte type, byte[] payload)
        {
            var p = Frame(type, payload);
            lock (_stream) _stream.Write(p);
        }

        private byte[] Frame(byte type, byte[] payload)
        {
            var p = new byte[Protocol.RxHeaderSize + payload.Length];
            BinaryPrimitives.WriteUInt16LittleEndian(p, (ushort)p.Length);
            p[2] = 1; p[3] = 9;
            BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(4), _seq++);
            p[6] = type;
            payload.CopyTo(p, Protocol.RxHeaderSize);
            return p;
        }

        public void State(ushort buttons, byte rt = 0)
        {
            var s = new byte[12];
            BinaryPrimitives.WriteUInt16LittleEndian(s, buttons);
            s[11] = rt;
            Send(Protocol.TypeState, s);
        }

        public void TryState(ushort buttons) { try { State(buttons); } catch (Exception e) when (e is IOException or ObjectDisposedException) { } }

        public void Keys(byte usage) => Send(Protocol.TypeKeyboard, [0, 1, usage]);

        public void Goodbye() { Send(Protocol.TypeGoodbye, []); _tcp.Close(); }

        /// <summary>Connection reset, no goodbye: the cable pulled, the app killed.</summary>
        public void Abort() { _tcp.Client.LingerState = new LingerOption(true, 0); _tcp.Close(); }

        public void Dispose() => _tcp.Dispose();
    }
}
