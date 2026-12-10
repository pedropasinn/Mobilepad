using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Mobilepad.Companion;
using Xunit;

namespace Mobilepad.Companion.Tests;

/// <summary>
/// Ensaio de conexão (docs/CONTRATO-CONEXAO.md, tools/ensaio): the real CompanionServer and
/// PhoneSession on loopback with a recording pad, driven by a fake phone that speaks the wire
/// protocol. Looks for stuck inputs, order inversions and duplicated effects on the pad, and for
/// what happens on silence, reconnection and replacement. No phone, ADB, ViGEm or uinput needed.
/// </summary>
public sealed class ConnectionTests : IDisposable
{
    private readonly RecordingPlatform _platform = new();
    private readonly CompanionServer _server;

    public ConnectionTests() => _server = new CompanionServer(_platform, preferredPort: 0, discovery: false);

    public void Dispose() => _server.Dispose();

    private const ushort A = 0x1000, B = 0x2000;

    // ---- order -------------------------------------------------------------------------------

    [Fact]
    public void UdpStatesArrivingLateAreDropped()
    {
        using var phone = FakePhone.Connect(_server.Port, wifi: true);
        var pad = _platform.WaitPad(0);
        // Press A (seq 10), release (seq 11), then a delayed copy of the press (seq 10) arrives.
        phone.SendUdpState(10, A);
        phone.SendUdpState(11, 0);
        pad.WaitFor(s => s.Count >= 2 && s[^1].Buttons == 0);
        phone.SendUdpState(10, A);
        phone.SendUdpState(12, B);
        pad.WaitFor(s => s[^1].Buttons == B);
        var applied = pad.Snapshot();
        // A must not come back after its release.
        int release = applied.FindIndex(s => s.Buttons == 0);
        Assert.DoesNotContain(applied.Skip(release + 1), s => s.Buttons == A);
        Assert.Equal(1, _server.Sessions.Single().DroppedLate);
    }

    [Fact]
    public void ShuffledDuplicatedUdpStreamNeverGoesBackwards()
    {
        using var phone = FakePhone.Connect(_server.Port, wifi: true);
        var pad = _platform.WaitPad(0);
        var rng = new Random(1234);
        // 2,000 states whose left stick X carries the order; each is sent once or twice and
        // neighbours are swapped at random (what a busy Wi-Fi link can do to UDP).
        var plan = new List<ushort>();
        for (ushort i = 1; i <= 2000; i++) { plan.Add(i); if (rng.Next(10) == 0) plan.Add(i); }
        for (int i = 0; i + 1 < plan.Count; i++) if (rng.Next(6) == 0) (plan[i], plan[i + 1]) = (plan[i + 1], plan[i]);
        // Paced (~1 state per 0.25 ms, faster than a 240 Hz touch screen) so the socket buffer does not overflow.
        for (int i = 0; i < plan.Count; i++)
        {
            ushort seq = plan[i];
            phone.SendUdpState(seq, (ushort)(seq % 2 == 0 ? A : 0), leftX: (short)seq);
            if (i % 4 == 3) Thread.Sleep(1);
        }
        for (int i = 0; i < 5; i++) { phone.SendUdpState(2001, 0, leftX: 2001); Thread.Sleep(20); } // keep-alives
        pad.WaitFor(s => s.Count > 0 && s[^1].LeftX == 2001);
        var xs = pad.Snapshot().Select(s => (int)s.LeftX).Where(x => x > 0).ToList();
        for (int i = 1; i < xs.Count; i++) Assert.True(xs[i] >= xs[i - 1], $"inversion at {i}: {xs[i - 1]} then {xs[i]}");
        Assert.Equal(0, pad.Snapshot()[^1].Buttons);
    }

    [Fact]
    public void SequenceWrapsAround()
    {
        Assert.True(Protocol.IsNewer(0, 65534));
        Assert.True(Protocol.IsNewer(5, 65530));
        Assert.False(Protocol.IsNewer(65530, 5));
        Assert.True(Protocol.IsNewer(7, 7)); // senders that never count keep working
        Assert.False(Protocol.IsNewer(6, 7));
    }

