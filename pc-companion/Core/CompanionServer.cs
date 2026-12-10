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

    public int Port { get; }
    public event Action? SessionsChanged;
    public IReadOnlyCollection<PhoneSession> Sessions => _sessions.Keys.ToList();

    /// <param name="preferredPort">0 binds a free port (the latency bench, so it never takes the real companion's).</param>
    /// <param name="discovery">Answer LAN discovery broadcasts.</param>
    public CompanionServer(IPlatform platform, int preferredPort = PreferredPort, bool discovery = true)
    {
        _platform = platform;
        _listener = Bind(preferredPort) ?? Bind(0)!;
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptLoopAsync();
        _ = LayoutRequestLoopAsync();
        if (discovery) _ = DiscoveryLoopAsync();
    }

    public const int DiscoveryPort = 47801;

    /** Answers "MBP-DISCOVER" broadcasts from the app with "MBP-HERE <port> <name>". */
    private async Task DiscoveryLoopAsync()
    {
        UdpClient udp;
        try
        {
            udp = new UdpClient(new IPEndPoint(IPAddress.Any, DiscoveryPort));
        }
        catch (SocketException e)
        {
            Log.Write(L.T($"Ricerca LAN non disponibile: {e.Message}", $"LAN search unavailable: {e.Message}", $"局域网搜索不可用：{e.Message}", $"區域網路搜尋無法使用：{e.Message}", $"LAN 検索は使えません：{e.Message}"));
            return;
        }
        using (udp)
        {
            var answer = System.Text.Encoding.ASCII.GetBytes($"MBP-HERE {Port} {Environment.MachineName}");
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    var request = await udp.ReceiveAsync(_cts.Token);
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

    private static TcpListener? Bind(int port)
    {
        try
        {
            var listener = new TcpListener(IPAddress.IPv6Any, port);
            listener.Server.DualMode = true;
            listener.Start();
            return listener;
        }
        catch (SocketException)
        {
            return null;
        }
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException) { return; }

            var session = new PhoneSession(client, _platform);
            _sessions[session] = 0;
            session.Changed += _ => SessionsChanged?.Invoke();
            // A phone that connects just after a script asked for a layout still gets it.
            session.Ready += s => { if (DateTime.UtcNow - _layoutAt < TimeSpan.FromSeconds(60)) s.SendLayout(_layout); };
            session.Closed += s =>
            {
                _sessions.TryRemove(s, out _);
                Lab.LabLog.Link("down", s.IsUsb ? "usb" : "wifi");
                Log.Write($"Disconnesso: {s.Describe()}");
                SessionsChanged?.Invoke();
            };
            Log.Write(L.T($"Connessione da {session.Remote}", $"Connection from {session.Remote}", $"来自 {session.Remote} 的连接", $"來自 {session.Remote} 的連線", $"{session.Remote} から接続"));
            Lab.LabLog.Link("up", session.IsUsb ? "usb" : "wifi");
            _ = session.RunAsync();
        }
    }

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
    }
}
