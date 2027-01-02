using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Mobilepad.Companion;

/// <summary>
/// The companion is for phones at home, and its protocol has neither password nor encryption. A computer
/// with a public address (common with IPv6) would otherwise answer the whole internet.
/// </summary>
public static class LocalNetwork
{
    public static bool Contains(IPAddress address) => IsPrivate(address) || OwnNetworks().Any(n => SameNetwork(address, n.Address, n.Prefix));

    /// <summary>Addresses that do not come from the internet, whatever this computer's own.</summary>
    public static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetworkV6) return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
        var b = address.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) ||
               (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and <= 127); // the last one: VPNs such as Tailscale
    }

    /// <summary>A phone on this Wi‑Fi that got a public address (IPv6, some campuses) shares the network's prefix.</summary>
    public static bool SameNetwork(IPAddress address, IPAddress own, int prefix)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != own.AddressFamily || prefix <= 0) return false;
        byte[] a = address.GetAddressBytes(), b = own.GetAddressBytes();
        if (prefix > a.Length * 8) return false;
        for (int i = 0; i < prefix; i++)
            if (((a[i / 8] ^ b[i / 8]) & (0x80 >> (i % 8))) != 0) return false;
        return true;
    }

    private static IEnumerable<(IPAddress Address, int Prefix)> OwnNetworks()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => (a.Address, a.PrefixLength)).ToList();
        }
        catch (NetworkInformationException) { return []; }
    }
}

/// <summary>Where the companion listens and how it tells one caller from another. Tests put everything on the loopback.</summary>
public class CompanionNetwork
{
    /// <summary>Null is every address of the computer, IPv6 included.</summary>
    public virtual IPAddress? ListenOn => null;

    public virtual int DiscoveryPort => CompanionServer.DiscoveryPort;

    /// <summary>Through the cable: adb and the accessory bridge both arrive as this computer itself.</summary>
    public virtual bool IsCable(IPAddress address) => IPAddress.IsLoopback(address);

    public virtual bool IsLocal(IPAddress address) => LocalNetwork.Contains(address);

    public virtual ValueTask<TcpClient> AcceptAsync(TcpListener listener, CancellationToken token) => listener.AcceptTcpClientAsync(token);
}
