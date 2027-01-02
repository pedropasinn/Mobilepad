using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Mobilepad.Companion;

/// <summary>Accepts phones over Wi-Fi and USB (adb reverse) and gives each one a virtual pad.</summary>
public sealed class CompanionServer : IDisposable
{
    public const int PreferredPort = 47800;

    private readonly IPlatform _platform;
    private readonly TcpListener _listener;
    private readonly ConcurrentDictionary<PhoneSession, byte> _sessions = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly PadParking _parking;
    private readonly PlayerSlots _slots;
    private readonly KeyboardAccess _keyboard;
    private readonly CompanionNetwork _network;

    /// <summary>Connections at a time, over the network: far above any party, and a limit for whoever floods the port.</summary>
    public const int MaxSessions = 16;

    /// <summary>Of those, from one address: a single device must not take everybody's place.</summary>
    public const int MaxPerAddress = 4;

    /// <summary>
    /// How long, by default, the pad of a phone that dropped without a goodbye waits for it to come back,
    /// neutral: long enough for a loose cable or a phone that switched its USB mode to come back without
    /// the player vanishing from the game.
    /// </summary>
    public const int ReconnectHoldSeconds = 60;

    /// <summary>How long a dropped phone's pad waits for it (<see cref="ReconnectHoldSeconds"/> unless set).</summary>
    public TimeSpan ReconnectHold => _parking.Hold;

    /// <summary>Pads kept for phones that dropped and may come back (neutral, still plugged in).</summary>
    public int ParkedPads => _parking.Count;

    public int Port { get; }
    public event Action? SessionsChanged;
    public IReadOnlyCollection<PhoneSession> Sessions => _sessions.Keys.ToList();

    /// <param name="preferredPort">0 binds a free port (the latency bench, so it never takes the real companion's).</param>
    /// <param name="discovery">Answer LAN discovery broadcasts.</param>
    /// <param name="reconnectHold">How long a dropped phone's pad waits for it; null is <see cref="ReconnectHoldSeconds"/>.</param>
    /// <param name="slots">Player slots per phone; null keeps them in memory (the bench, tests).</param>
    /// <param name="keyboard">Phones that may press keys; null allows the cable and asks for the others.</param>
    /// <param name="network">Null is the real one; tests stay on the loopback.</param>
    public CompanionServer(IPlatform platform, int preferredPort = PreferredPort, bool discovery = true, TimeSpan? reconnectHold = null, PlayerSlots? slots = null, KeyboardAccess? keyboard = null, CompanionNetwork? network = null)
    {
        _platform = platform;
        _parking = new PadParking(reconnectHold ?? TimeSpan.FromSeconds(ReconnectHoldSeconds));
        _slots = slots ?? new PlayerSlots(null);
        _keyboard = keyboard ?? new KeyboardAccess();
        _network = network ?? new CompanionNetwork();
        _listener = Bind(preferredPort) ?? Bind(0)!;
        _parking.Changed += () => SessionsChanged?.Invoke();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptLoopAsync();
        _ = LayoutRequestLoopAsync();
        if (discovery) _ = DiscoveryLoopAsync();
    }

    public const int DiscoveryPort = 47801;

    /// <summary>Where discovery answers; null when it is off or the port is taken.</summary>
    public IPEndPoint? DiscoveryEndPoint { get; private set; }

