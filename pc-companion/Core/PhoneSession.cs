using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace Mobilepad.Companion;

/// <summary>
/// One connected phone: TCP control channel, optional UDP channel for states,
/// and its own virtual controller from the platform backend.
/// </summary>
public sealed class PhoneSession : IDisposable
{
    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;
    private readonly IPlatform _platform;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private UdpClient? _udp;
    private IVirtualPad? _pad;
    private readonly IKeyboardOutput _keyboard;
    private volatile bool _handshakeDone;
    private byte[]? _pendingFeedback;
    // Guards the pad, the input watchdog and the order checks: one state at a time reaches the driver.
    private readonly object _inputLock = new();
    private long _lastStateTicks;
    private int _lastUdpSequence = -1;
    private byte[]? _lastKeyboard;
    private volatile LinkHealth _health = LinkHealth.Handshake;

    /// <summary>
    /// With no controller state for this long (the phone repeats its state every 200 ms) the pad
    /// and keys are released: a phone that vanished mid-press (Wi-Fi drop, battery, app killed)
    /// must not leave the game with a button held until the socket times out.
    /// </summary>
    public const int InputTimeoutMs = 1000;

    /// <summary>Link state for the companion window (docs/CONTRATO-CONEXAO.md).</summary>
    public LinkHealth Health => _health;

    /// <summary>States dropped because an older one arrived after a newer one (UDP reordering).</summary>
    public long DroppedLate { get; private set; }

    /// <summary>Times the watchdog released the pad because the phone went silent.</summary>
    public int Stalls { get; private set; }

    /// <summary>Last heartbeat round trip seen from the phone (it puts its own measure in the ping), ms; -1 unknown.</summary>
    public double RoundTripMs { get; private set; } = -1;

    public IPEndPoint Remote { get; }
    public bool IsUsb => IPAddress.IsLoopback(Remote.Address);
    public ulong DeviceId { get; private set; }
    public bool IsMobilepad { get; private set; }
    public int PlayerIndex { get; private set; } = -1;
    public DateTime LastInput { get; private set; } = DateTime.Now;

    /// <summary>Last controller state the phone sent (for the input tester); default until the first one.</summary>
    public ControllerState State { get; private set; }

    /// <summary>True once the phone has sent at least one controller state.</summary>
    public bool HasState { get; private set; }

    /// <summary>First of the fixed UDP ports the controller states arrive on, one per phone.</summary>
    public const int InputPortFirst = 47802;

    /// <summary>How many of them: a firewall can open exactly this range.</summary>
    public const int InputPortCount = 4;

    /// <summary>
    /// A known port, so that a firewall rule can let it through; any free port only when all of
    /// them are taken (more phones than ports), which a strict firewall will then block.
    /// </summary>
    private static UdpClient BindInputUdp()
    {
        for (int port = InputPortFirst; port < InputPortFirst + InputPortCount; port++)
        {
            try { return new UdpClient(new IPEndPoint(IPAddress.Any, port)); }
            catch (System.Net.Sockets.SocketException) { }
        }
        return new UdpClient(new IPEndPoint(IPAddress.Any, 0));
    }

    public event Action<PhoneSession>? Closed;
    public event Action<PhoneSession>? Changed;
    /// <summary>Raised once, after the handshake: the phone can be sent messages from here on.</summary>
    public event Action<PhoneSession>? Ready;
    /// <summary>Raised on the session's thread once <see cref="DeviceId"/> is known, before the pad is created.</summary>
    public event Action<PhoneSession>? Identified;

    public PhoneSession(TcpClient tcp, IPlatform platform)
    {
        _tcp = tcp;
        _tcp.NoDelay = true;
        AckEverySegment(tcp.Client);
        DetectDeadPeer(tcp.Client);
        _stream = tcp.GetStream();
        _platform = platform;
        _keyboard = platform.CreateKeyboard();
        var remote = (IPEndPoint)tcp.Client.RemoteEndPoint!;
        // The listener is dual-stack: IPv4 peers show up as ::ffff:a.b.c.d.
        Remote = remote.Address.IsIPv4MappedToIPv6 ? new IPEndPoint(remote.Address.MapToIPv4(), remote.Port) : remote;
    }