    [Fact]
    public void TcpStatesAreAppliedInOrderWithoutLoss()
    {
        using var phone = FakePhone.Connect(_server.Port, wifi: false);
        var pad = _platform.WaitPad(0);
        for (ushort i = 1; i <= 3000; i++) phone.SendTcpState(i, (ushort)(i % 2 == 0 ? A : 0), leftX: (short)i);
        pad.WaitFor(s => s.Count > 0 && s[^1].LeftX == 3000);
        var xs = pad.Snapshot().Select(s => (int)s.LeftX).Where(x => x > 0).ToList();
        Assert.Equal(Enumerable.Range(1, 3000), xs);
    }

    // ---- stuck inputs ------------------------------------------------------------------------

    [Fact]
    public void SilentPhoneReleasesHeldButtonAndKeys()
    {
        using var phone = FakePhone.Connect(_server.Port, wifi: true);
        var pad = _platform.WaitPad(0);
        phone.SendKeyboard(0x02, 0x04); // LShift + 'a'
        phone.SendUdpState(1, A, leftX: 30000, rightTrigger: 255);
        pad.WaitFor(s => s.Count > 0 && s[^1].Buttons == A);
        // Phone vanishes from the Wi-Fi: no FIN, no more states.
        var t0 = Environment.TickCount64;
        pad.WaitFor(s => s[^1] == default, timeoutMs: 3000);
        long releasedAfter = Environment.TickCount64 - t0;
        Assert.InRange(releasedAfter, PhoneSession.InputTimeoutMs - 150, PhoneSession.InputTimeoutMs + 600);
        Assert.Equal(LinkHealth.Stalled, _server.Sessions.Single().Health);
        Assert.Equal(new byte[] { 0, 0 }, _platform.Keyboards[0].Last);
        // The phone comes back: its keys and state return.
        phone.SendUdpState(2, B);
        pad.WaitFor(s => s[^1].Buttons == B);
        Assert.Equal(LinkHealth.Active, _server.Sessions.Single().Health);
        Assert.Equal(new byte[] { 0x02, 1, 0x04 }, _platform.Keyboards[0].Last);
    }

    [Fact]
    public void KeepAlivesDoNotTriggerRelease()
    {
        using var phone = FakePhone.Connect(_server.Port, wifi: true);
        var pad = _platform.WaitPad(0);
        ushort seq = 1;
        for (int i = 0; i < 12; i++) { phone.SendUdpState(seq++, A); Thread.Sleep(200); } // 2.4 s held
        Assert.DoesNotContain(pad.Snapshot(), s => s.Buttons == 0);
        Assert.Equal(0, _server.Sessions.Single().Stalls);
    }

    [Fact]
    public void ClosedConnectionReleasesKeysAndRemovesPad()
    {
        var phone = FakePhone.Connect(_server.Port, wifi: false);
        var pad = _platform.WaitPad(0);
        phone.SendKeyboard(0, 0x2C);
        phone.SendTcpState(1, A);
        pad.WaitFor(s => s.Count > 0 && s[^1].Buttons == A);
        phone.Dispose();
        pad.WaitDisposed();
        Assert.Equal(new byte[] { 0, 0 }, _platform.Keyboards[0].Last);
    }

    // ---- reconnection ------------------------------------------------------------------------

    [Fact]
    public void SamePhoneReconnectingReplacesItsOldSession()
    {
        var first = FakePhone.Connect(_server.Port, wifi: true, deviceId: 42);
        var oldPad = _platform.WaitPad(0);
        first.SendUdpState(1, A);
        oldPad.WaitFor(s => s.Count > 0 && s[^1].Buttons == A);
        // Wi-Fi blip: the phone opens a new connection; the old socket is half-open on the PC.
        using var second = FakePhone.Connect(_server.Port, wifi: true, deviceId: 42);
        var newPad = _platform.WaitPad(1);
        oldPad.WaitDisposed();
        Assert.True(oldPad.DisposedBeforeCreated(newPad), "the old pad must go before the new one is created (same slot)");
        WaitUntil(() => _server.Sessions.Count == 1);
        second.SendUdpState(1, B); // a fresh session accepts the phone's counter from anywhere
        newPad.WaitFor(s => s.Count > 0 && s[^1].Buttons == B);
        first.Dispose();
    }

    [Fact]
    public void TwoPhonesKeepTwoControllers()
    {
        using var p1 = FakePhone.Connect(_server.Port, wifi: true, deviceId: 1);
        _platform.WaitPad(0);
        using var p2 = FakePhone.Connect(_server.Port, wifi: true, deviceId: 2);
        _platform.WaitPad(1);
        Thread.Sleep(200);
        Assert.Equal(2, _server.Sessions.Count);
    }

