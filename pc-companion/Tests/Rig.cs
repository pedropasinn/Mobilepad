using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Mobilepad.Companion;

namespace Mobilepad.Companion.Tests;

/// <summary>
/// Everything on the loopback, told apart by address: 127.0.0.1 is the cable, the rest of 127.0.0.x the Wi‑Fi,
/// any other the internet.
/// </summary>
internal class Loopback : CompanionNetwork
{
    public override IPAddress ListenOn => IPAddress.Loopback;
    public override int DiscoveryPort => 0;
    public override bool IsCable(IPAddress address) => address.Equals(IPAddress.Loopback);
    public override bool IsLocal(IPAddress address) => address.GetAddressBytes() is [127, 0, 0, _];
}

internal sealed class Rig : IDisposable
{
    public readonly RecordingPlatform Platform = new();
    public readonly CompanionServer Server;
    public List<RecordingPad> Pads => Platform.Pads.ToList();
    public RecordingKeyboard Keyboard => Platform.Keyboard;

    public Rig(KeyboardAccess? keyboard = null, Loopback? network = null, bool discovery = false) =>
        Server = new CompanionServer(Platform, preferredPort: 0, discovery: discovery, keyboard: keyboard, network: network ?? new Loopback());

    public FakePhone Phone(ulong id, bool mobilepad = true, bool echo = false) => new(Server.Port, id, mobilepad, echo);

    /// <summary>A phone on the Wi‑Fi: 127.0.0.<paramref name="host"/>.</summary>
    public FakePhone NetworkPhone(ulong id, byte host = 2) => new(Server.Port, id, true, false, new IPAddress([127, 0, 0, host]));

    public bool WaitFor(Func<bool> condition, int ms)
    {
        long end = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < end) { if (condition()) return true; Thread.Sleep(10); }
        return condition();
    }

    public void Dispose() => Server.Dispose();
}

internal sealed class RecordingPlatform : IPlatform
{
    public readonly ConcurrentQueue<RecordingPad> Pads = new();
    public readonly RecordingKeyboard Keyboard = new();
    public byte OsCode => Protocol.OsLinux;
    public IVirtualPad CreatePad() => CreatePad(-1);
    public IVirtualPad CreatePad(int slot) { var p = new RecordingPad { Slot = slot }; Pads.Enqueue(p); return p; }
    public IKeyboardOutput CreateKeyboard() => Keyboard;
}

internal sealed class RecordingKeyboard : IKeyboardOutput
{
    public volatile int Releases;
    public volatile int Presses;
    public void Apply(ReadOnlySpan<byte> payload) => Interlocked.Increment(ref Presses);
    public void ReleaseAll() => Interlocked.Increment(ref Releases);
}

internal sealed class RecordingPad : IVirtualPad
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

internal sealed class FakePhone : IDisposable
{
    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;
    private readonly bool _echo;
    private ushort _seq = 1;
    public volatile int Heartbeats;

    public FakePhone(int port, ulong id, bool mobilepad, bool echo, IPAddress? from = null)
    {
        _echo = echo;
        _tcp = new TcpClient(new IPEndPoint(from ?? IPAddress.Loopback, 0)) { NoDelay = true };
        _tcp.Connect(IPAddress.Loopback, port);
        _stream = _tcp.GetStream();
        var hello = new byte[mobilepad ? 12 : 8];
        BinaryPrimitives.WriteUInt64BigEndian(hello, id);
        if (mobilepad) { Protocol.ExtensionMagic.CopyTo(hello, 8); hello[11] = Protocol.ExtensionVersion; }
        Send(Protocol.TypeHello, hello);
        // A companion that lets nobody in fails the test instead of hanging it.
        _tcp.ReceiveTimeout = 5000;
        while (Read(out var reply) != Protocol.TypeHello || Keep(reply)) { }
        _tcp.ReceiveTimeout = 0;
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