    /** Answers "MBP-DISCOVER" broadcasts from the app with "MBP-HERE <port> <name>". */
    private async Task DiscoveryLoopAsync()
    {
        UdpClient udp;
        try
        {
            udp = new UdpClient(new IPEndPoint(_network.ListenOn ?? IPAddress.Any, _network.DiscoveryPort));
        }
        catch (SocketException e)
        {
            Log.Write(L.T($"Ricerca LAN non disponibile: {e.Message}", $"LAN search unavailable: {e.Message}", $"局域网搜索不可用：{e.Message}", $"區域網路搜尋無法使用：{e.Message}", $"LAN 検索は使えません：{e.Message}", $"Busca na rede indisponível: {e.Message}"));
            return;
        }
        using (udp)
        {
            DiscoveryEndPoint = (IPEndPoint)udp.Client.LocalEndPoint!;
            var answer = System.Text.Encoding.ASCII.GetBytes($"MBP-HERE {Port} {Environment.MachineName}");
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    var request = await udp.ReceiveAsync(_cts.Token);
                    if (!_network.IsLocal(request.RemoteEndPoint.Address)) continue;
                    if (System.Text.Encoding.ASCII.GetString(request.Buffer).StartsWith("MBP-DISCOVER"))
                        await udp.SendAsync(answer, request.RemoteEndPoint, _cts.Token);
                }
                catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
                catch (SocketException) { }
            }
        }
    }

    private string _layout = "";
    private DateTime _layoutAt = DateTime.MinValue;

    /// <summary>
    /// Scripts on this computer (a game launcher) choose the phone's layout by writing its name
    /// into <see cref="Launchers.LayoutRequestPath"/>: each new write goes to every connected
    /// phone. A file because it needs nothing but a shell redirect and works on every system.
    /// </summary>
    private async Task LayoutRequestLoopAsync()
    {
        string path = Launchers.LayoutRequestPath;
        DateTime seen = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(300, _cts.Token);
                if (!File.Exists(path)) continue;
                var written = File.GetLastWriteTimeUtc(path);
                if (written == seen) continue;
                seen = written;
                string name = File.ReadAllText(path).Trim();
                if (name.Length is 0 or >= 64) continue;
                _layout = name;
                _layoutAt = DateTime.UtcNow;
                foreach (var session in _sessions.Keys) session.SendLayout(name);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// TCP port of a companion already running on this computer, asked over its LAN discovery; null when
    /// there is none. A second copy would get a random port, which the QR code would then advertise and
    /// a firewall opened for the usual one would block.
    /// </summary>
    public static int? RunningPort(int timeoutMs = 400)
    {
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.ReceiveTimeout = timeoutMs;
            var request = System.Text.Encoding.ASCII.GetBytes("MBP-DISCOVER");
            udp.Send(request, request.Length, new IPEndPoint(IPAddress.Loopback, DiscoveryPort));
            var from = new IPEndPoint(IPAddress.Any, 0);
            return ParseDiscoveryAnswer(System.Text.Encoding.ASCII.GetString(udp.Receive(ref from)));
        }
        catch (SocketException)
        {
            return null;
        }
    }

    internal static int? ParseDiscoveryAnswer(string answer)
    {
        var parts = answer.Split(' ');
        return parts.Length >= 2 && parts[0] == "MBP-HERE" && int.TryParse(parts[1], out int port) && port is > 0 and < 65536 ? port : null;
    }

    /// <summary>What a second copy says instead of starting: where the running one listens.</summary>
    public static string AlreadyRunningMessage(int port) => L.T(
        $"Il companion è già in esecuzione su questo computer (porta {port}). Nell'app usa \"Cerca\" oppure inserisci l'indirizzo qui sotto.",
        $"The companion is already running on this computer (port {port}). In the app use \"Search\", or enter the address below.",
        $"伴侣程序已在这台电脑上运行（端口 {port}）。在应用中使用“搜索”，或输入下面的地址。",
        $"伴侶程式已在這台電腦上執行（連接埠 {port}）。在 App 中使用「搜尋」，或輸入下方的位址。",
        $"コンパニオンはこのコンピューターですでに実行中です（ポート {port}）。アプリで「検索」を使うか、下のアドレスを入力してください。", $"O companion já está aberto neste computador (porta {port}). No app, use \"Procurar\" ou digite o endereço abaixo.");

    /// <summary>
    /// Dual-stack when the system has IPv6, IPv4 only when it does not (IPv6 disabled in the kernel,
    /// some containers): before, that case left no listener and the companion failed at start.
    /// </summary>
    private TcpListener? Bind(int port)
    {
        if (_network.ListenOn is { } only)
        {
            var listener = new TcpListener(only, port);
            try { listener.Start(); return listener; }
            catch (SocketException) { return null; }
        }
        if (Socket.OSSupportsIPv6)
        {
            try
            {
                var listener = new TcpListener(IPAddress.IPv6Any, port);
                listener.Server.DualMode = true;
                listener.Start();
                return listener;
            }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                return null;
            }
            catch (SocketException)
            {
                // IPv6 announced but not usable: IPv4 below.
            }
        }
        try
        {
            var listener = new TcpListener(IPAddress.Any, port);
            listener.Start();
            return listener;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    /// <summary>Wait after the nth error in a row: 100 ms, twice as long each time, 5 s at most.</summary>
    internal static int AcceptRetryMs(int failures) => Math.Min(5000, 100 << Math.Clamp(failures - 1, 0, 6));

    private async Task AcceptLoopAsync()
    {
        int failures = 0;
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _network.AcceptAsync(_listener, _cts.Token);
                failures = 0;
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { return; }
            catch (SocketException e)
            {
                // A caller that gave up, or no file handles left: it passes, and until then a little patience.
                if (_cts.IsCancellationRequested) return;
                if (failures++ == 0)
                    Log.Write(L.T($"Connessione non accettata: {e.Message}. Riprovo", $"Connection not accepted: {e.Message}. Trying again", $"未能接受连接：{e.Message}。正在重试", $"未能接受連線：{e.Message}。正在重試", $"接続を受け付けられませんでした：{e.Message}。再試行します", $"Conexão não aceita: {e.Message}. Tentando de novo"));
                try { await Task.Delay(AcceptRetryMs(failures), _cts.Token); }
                catch (OperationCanceledException) { return; }
                continue;
            }

            PhoneSession session;
            try
            {
                if (!Accepts(client)) { client.Dispose(); continue; }
                session = new PhoneSession(client, _platform, _parking,
                s => _slots.Assign(s.DeviceId, _sessions.Keys.Where(o => o != s && o.Slot >= 0 && !(o.DeviceId == s.DeviceId && s.DeviceId != 0)).Select(o => o.Slot).ToList()), _keyboard, _network);
            }
            // Gone between being accepted and being looked at.
            catch (Exception e) when (e is SocketException or IOException or ObjectDisposedException or InvalidOperationException) { client.Dispose(); continue; }
            _sessions[session] = 0;
            // The same phone again while its old connection still looks open: that one is dead
            // (half-open after a Wi‑Fi drop) and must not keep its pad pressed. Closing it parks
            // the pad, which the new connection then takes over.
            session.Identified += s =>
            {
                foreach (var other in _sessions.Keys)
                {
                    if (other == s || !other.IsIdentified || other.DeviceId != s.DeviceId || s.DeviceId == 0) continue;
                    Log.Write(L.T($"Sostituita la connessione precedente di {other.Describe()}", $"Replaced the previous connection of {other.Describe()}",
                        $"已替换 {other.Describe()} 的旧连接", $"已取代 {other.Describe()} 的舊連線", $"{other.Describe()} の前の接続を置き換えました", $"Conexão anterior de {other.Describe()} substituída"));
                    other.End(L.T("sostituita da una nuova connessione", "replaced by a new connection", "被新连接取代", "被新連線取代", "新しい接続に置き換えられました", "substituída por uma nova conexão"));
                }
            };
            session.Changed += _ => SessionsChanged?.Invoke();
            // A phone that connects just after a script asked for a layout still gets it.
            session.Ready += s => { if (DateTime.UtcNow - _layoutAt < TimeSpan.FromSeconds(60)) s.SendLayout(_layout); };
            session.Closed += s =>
            {
                _sessions.TryRemove(s, out _);
                Lab.LabLog.Link("down", s.IsUsb ? "usb" : "wifi");
                Log.Write(L.T($"Disconnesso: {s.Describe()} ({s.EndReason})", $"Disconnected: {s.Describe()} ({s.EndReason})", $"已断开：{s.Describe()}（{s.EndReason}）", $"已中斷：{s.Describe()}（{s.EndReason}）", $"切断：{s.Describe()}（{s.EndReason}）", $"Desconectado: {s.Describe()} ({s.EndReason})"));
                SessionsChanged?.Invoke();
            };
            Log.Write(L.T($"Connessione da {session.Remote}", $"Connection from {session.Remote}", $"来自 {session.Remote} 的连接", $"來自 {session.Remote} 的連線", $"{session.Remote} から接続", $"Conexão de {session.Remote}"));
            Lab.LabLog.Link("up", session.IsUsb ? "usb" : "wifi");
            _ = session.RunAsync();
        }
    }

    private string? _lastRefused;

    private bool Accepts(TcpClient client)
    {
        var address = ((IPEndPoint)client.Client.RemoteEndPoint!).Address;
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (_network.IsCable(address)) return true;
        bool local = _network.IsLocal(address);
        var others = _sessions.Keys.Where(s => !s.IsUsb).ToList();
        if (local && others.Count < MaxSessions && others.Count(s => s.Remote.Address.Equals(address)) < MaxPerAddress) return true;
        // Once per address in a row: a flood must not fill the log.
        if (_lastRefused == address.ToString()) return false;
        _lastRefused = address.ToString();
        Log.Write(local
            ? L.T($"Connessione da {address} rifiutata: troppi telefoni", $"Connection from {address} refused: too many phones", $"已拒绝来自 {address} 的连接：手机过多", $"已拒絕來自 {address} 的連線：手機過多", $"{address} からの接続を拒否しました：電話が多すぎます", $"Conexão de {address} recusada: celulares demais")
            : L.T($"Connessione da {address} rifiutata: non è della rete locale", $"Connection from {address} refused: not on the local network", $"已拒绝来自 {address} 的连接：不在本地网络中", $"已拒絕來自 {address} 的連線：不在區域網路中", $"{address} からの接続を拒否しました：ローカルネットワークではありません", $"Conexão de {address} recusada: não é da rede local"));
        return false;
    }

    /// <summary>The phone whose macro tried to press a key and waits for a yes at the computer; null when none does.</summary>
    public PhoneSession? AskingForKeyboard => _sessions.Keys.Where(s => s.AsksForKeyboard).MinBy(s => s.Slot);

    /// <summary>
    /// Yes to <paramref name="session"/>, the phone the question was about. False, and nobody is allowed,
    /// when it left or no longer asks: the yes was not for whoever asks now.
    /// </summary>
    public bool AllowKeyboard(PhoneSession session)
    {
        if (!IsAsking(session)) return false;
        _keyboard.Allow(session.DeviceId);
        Log.Write(L.T($"Tastiera consentita a {session.Describe()}", $"Keyboard allowed for {session.Describe()}", $"已允许 {session.Describe()} 使用键盘", $"已允許 {session.Describe()} 使用鍵盤", $"{session.Describe()} にキーボードを許可しました", $"Teclado liberado para {session.Describe()}"));
        SessionsChanged?.Invoke();
        return true;
    }

    /// <summary>No to <paramref name="session"/>: it does not ask again until the companion is restarted.</summary>
    public bool RefuseKeyboard(PhoneSession session)
    {
        if (!IsAsking(session)) return false;
        _keyboard.Refuse(session.DeviceId);
        Log.Write(L.T($"Tastiera rifiutata a {session.Describe()}", $"Keyboard refused to {session.Describe()}", $"已拒绝 {session.Describe()} 使用键盘", $"已拒絕 {session.Describe()} 使用鍵盤", $"{session.Describe()} のキーボードを拒否しました", $"Teclado recusado para {session.Describe()}"));
        SessionsChanged?.Invoke();
        return true;
    }

    public bool IsAsking(PhoneSession session) => _sessions.ContainsKey(session) && session.AsksForKeyboard;

    /// <summary>Private IPv4 addresses of active network adapters, Wi-Fi/Ethernet first.</summary>
    public static List<string> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up &&
                        n.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel)
            .OrderBy(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? 0 :
                          n.NetworkInterfaceType == NetworkInterfaceType.Ethernet ? 1 : 2)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && IsPrivate(a.Address))
            .Select(a => a.Address.ToString())
            .Distinct()
            .ToList();

    private static bool IsPrivate(IPAddress address)
    {
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        foreach (var session in _sessions.Keys) session.Dispose();
        _parking.Dispose();
    }
}