    [Fact]
    public void HeartbeatIsEchoedAndAdvertised()
    {
        using var phone = FakePhone.Connect(_server.Port, wifi: true);
        Assert.Equal(Protocol.ExtensionVersion, phone.HostExtensionVersion);
        Assert.True(phone.HostExtensionVersion >= 2);
        var payload = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 0xCAFE);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), 1500); // 1.5 ms measured by the phone
        phone.SendTcp(Protocol.TypePing, 1, payload);
        var (type, echoed) = phone.ReadUntil(Protocol.TypePing);
        Assert.Equal(Protocol.TypePing, type);
        Assert.Equal(payload, echoed);
        WaitUntil(() => Math.Abs(_server.Sessions.Single().RoundTripMs - 1.5) < 0.001);
    }

    [Fact]
    public void OriginalAppWithoutExtensionStillWorks()
    {
        using var phone = FakePhone.Connect(_server.Port, wifi: true, mobilepad: false);
        var pad = _platform.WaitPad(0);
        Assert.Equal(-1, phone.HostExtensionVersion);
        // Original app: constant sequence number.
        phone.SendUdpState(0, A);
        phone.SendUdpState(0, 0);
        phone.SendUdpState(0, B);
        pad.WaitFor(s => s.Count >= 3 && s[^1].Buttons == B);
    }

    private static void WaitUntil(Func<bool> condition, int timeoutMs = 3000)
    {
        var end = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > end) throw new TimeoutException("condition not met");
            Thread.Sleep(5);
        }
    }
}

/// <summary>Speaks the phone side of docs/PROTOCOL.md.</summary>
internal sealed class FakePhone : IDisposable
{
    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;
    private readonly UdpClient? _udp;
    public int HostExtensionVersion { get; private set; } = -1;

    private FakePhone(TcpClient tcp, UdpClient? udp)
    {
        _tcp = tcp;
        _stream = tcp.GetStream();
        _udp = udp;
    }

    /// <param name="wifi">false: USB (loopback, states on TCP as through adb reverse); true: Wi-Fi
    /// (from a non-loopback address of this machine, states over UDP).</param>
    public static FakePhone Connect(int port, bool wifi, ulong deviceId = 0x0123456789ABCDEF, bool mobilepad = true)
    {
        // The companion sends states over UDP only to non-loopback peers. A Wi-Fi phone is played
        // from this machine's own non-loopback address when there is one.
        var local = wifi ? NonLoopbackAddress() : IPAddress.Loopback;
        var tcp = new TcpClient(new IPEndPoint(local, 0)) { NoDelay = true };
        tcp.Connect(local, port);
        tcp.ReceiveTimeout = 5000;
        var phone = new FakePhone(tcp, null);
        var id = new byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(id, deviceId);
        List<byte> hello = [.. id];
        if (mobilepad) { hello.AddRange(Protocol.ExtensionMagic); hello.Add(Protocol.ExtensionVersion); }
        phone.SendTcp(Protocol.TypeHello, 0, hello.ToArray());
        var (_, reply) = phone.ReadUntil(Protocol.TypeHello);
        int udpPort = BinaryPrimitives.ReadUInt16LittleEndian(reply);
        if (reply.Length >= 7 && reply.AsSpan(3, 3).SequenceEqual(Protocol.ExtensionMagic)) phone.HostExtensionVersion = reply[6];
        if (wifi)
        {
            if (udpPort == 0) throw new InvalidOperationException("Wi-Fi session without a UDP port");
            var udp = new UdpClient(new IPEndPoint(local, 0));
            udp.Connect(local, udpPort);
            return new FakePhone(tcp, udp) { HostExtensionVersion = phone.HostExtensionVersion };
        }
        return phone;
    }

    public static IPAddress NonLoopbackAddress() =>
        System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
            ?? throw new InvalidOperationException("no non-loopback IPv4 address to play a Wi-Fi phone from");

    public static byte[] Frame(byte type, ushort seq, ReadOnlySpan<byte> payload)
    {
        var p = new byte[Protocol.RxHeaderSize + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(p, (ushort)p.Length);
        p[2] = 1;
        p[3] = 9;
        BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(4), seq);
        p[6] = type;
        payload.CopyTo(p.AsSpan(Protocol.RxHeaderSize));
        return p;
    }

