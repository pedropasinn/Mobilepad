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
    private readonly PadParking? _parking;
    private System.Threading.Timer? _watchdog;
    private int _lastUdpSeq = -1;
    private byte[] _lastUdpPayload = [];
    private long _lastStateAt;
    private long _lastMessageAt = Environment.TickCount64;
    private volatile bool _goodbye;
    private volatile bool _stalled;
    private byte _led = 255;
    private int _rttTenths = 0xFFFF;
    private int _ticks;

    /// <summary>
    /// A Mobilepad phone repeats its state every 200 ms. After this long without one the link is
    /// taken as gone and the pad is set to neutral, so a held button or trigger cannot stay pressed
    /// in the game while the phone is unreachable (Wi‑Fi lost without a TCP close). The next state resumes.
    /// </summary>
    public const int StallMs = 1200;

    /// <summary>With no message at all for this long the session is closed (as the Switch sysmodule does).</summary>
    public const int DeadMs = 10_000;

    /// <summary>How long a new connection may take to say who it is.</summary>
    public const int HelloMs = 5000;

    /// <summary>The pad is neutral because no state arrived for <see cref="StallMs"/>.</summary>
    public bool Stalled => _stalled;

    /// <summary>Last control-channel round trip in ms, from the heartbeat echo; null until the phone answers one.</summary>
    public double? RttMs { get { int t = Volatile.Read(ref _rttTenths); return t == 0xFFFF ? null : t / 10.0; } }

    /// <summary>The pad was kept from an earlier connection of the same phone (same player slot).</summary>
    public bool Resumed { get; private set; }

    /// <summary>Raised once the hello is read (device id known), before the pad is created.</summary>
    public event Action<PhoneSession>? Identified;

    /// <summary>The hello has been read (<see cref="DeviceId"/> is valid).</summary>
    public bool IsIdentified { get; private set; }

    public IPEndPoint Remote { get; }
    private volatile MotionPreview? _motion;
    public MotionPreview? Motion => _motion;
    public bool IsUsb { get; }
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
    private UdpClient BindInputUdp()
    {
        for (int port = InputPortFirst; port < InputPortFirst + InputPortCount; port++)
        {
            try { return new UdpClient(new IPEndPoint(_listenOn, port)); }
            catch (System.Net.Sockets.SocketException) { }
        }
        return new UdpClient(new IPEndPoint(_listenOn, 0));
    }

    public event Action<PhoneSession>? Closed;
    public event Action<PhoneSession>? Changed;
    /// <summary>Raised once, after the handshake: the phone can be sent messages from here on.</summary>
    public event Action<PhoneSession>? Ready;

    private readonly Func<PhoneSession, int>? _slotFor;
    private readonly KeyboardAccess _keyboardAccess;
    private volatile bool _keyRefused;
    private readonly IPAddress _listenOn;

    /// <summary>A macro of this phone tried to press a key here and nobody has allowed it yet.</summary>
    public bool AsksForKeyboard => _keyRefused && _keyboardAccess.CanAllow(DeviceId) && !_keyboardAccess.Allows(DeviceId, IsUsb);
    private string? _endReason;

    /// <summary>Player slot (0 first), fixed per phone (<see cref="PlayerSlots"/>); -1 before the hello.</summary>
    public int Slot { get; private set; } = -1;

    /// <summary>Why the session ended, for the log: goodbye, no signal, replaced, or the connection closed.</summary>
    public string EndReason => _endReason ?? L.T("connessione chiusa", "connection closed", "连接已关闭", "連線已關閉", "接続が閉じられました", "conexão encerrada");

    /// <summary>Closes the session saying why (a newer connection of the same phone, for one).</summary>
    public void End(string reason)
    {
        _endReason ??= reason;
        Dispose();
    }

    /// <param name="slotFor">Gives the phone its player slot once its id is known; null puts every phone in slot 0.</param>
    public PhoneSession(TcpClient tcp, IPlatform platform, PadParking? parking = null, Func<PhoneSession, int>? slotFor = null, KeyboardAccess? keyboard = null, CompanionNetwork? network = null)
    {
        _keyboardAccess = keyboard ?? new KeyboardAccess();
        _parking = parking;
        _slotFor = slotFor;
        _tcp = tcp;
        _tcp.NoDelay = true;
        AckEverySegment(tcp.Client);
        _stream = tcp.GetStream();
        _platform = platform;
        _keyboard = platform.CreateKeyboard();
        var remote = (IPEndPoint)tcp.Client.RemoteEndPoint!;
        // The listener is dual-stack: IPv4 peers show up as ::ffff:a.b.c.d.
        Remote = remote.Address.IsIPv4MappedToIPv6 ? new IPEndPoint(remote.Address.MapToIPv4(), remote.Port) : remote;
        network ??= new CompanionNetwork();
        IsUsb = network.IsCable(Remote.Address);
        _listenOn = network.ListenOn ?? IPAddress.Any;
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

    /// <summary>For the log and the window. Only the end of the id: the whole of it is what lets a phone use the keyboard.</summary>
    public string Describe() =>
        $"{(IsUsb ? "USB" : Remote.Address.ToString())} · id …{DeviceId & 0xFFFF:X4}" +
        (Slot >= 0 ? L.T($" · posto {Slot + 1}", $" · slot {Slot + 1}", $" · 位置 {Slot + 1}", $" · 位置 {Slot + 1}", $" · スロット {Slot + 1}", $" · lugar {Slot + 1}") : "") +
        (PlayerIndex >= 0 ? L.T($" · giocatore {PlayerIndex + 1}", $" · player {PlayerIndex + 1}", $" · 玩家 {PlayerIndex + 1}", $" · 玩家 {PlayerIndex + 1}", $" · プレイヤー {PlayerIndex + 1}", $" · jogador {PlayerIndex + 1}") : "") +
        (IsMobilepad ? "" : L.T(" · app originale", " · original app", " · 原版应用", " · 原版 App", " · 元のアプリ", " · app original"));

    public async Task RunAsync()
    {
        try
        {
            // Whoever connects and says nothing (a port scan, a stuck phone) does not keep its place.
            using var silence = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
            silence.CancelAfter(HelloMs);
            var hello = await ReadMessageAsync(silence.Token);
            if (hello is not { Type: Protocol.TypeHello } || hello.Value.Payload.Length < 8)
                throw new IOException(L.T("handshake non valido", "invalid handshake", "握手无效", "握手無效", "無効なハンドシェイク", "início de conexão inválido"));
            var payload = hello.Value.Payload;
            DeviceId = BinaryPrimitives.ReadUInt64BigEndian(payload);
            IsMobilepad = payload.Length >= 11 && payload.AsSpan(8, 3).SequenceEqual(Protocol.ExtensionMagic);
            IsIdentified = true;
            // Someone plugged it into this computer: that is a yes.
            if (IsUsb) _keyboardAccess.Allow(DeviceId);
            // An older connection of this phone still open is a dead one: it gives its pad back here.
            Identified?.Invoke(this);

            var kept = _parking?.TakeOver(DeviceId, out _led);
            Resumed = kept is not null;
            if (kept is not null && _led < 16) PlayerIndex = _led;
            Slot = _slotFor?.Invoke(this) ?? 0;
            var pad = kept ?? _platform.CreatePad(Slot);
            lock (_cts)
            {
                if (!_cts.IsCancellationRequested) _pad = pad;
            }
            if (!ReferenceEquals(_pad, pad))
            {
                // Closed while the hello was being handled: Dispose did not see this pad.
                ReleasePad(pad);
                return;
            }
            _pad.Feedback += OnFeedback;

            // UDP only makes sense over the network; over USB (adb reverse) everything uses TCP.
            ushort udpPort = 0;
            if (!IsUsb)
            {
                _udp = BindInputUdp();
                udpPort = (ushort)((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
                StartUdpReceiver(_udp);
            }

            var reply = new List<byte>();
            reply.Add((byte)(udpPort & 0xFF));
            reply.Add((byte)(udpPort >> 8));
            reply.Add(_platform.OsCode);
            if (IsMobilepad)
            {
                reply.AddRange(Protocol.ExtensionMagic);
                reply.Add(Protocol.ExtensionVersion);
                if (_platform.OsCode == Protocol.OsLinux) reply.AddRange([(byte)'M', (byte)'P', 1]);
            }
            await SendAsync(Protocol.Frame(Protocol.TypeHello, reply.ToArray()));
            _handshakeDone = true;
            if (IsMobilepad) await SendAsync(Protocol.Frame(Protocol.TypeHostName, System.Text.Encoding.UTF8.GetBytes(Environment.MachineName)));
            // The pad may report LED/rumble before the reply is out: deliver it now.
            if (Interlocked.Exchange(ref _pendingFeedback, null) is { } pending) await SendAsync(pending);
            // A kept pad will not report its player LED again: tell the phone (no rumble).
            else if (Resumed && _led != 255) await SendAsync(Protocol.Frame(Protocol.TypeFeedback, [0, 0, _led]));
            _lastMessageAt = Environment.TickCount64;
            _watchdog = new System.Threading.Timer(_ => Watch(), null, WatchTickMs, WatchTickMs);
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
            Log.Write(L.T($"Controller virtuale: {e.Message}", $"Virtual controller: {e.Message}", $"虚拟控制器：{e.Message}", $"虛擬控制器：{e.Message}", $"仮想コントローラー：{e.Message}", $"Controle virtual: {e.Message}"));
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
            ThreadBoost.RaiseCurrentThread();
            try
            {
                var header = new byte[2];
                while (!_cts.IsCancellationRequested)
                {
                    _stream.ReadExactly(header);
                    int length = BinaryPrimitives.ReadUInt16LittleEndian(header);
                    if (length < Protocol.RxHeaderSize) throw new IOException(L.T($"pacchetto non valido ({length})", $"invalid packet ({length})", $"数据包无效（{length}）", $"封包無效（{length}）", $"無効なパケット（{length}）", $"pacote inválido ({length})"));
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

    /// <summary>
    /// States over Wi‑Fi, on their own raised thread with blocking receives, like the TCP channel
    /// (a thread-pool continuation waits behind a busy game). Ends when the socket is disposed.
    /// </summary>
    private void StartUdpReceiver(UdpClient udp)
    {
        new Thread(() =>
        {
            ThreadBoost.RaiseCurrentThread();
            var from = new IPEndPoint(IPAddress.Any, 0);
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    var buffer = udp.Receive(ref from);
                    // Accept states only from the phone that opened the TCP session.
                    var address = from.Address.IsIPv4MappedToIPv6 ? from.Address.MapToIPv4() : from.Address;
                    if (!address.Equals(Remote.Address)) continue;
                    if (!Protocol.TryParse(buffer, out var message)) continue;
                    // Anyone can write a sender's address on a datagram: what opens programs, presses keys or
                    // ends the session comes only over the connection.
                    if (message.Type is not (Protocol.TypeState or Protocol.TypeMotion)) continue;
                    // Datagrams can arrive out of order or twice: an older state must not undo a newer one.
                    if (message.Type == Protocol.TypeState)
                    {
                        if (Protocol.IsStale(_lastUdpSeq, message.Sequence)) { Interlocked.Increment(ref _staleDropped); continue; }
                        // The same datagram twice (same sequence, same state): nothing to apply.
                        if (message.Sequence == _lastUdpSeq && message.Payload.AsSpan().SequenceEqual(_lastUdpPayload)) { Interlocked.Increment(ref _staleDropped); continue; }
                        _lastUdpSeq = message.Sequence;
                        _lastUdpPayload = message.Payload;
                    }
                    Handle(message);
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
            }
        })
        {
            IsBackground = true,
            Name = "Mobilepad phone input (UDP)",
            Priority = ThreadPriority.Highest,
        }.Start();
    }

    private long _staleDropped;

    /// <summary>UDP states dropped: older than one already applied (reordered) or the same datagram again (duplicated).</summary>
    public long StaleDropped => Interlocked.Read(ref _staleDropped);

    private void Handle(PhoneMessage message)
    {
        _lastMessageAt = Environment.TickCount64;
        if (message.Type == Protocol.TypeHeartbeatEcho && message.Payload.Length >= 4)
        {
            uint sent = BinaryPrimitives.ReadUInt32LittleEndian(message.Payload);
            uint rtt = unchecked((uint)Environment.TickCount64 - sent);
            if (rtt < 60_000) Volatile.Write(ref _rttTenths, (int)Math.Min(0xFFFE, rtt * 10));
            return;
        }
        if (message.Type == Protocol.TypeGoodbye)
        {
            _goodbye = true;
            _endReason ??= L.T("il telefono ha chiuso la connessione", "the phone closed the connection", "手机关闭了连接", "手機關閉了連線", "電話が接続を閉じました", "o celular encerrou a conexão");
            return;
        }
        if (message.Type == Protocol.TypeKeyboard && IsMobilepad)
        {
            if (_keyboardAccess.Allows(DeviceId, IsUsb)) _keyboard.Apply(message.Payload);
            // Modifiers or keys down; a release alone asks for nothing.
            else if (!_keyRefused && message.Payload.Any(b => b != 0)) RefuseKey();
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
        if (IsMobilepad && message.Type is Protocol.TypeMotion or Protocol.TypeMotionPreview)
        {
            bool legacy = message.Type == Protocol.TypeMotion;
            if (legacy && _motion is { Legacy: false }) return;
            var sample = MotionPreview.Decode(message.Payload, legacy, Environment.TickCount64);
            if (sample is not null) _motion = sample;
            return;
        }
        if (message.Type != Protocol.TypeState || _pad is null) return;
        if (!ControllerState.TryDecode(message.Payload, out var s)) return;
        LastInput = DateTime.Now;
        State = s;
        HasState = true;
        _lastStateAt = Environment.TickCount64;
        bool resumed = _stalled;
        _stalled = false;
        // Lab stages recv/submit (labs/SPEC.md): one volatile read when no lab run is active.
        if (Lab.LabLog.Records(IsUsb)) Lab.LabLog.Record(Lab.LabLog.StageRecv, s);
        lock (_pad)
        {
            // A closing session (or one whose pad a newer connection took over) must not touch it.
            if (_cts.IsCancellationRequested) return;
            // submit_start: lock held, right before the driver call; submit = the call returned.
            if (Lab.LabLog.Records(IsUsb)) Lab.LabLog.Record(Lab.LabLog.StageSubmitStart, s);
            _pad.Update(s);
        }
        if (Lab.LabLog.Records(IsUsb)) Lab.LabLog.Record(Lab.LabLog.StageSubmit, s);
        if (resumed) Changed?.Invoke(this);
    }

    private void RefuseKey()
    {
        _keyRefused = true;
        Log.Write(_keyboardAccess.CanAllow(DeviceId)
            ? L.T($"Tasti da {Describe()} bloccati. Se è il tuo telefono: pulsante \"Consenti tastiera\" nella finestra, una connessione via cavo, oppure --keyboard all", $"Keys from {Describe()} blocked. If it is your phone: the \"Allow keyboard\" button in the window, one connection by cable, or --keyboard all", $"已阻止来自 {Describe()} 的按键。如果这是你的手机：点窗口中的“允许键盘”、用数据线连接一次，或使用 --keyboard all", $"已封鎖來自 {Describe()} 的按鍵。如果這是你的手機：點視窗中的「允許鍵盤」、用傳輸線連接一次，或使用 --keyboard all", $"{Describe()} からのキー入力をブロックしました。自分のスマホなら：ウィンドウの「キーボードを許可」、ケーブルで一度接続、または --keyboard all", $"Teclas de {Describe()} bloqueadas. Se o celular é seu: botão \"Liberar teclado\" na janela, uma conexão pelo cabo ou --keyboard all")
            : L.T($"Tasti da {Describe()} bloccati: qui sono accettati solo via cavo", $"Keys from {Describe()} blocked: here they are accepted by cable only", $"已阻止来自 {Describe()} 的按键：此处仅接受数据线连接", $"已封鎖來自 {Describe()} 的按鍵：此處僅接受傳輸線連接", $"{Describe()} からのキー入力をブロックしました：ケーブル接続のみ受け付けます", $"Teclas de {Describe()} bloqueadas: aqui só valem pelo cabo"));
        Changed?.Invoke(this);
    }

    private const int WatchTickMs = 100;

    /// <summary>Every 100 ms: heartbeat out, stalled link to neutral, dead link closed.</summary>
    private void Watch()
    {
        if (_cts.IsCancellationRequested) return;
        long now = Environment.TickCount64;
        if (IsMobilepad && now - _lastMessageAt > DeadMs)
        {
            Log.Write(L.T($"Nessun segnale da {Describe()} da {DeadMs / 1000} s", $"No signal from {Describe()} for {DeadMs / 1000} s",
                $"{DeadMs / 1000} 秒未收到 {Describe()} 的信号", $"{DeadMs / 1000} 秒未收到 {Describe()} 的訊號", $"{Describe()} から {DeadMs / 1000} 秒間信号がありません", $"Sem sinal de {Describe()} há {DeadMs / 1000} s"));
            End(L.T($"nessun segnale per {DeadMs / 1000} s", $"no signal for {DeadMs / 1000} s", $"{DeadMs / 1000} 秒无信号", $"{DeadMs / 1000} 秒無訊號", $"{DeadMs / 1000} 秒間信号なし", $"sem sinal há {DeadMs / 1000} s")); // closes the socket: RunAsync ends and reports Closed
            return;
        }
        // Only Mobilepad phones are known to repeat their state; the original app keeps its old behaviour.
        if (IsMobilepad && HasState && !_stalled && now - _lastStateAt > StallMs && _pad is { } pad)
        {
            _stalled = true;
            lock (pad)
            {
                if (_cts.IsCancellationRequested) return;
                pad.Update(default);
            }
            _keyboard.ReleaseAll();
            Log.Write(L.T($"Nessuno stato da {Describe()}: controller in posizione neutra", $"No state from {Describe()}: controller set to neutral",
                $"未收到 {Describe()} 的状态：控制器已归中", $"未收到 {Describe()} 的狀態：控制器已歸中", $"{Describe()} から状態が届きません：コントローラーをニュートラルにしました", $"Sem comandos de {Describe()}: controle posto em neutro"));
            Changed?.Invoke(this);
        }
        if (IsMobilepad && ++_ticks % (Protocol.HeartbeatMs / WatchTickMs) == 0)
        {
            var beat = new byte[7];
            BinaryPrimitives.WriteUInt32LittleEndian(beat, unchecked((uint)now));
            BinaryPrimitives.WriteUInt16LittleEndian(beat.AsSpan(4), (ushort)Volatile.Read(ref _rttTenths));
            beat[6] = _stalled ? Protocol.HeartbeatFlagStalled : (byte)0;
            _ = SendAsync(Protocol.Frame(Protocol.TypeHeartbeat, beat));
        }
    }

    private void OnFeedback(byte largeMotor, byte smallMotor, byte led)
    {
        // 0-3 are XInput slots; backends without player numbers (uinput) send 255.
        _led = led;
        if (led < 16) PlayerIndex = led;
        Changed?.Invoke(this);
        var packet = Protocol.Frame(Protocol.TypeFeedback, [largeMotor, smallMotor, led]);
        if (_handshakeDone) _ = SendAsync(packet);
        else _pendingFeedback = packet;
    }

    /// <summary>Sends the list of programs again, after it changed on this side.</summary>
    public void SendLaunchers()
    {
        if (IsMobilepad && _handshakeDone) _ = SendAsync(Protocol.Frame(Protocol.TypeLaunchList, Launchers.ListJson(Launchers.Load())));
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
        if (length < Protocol.RxHeaderSize) throw new IOException(L.T($"pacchetto non valido ({length})", $"invalid packet ({length})", $"数据包无效（{length}）", $"封包無效（{length}）", $"無効なパケット（{length}）", $"pacote inválido ({length})"));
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

    /// <summary>
    /// Closes the session. The pad is set to neutral first; it is unplugged when the phone said
    /// goodbye, otherwise kept for a while (<see cref="PadParking"/>) for the same phone to reconnect.
    /// </summary>
    public void Dispose()
    {
        lock (_cts)
        {
            if (_cts.IsCancellationRequested) return;
            _cts.Cancel();
        }
        _watchdog?.Dispose();
        _keyboard.ReleaseAll();
        if (_pad is { } pad)
        {
            pad.Feedback -= OnFeedback;
            ReleasePad(pad);
        }
        _udp?.Dispose();
        _tcp.Dispose();
    }

    private void ReleasePad(IVirtualPad pad)
    {
        try
        {
            lock (pad) pad.Update(default);
        }
        catch { /* already gone */ }
        if (!_goodbye && _parking is not null && IsIdentified && DeviceId != 0) _parking.Park(DeviceId, pad, _led);
        else try { pad.Dispose(); } catch { /* already gone */ }
    }
}