    /// <summary>
    /// Windows delays ACKs (up to 200 ms) by default. If the sender keeps Nagle on (the phone does
    /// not, but over USB the sender is the ADB server forwarding for it), each small state waits
    /// for the ACK of the previous one; acknowledging every segment removes that stall. Best
    /// effort: older Windows and other systems simply keep their default.
    /// </summary>
    private static void AckEverySegment(Socket socket)
    {
        if (!OperatingSystem.IsWindows()) return;
        const int SioTcpSetAckFrequency = unchecked((int)0x98000017); // _WSAIOW(IOC_VENDOR, 23)
        try { socket.IOControl(SioTcpSetAckFrequency, BitConverter.GetBytes(1), null); }
        catch (Exception e) when (e is SocketException or PlatformNotSupportedException) { }
    }

    /// <summary>
    /// A phone that drops off the Wi-Fi sends no FIN: without keep-alive probes the socket (and the
    /// controller games see) would stay open for hours. About 8 s here: 5 s idle, then 3 probes 1 s apart.
    /// </summary>
    private static void DetectDeadPeer(Socket socket)
    {
        try
        {
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, 5);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, 1);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, 3);
        }
        catch (Exception e) when (e is SocketException or PlatformNotSupportedException) { }
    }

    public string Describe() =>
        $"{(IsUsb ? "USB" : Remote.Address.ToString())} · id {DeviceId:X16}" +
        (PlayerIndex >= 0 ? L.T($" · giocatore {PlayerIndex + 1}", $" · player {PlayerIndex + 1}", $" · 玩家 {PlayerIndex + 1}", $" · 玩家 {PlayerIndex + 1}", $" · プレイヤー {PlayerIndex + 1}") : "") +
        (IsMobilepad ? "" : L.T(" · app originale", " · original app", " · 原版应用", " · 原版 App", " · 元のアプリ"));

    public async Task RunAsync()
    {
        try
        {
            var hello = await ReadMessageAsync(_cts.Token);
            if (hello is not { Type: Protocol.TypeHello } || hello.Value.Payload.Length < 8)
                throw new IOException(L.T("handshake non valido", "invalid handshake", "握手无效", "握手無效", "無効なハンドシェイク"));
            var payload = hello.Value.Payload;
            DeviceId = BinaryPrimitives.ReadUInt64BigEndian(payload);
            IsMobilepad = payload.Length >= 11 && payload.AsSpan(8, 3).SequenceEqual(Protocol.ExtensionMagic);
            Identified?.Invoke(this);
            if (_cts.IsCancellationRequested) return;

            _pad = _platform.CreatePad();
            _pad.Feedback += OnFeedback;

            // UDP only makes sense over the network; over USB (adb reverse) everything uses TCP.
            ushort udpPort = 0;
            if (!IsUsb)
            {
                _udp = BindInputUdp();
                udpPort = (ushort)((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
                _ = ReceiveUdpAsync(_udp, _cts.Token);
            }

            var reply = new List<byte>();
            reply.Add((byte)(udpPort & 0xFF));
            reply.Add((byte)(udpPort >> 8));
            reply.Add(_platform.OsCode);
            if (IsMobilepad)
            {
                reply.AddRange(Protocol.ExtensionMagic);
                reply.Add(Protocol.ExtensionVersion);
            }
            await SendAsync(Protocol.Frame(Protocol.TypeHello, reply.ToArray()));
            _handshakeDone = true;
            _health = LinkHealth.Active;
            _ = WatchdogAsync(_cts.Token);
            // The pad may report LED/rumble before the reply is out: deliver it now.
            if (Interlocked.Exchange(ref _pendingFeedback, null) is { } pending) await SendAsync(pending);
            Changed?.Invoke(this);
            Ready?.Invoke(this);

            await ReceiveTcpOnOwnThread();
        }
        catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
        {
            // connection closed
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Log.Write(L.T($"Controller virtuale: {e.Message}", $"Virtual controller: {e.Message}", $"虚拟控制器：{e.Message}", $"虛擬控制器：{e.Message}", $"仮想コントローラー：{e.Message}"));
        }
        finally
        {
            Dispose();
            Closed?.Invoke(this);
        }
    }

    /// <summary>
    /// The control channel after the handshake (over USB it also carries every state). It runs on
    /// its own high-priority thread with blocking reads instead of thread-pool continuations: with
    /// the game keeping every core busy, a pool thread can wait a scheduler quantum or more
    /// before the state reaches the pad. Ends when the phone or <see cref="Dispose"/> closes the socket.
    /// </summary>
    private Task ReceiveTcpOnOwnThread()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                var header = new byte[2];
                while (!_cts.IsCancellationRequested)
                {
                    _stream.ReadExactly(header);
                    int length = BinaryPrimitives.ReadUInt16LittleEndian(header);
                    if (length < Protocol.RxHeaderSize) throw new IOException(L.T($"pacchetto non valido ({length})", $"invalid packet ({length})", $"数据包无效（{length}）", $"封包無效（{length}）", $"無効なパケット（{length}）"));
                    var packet = new byte[length];
                    header.CopyTo(packet, 0);
                    _stream.ReadExactly(packet.AsSpan(2));
                    if (!Protocol.TryParse(packet, out var message)) break;
                    Handle(message);
                }
                done.TrySetResult();
            }
            catch (EndOfStreamException)
            {
                done.TrySetResult();
            }
            catch (Exception e)
            {
                done.TrySetException(e);
            }
        })
        {
            IsBackground = true,
            Name = "Mobilepad phone input",
            Priority = ThreadPriority.Highest,
        };
        thread.Start();
        return done.Task;
    }

    private async Task ReceiveUdpAsync(UdpClient udp, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var result = await udp.ReceiveAsync(token);
                // Accept states only from the phone that opened the TCP session.
                if (!result.RemoteEndPoint.Address.Equals(Remote.Address)) continue;
                if (Protocol.TryParse(result.Buffer, out var message)) Handle(message, viaUdp: true);
            }
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }

    private void Handle(PhoneMessage message, bool viaUdp = false)
    {
        if (message.Type == Protocol.TypeKeyboard && IsMobilepad)
        {
            lock (_inputLock)
            {
                _lastKeyboard = message.Payload;
                _keyboard.Apply(message.Payload);
            }
            return;
        }
        if (message.Type == Protocol.TypePing && IsMobilepad)
        {
            // Echoed as is: the phone matches its token and measures the round trip. Bytes 4-7, when
            // present, carry the phone's last measured round trip in µs (for the companion window).
            if (message.Payload.Length >= 8) RoundTripMs = BinaryPrimitives.ReadUInt32LittleEndian(message.Payload.AsSpan(4)) / 1000.0;
            _ = SendAsync(Protocol.Frame(Protocol.TypePing, message.Payload));
            return;
        }
        if (message.Type == Protocol.TypeLaunchListRequest && IsMobilepad)
        {
            _ = SendAsync(Protocol.Frame(Protocol.TypeLaunchList, Launchers.ListJson(Launchers.Load())));
            return;
        }
        if (message.Type == Protocol.TypeLaunch && IsMobilepad)
        {
            // Off the input thread: starting a process must not hold back controller states.
            string id = Launchers.Utf8(message.Payload);
            _ = Task.Run(() =>
            {
                bool ok = Launchers.Start(id);
                var reply = new List<byte> { (byte)(ok ? 1 : 0) };
                reply.AddRange(System.Text.Encoding.UTF8.GetBytes(id));
                return SendAsync(Protocol.Frame(Protocol.TypeLaunchResult, reply.ToArray()));
            });
            return;
        }
        // Everything else is ignored, including motion (TypeMotion): the virtual pads have no gyro.
        if (message.Type != Protocol.TypeState || _pad is null) return;
        if (!ControllerState.TryDecode(message.Payload, out var s)) return;
        // Lab stages recv/submit (labs/SPEC.md): one volatile read when no lab run is active.
        if (Lab.LabLog.Active) Lab.LabLog.Record(Lab.LabLog.StageRecv, s);
        bool resumed = false;
        lock (_inputLock)
        {
            if (_cts.IsCancellationRequested) return; // pad already disposed
            // UDP may deliver an older state after a newer one: applying it would undo the newer
            // press or release until the next change or keep-alive (up to 200 ms of a wrong input,
            // or a release lost behind a stale press). TCP keeps order by itself.
            if (viaUdp)
            {
                if (_lastUdpSequence >= 0 && !Protocol.IsNewer(message.Sequence, (ushort)_lastUdpSequence))
                {
                    DroppedLate++;
                    return;
                }
                _lastUdpSequence = message.Sequence;
            }
            LastInput = DateTime.Now;
            _lastStateTicks = Environment.TickCount64;
            State = s;
            HasState = true;
            if (_health == LinkHealth.Stalled)
            {
                _health = LinkHealth.Active;
                resumed = true;
                // Keys still held on the phone (TCP delivers any release that came meanwhile, in order).
                if (_lastKeyboard is { } keys) _keyboard.Apply(keys);
            }
            // submit_start: lock held, right before the driver call; submit = the call returned.
            if (Lab.LabLog.Active) Lab.LabLog.Record(Lab.LabLog.StageSubmitStart, s);
            _pad.Update(s);
        }
        if (Lab.LabLog.Active) Lab.LabLog.Record(Lab.LabLog.StageSubmit, s);
        if (resumed) Changed?.Invoke(this);
    }

    /// <summary>Releases everything when the phone goes silent (see <see cref="InputTimeoutMs"/>).</summary>
    private async Task WatchdogAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(100, token);
                bool stalled = false;
                lock (_inputLock)
                {
                    if (!HasState || _health != LinkHealth.Active || _pad is null) continue;
                    if (Environment.TickCount64 - _lastStateTicks < InputTimeoutMs) continue;
                    _health = LinkHealth.Stalled;
                    Stalls++;
                    _pad.Update(default);
                    _keyboard.ReleaseAll();
                    stalled = true;
                }
                if (stalled)
                {
                    Log.Write($"Nessun segnale da {InputTimeoutMs} ms, comandi rilasciati: {Describe()}");
                    Changed?.Invoke(this);
                }
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { }
    }

    private void OnFeedback(byte largeMotor, byte smallMotor, byte led)
    {
        // 0-3 are XInput slots; backends without player numbers (uinput) send 255.
        if (led < 16) PlayerIndex = led;
        Changed?.Invoke(this);
        var packet = Protocol.Frame(Protocol.TypeFeedback, [largeMotor, smallMotor, led]);
        if (_handshakeDone) _ = SendAsync(packet);
        else _pendingFeedback = packet;
    }

    /// <summary>Asks the app to switch to a controller layout (a LayoutPreset name); other apps never get it.</summary>
    public void SendLayout(string name)
    {
        if (IsMobilepad && _handshakeDone && name.Length is > 0 and < 64)
            _ = SendAsync(Protocol.Frame(Protocol.TypeLayout, System.Text.Encoding.UTF8.GetBytes(name)));
    }

    private async Task SendAsync(byte[] packet)
    {
        await _sendLock.WaitAsync();
        try { await _stream.WriteAsync(packet, _cts.Token); }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }
        finally { _sendLock.Release(); }
    }

    private async Task<PhoneMessage?> ReadMessageAsync(CancellationToken token)
    {
        var lengthBytes = new byte[2];
        if (!await ReadExactlyAsync(lengthBytes, token)) return null;
        int length = BinaryPrimitives.ReadUInt16LittleEndian(lengthBytes);
        if (length < Protocol.RxHeaderSize) throw new IOException(L.T($"pacchetto non valido ({length})", $"invalid packet ({length})", $"数据包无效（{length}）", $"封包無效（{length}）", $"無効なパケット（{length}）"));
        var packet = new byte[length];
        lengthBytes.CopyTo(packet, 0);
        if (!await ReadExactlyAsync(packet.AsMemory(2), token)) return null;
        return Protocol.TryParse(packet, out var message) ? message : null;
    }

    private async Task<bool> ReadExactlyAsync(Memory<byte> buffer, CancellationToken token)
    {
        try
        {
            await _stream.ReadExactlyAsync(buffer, token);
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_cts.IsCancellationRequested) return;
        _cts.Cancel();
        _health = LinkHealth.Closed;
        lock (_inputLock)
        {
            _keyboard.ReleaseAll();
            try { _pad?.Dispose(); } catch { /* already gone */ }
        }
        _udp?.Dispose();
        _tcp.Dispose();
    }
}

/// <summary>What the companion knows about one phone's link (docs/CONTRATO-CONEXAO.md).</summary>
public enum LinkHealth
{
    /// <summary>TCP accepted, hello not answered yet.</summary>
    Handshake,
    /// <summary>States arriving (or none yet since the handshake).</summary>
    Active,
    /// <summary>No state for <see cref="PhoneSession.InputTimeoutMs"/>: pad and keys released, session kept.</summary>
    Stalled,
    /// <summary>Session over: pad removed.</summary>
    Closed,
}