    public static byte[] State(ushort buttons, short leftX = 0, byte rightTrigger = 0)
    {
        var s = new byte[12];
        BinaryPrimitives.WriteUInt16LittleEndian(s, buttons);
        BinaryPrimitives.WriteInt16LittleEndian(s.AsSpan(2), leftX);
        s[11] = rightTrigger;
        return s;
    }

    public void SendTcp(byte type, ushort seq, byte[] payload) => _stream.Write(Frame(type, seq, payload));

    public void SendTcpState(ushort seq, ushort buttons, short leftX = 0) => SendTcp(Protocol.TypeState, seq, State(buttons, leftX));

    public void SendUdpState(ushort seq, ushort buttons, short leftX = 0, byte rightTrigger = 0)
    {
        var f = Frame(Protocol.TypeState, seq, State(buttons, leftX, rightTrigger));
        _udp!.Send(f, f.Length);
    }

    public void SendKeyboard(byte modifiers, params byte[] keys) =>
        SendTcp(Protocol.TypeKeyboard, 0, [modifiers, (byte)keys.Length, .. keys]);

    public (byte Type, byte[] Payload) ReadUntil(byte type)
    {
        while (true)
        {
            var len = new byte[2];
            _stream.ReadExactly(len);
            var rest = new byte[BinaryPrimitives.ReadUInt16LittleEndian(len) - 2];
            _stream.ReadExactly(rest);
            if (rest[2] == type) return (rest[2], rest[3..]);
        }
    }

    public void Dispose()
    {
        _udp?.Dispose();
        _tcp.Dispose();
    }
}

internal sealed class RecordingPlatform : IPlatform
{
    private readonly BlockingCollection<RecordingPad> _created = new();
    private readonly List<RecordingPad> _pads = [];
    public readonly List<RecordingKeyboard> Keyboards = [];
    private static long _clock;
    public static long Tick() => Interlocked.Increment(ref _clock);

    public byte OsCode => Protocol.OsLinux;

    public IVirtualPad CreatePad()
    {
        var pad = new RecordingPad(Tick());
        _created.Add(pad);
        return pad;
    }

    public IKeyboardOutput CreateKeyboard()
    {
        var k = new RecordingKeyboard();
        lock (Keyboards) Keyboards.Add(k);
        return k;
    }

    /// <summary>The n-th pad created (0-based), waiting for it.</summary>
    public RecordingPad WaitPad(int index)
    {
        while (_pads.Count <= index)
        {
            if (!_created.TryTake(out var pad, 5000)) throw new TimeoutException($"pad {index} not created");
            _pads.Add(pad);
        }
        return _pads[index];
    }
}

internal sealed class RecordingPad(long createdAt) : IVirtualPad
{
    private readonly List<ControllerState> _states = [];
    private readonly ManualResetEventSlim _disposed = new();
    public long CreatedAt { get; } = createdAt;
    public long DisposedAt { get; private set; }

    public event Action<byte, byte, byte>? Feedback { add { } remove { } }

    public void Update(ControllerState state)
    {
        if (_disposed.IsSet) throw new InvalidOperationException("update after dispose");
        lock (_states) _states.Add(state);
    }

    public List<ControllerState> Snapshot() { lock (_states) return [.. _states]; }

    public void WaitFor(Func<List<ControllerState>, bool> condition, int timeoutMs = 5000)
    {
        var end = Environment.TickCount64 + timeoutMs;
        while (true)
        {
            var s = Snapshot();
            if (s.Count > 0 && condition(s)) return;
            if (Environment.TickCount64 > end) throw new TimeoutException($"pad states: {string.Join(", ", s.TakeLast(5))}");
            Thread.Sleep(2);
        }
    }

    public void WaitDisposed() { if (!_disposed.Wait(5000)) throw new TimeoutException("pad not disposed"); }

    public bool DisposedBeforeCreated(RecordingPad other) => DisposedAt != 0 && DisposedAt < other.CreatedAt;

    public void Dispose()
    {
        DisposedAt = RecordingPlatform.Tick();
        _disposed.Set();
    }
}

internal sealed class RecordingKeyboard : IKeyboardOutput
{
    public byte[] Last { get; private set; } = [0, 0];
    public void Apply(ReadOnlySpan<byte> payload) => Last = payload.ToArray();
    public void ReleaseAll() => Apply([0, 0]);
}
