using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

namespace Mobilepad.Companion;

/// <summary>
/// The cable without USB debugging: asks the phone for Android's accessory mode, in which Android itself
/// offers to open Mobilepad, and carries the app's connections to this companion's port. Linux only:
/// on Windows the phone belongs to the file-transfer driver, which does not let this request through.
/// </summary>
public sealed class AccessoryBridge : IDisposable
{
    private const ushort Google = 0x18D1;
    private const byte GetProtocol = 51, SendString = 52, Start = 53;

    /// <summary>A phone ready over ADB shows up there within this time: it is then left as it is.</summary>
    private const int SettleMs = 5_000;
    /// <summary>With no app answering for this long after the request, the phone goes back to file transfer.</summary>
    private const int AcceptMs = 60_000;
    /// <summary>A phone changes its address when it changes mode: only absent for longer is it unplugged.</summary>
    private const int UnpluggedMs = 6_000;

    private readonly int _port;
    private readonly Func<IReadOnlyCollection<string>> _overAdb;
    private readonly bool _always;
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<string, Plug> _plugs = [];
    private readonly Thread? _thread;

    private sealed class Plug
    {
        public long FirstSeen, LastSeen;
        public bool Asked;
        public Link? Link;
        public bool NoAccess;
        public string? Serial;
    }

    /// <summary>What to tell the player; "" when there is nothing about the direct cable.</summary>
    public string Status { get; private set; } = "";
    public event Action? StatusChanged;

    /// <param name="overAdb">Serials that already work through ADB.</param>
    /// <param name="always">Prefer the direct cable even to a working ADB.</param>
    public AccessoryBridge(int port, Func<IReadOnlyCollection<string>> overAdb, bool always = false)
    {
        _port = port;
        _overAdb = overAdb;
        _always = always;
        if (!OperatingSystem.IsLinux()) return;
        _thread = new Thread(Watch) { IsBackground = true, Name = "cable-watch" };
        _thread.Start();
    }

    private void Watch()
    {
        nint context;
        try { if (Usb.libusb_init(out context) < 0) return; }
        catch (DllNotFoundException) { Log.Write("libusb-1.0: not found, no direct cable"); return; }
        while (!_cts.IsCancellationRequested)
        {
            try { Look(context); }
            catch (Exception e) { Log.Write($"USB: {e.Message}"); }
            _cts.Token.WaitHandle.WaitOne(1000);
        }
        // The phone goes back to charging and file transfer with the companion closed.
        foreach (var plug in _plugs.Values) plug.Link?.End(giveBack: true);
        Usb.libusb_exit(context);
    }

    private void Look(nint context)
    {
        long now = Environment.TickCount64;
        nint count = Usb.libusb_get_device_list(context, out nint list);
        if (count < 0) return;
        try
        {
            for (int i = 0; i < count; i++)
            {
                nint device = Marshal.ReadIntPtr(list, i * nint.Size);
                if (Usb.libusb_get_device_descriptor(device, out var about) < 0) continue;
                bool accessory = about.Vendor == Google && about.Product is 0x2D00 or 0x2D01;
                if (!accessory && !LooksLikePhone(device)) continue;
                string place = Place(device);
                if (!_plugs.TryGetValue(place, out var plug)) _plugs[place] = plug = new Plug { FirstSeen = now };
                plug.LastSeen = now;
                if (accessory) Serve(device, plug);
                else if (!plug.Asked && now - plug.FirstSeen >= SettleMs) Ask(device, about, plug);
            }
        }
        finally { Usb.libusb_free_device_list(list, 1); }

        foreach (var (place, plug) in _plugs.ToList())
        {
            if (plug.Link is { Ended: true }) plug.Link = null;
            if (plug.Link is { } link && !link.EverAnswered && now - link.Since > AcceptMs)
            {
                Log.Write(L.T("Cavo: nessuna risposta dal telefono, torna al trasferimento file", "Cable: no answer from the phone, back to file transfer", "数据线：手机没有响应，恢复文件传输", "傳輸線：手機沒有回應，恢復檔案傳輸", "ケーブル：応答がないためファイル転送に戻します", "Cabo: o celular não respondeu, voltou para a transferência de arquivos"));
                link.End(giveBack: true);
            }
            if (now - plug.LastSeen > UnpluggedMs) { plug.Link?.End(giveBack: false); _plugs.Remove(place); }
        }
        Tell();
    }

    private void Tell()
    {
        string status = _plugs.Values.Any(p => p.Link is { Answering: true })
            ? L.T("USB pronto → nell'app tocca \"Gioca\"", "USB ready → tap \"Play\" in the app", "USB 已就绪 → 在应用中点按“开始”", "USB 已就緒 → 在 App 中點按「開始」", "USB 準備完了 → アプリで「プレイ」をタップ", "USB pronto → toque em \"Jogar\" no app")
            : _plugs.Values.Any(p => p.Link is not null)
            ? L.T("USB: apri Mobilepad sul telefono e tocca OK", "USB: open Mobilepad on the phone and tap OK", "USB：在手机上打开 Mobilepad 并点按“确定”", "USB：在手機上開啟 Mobilepad 並點按「確定」", "USB：スマホで Mobilepad を開き、OK をタップしてください", "USB: abra o Mobilepad no celular e toque em OK")
            : _plugs.Values.Any(p => p.NoAccess)
            ? L.T("USB: manca il permesso, reinstalla la regola udev (guida)", "USB: no permission, install the udev rule again (guide)", "USB：没有权限，请重新安装 udev 规则（见指南）", "USB：沒有權限，請重新安裝 udev 規則（見指南）", "USB：権限がありません。udev ルールを再インストールしてください（ガイド参照）", "USB: sem permissão, instale de novo a regra udev (veja o guia)")
            : "";
        if (status == Status) return;
        Status = status;
        StatusChanged?.Invoke();
    }

    /// <summary>Bus and ports: the same socket of the computer, whatever the phone is at the moment.</summary>
    private static string Place(nint device)
    {
        var ports = new byte[8];
        int n = Usb.libusb_get_port_numbers(device, ports, ports.Length);
        return $"{Usb.libusb_get_bus_number(device)}-{string.Join('.', ports.Take(Math.Max(n, 0)))}";
    }

    /// <summary>Offers file or photo transfer (class 6), or ADB: read from what the system already knows, without opening it.</summary>
    private static bool LooksLikePhone(nint device)
    {
        if (Usb.libusb_get_active_config_descriptor(device, out nint config) < 0) return false;
        try
        {
            var c = Marshal.PtrToStructure<Usb.Config>(config);
            for (int i = 0; i < c.InterfaceCount; i++)
            {
                var one = Marshal.PtrToStructure<Usb.Interface>(c.Interfaces + i * Marshal.SizeOf<Usb.Interface>());
                if (one.Count < 1) continue;
                var alt = Marshal.PtrToStructure<Usb.InterfaceAlt>(one.Alts);
                if (alt is { Class: 6, SubClass: 1 } or { Class: 0xFF, SubClass: 0x42, Protocol: 1 }) return true;
            }
            return false;
        }
        finally { Usb.libusb_free_config_descriptor(config); }
    }

    /// <summary>Once per plug: a phone whose owner said no, or that does not know the mode, is left alone.</summary>
    private void Ask(nint device, Usb.Device about, Plug plug)
    {
        bool overAdb() => !_always && plug.Serial is { } serial && _overAdb().Contains(serial);
        // Without touching the phone: it may be sending the game's input over ADB. Looked at again later, as ADB may go away.
        if (overAdb()) return;
        int opened = Usb.libusb_open(device, out nint handle);
        if (opened < 0) { plug.NoAccess = opened == Usb.ErrorAccess; return; }
        plug.NoAccess = false;
        try
        {
            var text = new byte[256];
            int n = about.Serial == 0 ? 0 : Usb.libusb_get_string_descriptor_ascii(handle, about.Serial, text, text.Length);
            plug.Serial = Encoding.ASCII.GetString(text, 0, Math.Max(n, 0));
            if (overAdb()) return;
            plug.Asked = true;
            var version = new byte[2];
            if (Usb.libusb_control_transfer(handle, 0xC0, GetProtocol, 0, 0, version, 2, 1000) < 2 || version[0] + version[1] == 0) return;
            // Android shows the third one: "Open Mobilepad to handle PC?".
            string[] who = ["Mobilepad", "Companion", "PC", "1", "https://github.com/pedropasinn/Mobilepad/releases", "1"];
            for (ushort i = 0; i < who.Length; i++)
            {
                var bytes = Encoding.UTF8.GetBytes(who[i] + "\0");
                if (Usb.libusb_control_transfer(handle, 0x40, SendString, 0, i, bytes, (ushort)bytes.Length, 1000) < 0) return;
            }
            Usb.libusb_control_transfer(handle, 0x40, Start, 0, 0, [], 0, 1000);
            Log.Write(L.T("Cavo: sul telefono, apri Mobilepad e tocca OK", "Cable: on the phone, open Mobilepad and tap OK", "数据线：请在手机上打开 Mobilepad 并点按“确定”", "傳輸線：請在手機上開啟 Mobilepad 並點按「確定」", "ケーブル：スマホで Mobilepad を開き、OK をタップしてください", "Cabo: no celular, abra o Mobilepad e toque em OK"));
        }
        finally { Usb.libusb_close(handle); }
    }

    private void Serve(nint device, Plug plug)
    {
        if (plug.Link is not null) return;
        plug.Asked = true;
        int opened = Usb.libusb_open(device, out nint handle);
        if (opened < 0) { plug.NoAccess = opened == Usb.ErrorAccess; return; }
        plug.NoAccess = false;
        if (Usb.libusb_claim_interface(handle, 0) < 0 || Endpoints(device) is not { } ends) { Usb.libusb_close(handle); return; }
        plug.Link = new Link(handle, ends.In, ends.Out, _port);
    }

    private static (byte In, byte Out)? Endpoints(nint device)
    {
        if (Usb.libusb_get_active_config_descriptor(device, out nint config) < 0) return null;
        try
        {
            var c = Marshal.PtrToStructure<Usb.Config>(config);
            var alt = Marshal.PtrToStructure<Usb.InterfaceAlt>(Marshal.PtrToStructure<Usb.Interface>(c.Interfaces).Alts);
            byte input = 0, output = 0;
            for (int i = 0; i < alt.EndpointCount; i++)
            {
                byte address = Marshal.PtrToStructure<Usb.Endpoint>(alt.Endpoints + i * Marshal.SizeOf<Usb.Endpoint>()).Address;
                if ((address & 0x80) != 0) input = address; else output = address;
            }
            return input != 0 && output != 0 ? (input, output) : null;
        }
        finally { Usb.libusb_free_config_descriptor(config); }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _thread?.Join(3000);
    }

    /// <summary>One phone in accessory mode, until the cable leaves.</summary>
    private sealed class Link
    {
        private const int PingMs = 500, SilentMs = 2_000;

        private readonly nint _handle;
        private readonly byte _in, _out;
        private readonly int _port;
        private readonly ConcurrentDictionary<byte, TcpClient> _connections = new();
        private readonly object _write = new();
        private readonly Thread _reader, _pinger;
        private volatile bool _ended;
        private volatile bool _gone;
        private long _answered;

        public long Since { get; } = Environment.TickCount64;
        public bool EverAnswered => Interlocked.Read(ref _answered) != 0;
        /// <summary>The app is open and listening at the other end.</summary>
        public bool Answering => !_ended && EverAnswered && Environment.TickCount64 - Interlocked.Read(ref _answered) < SilentMs;
        public bool Ended { get; private set; }

        public Link(nint handle, byte input, byte output, int port)
        {
            (_handle, _in, _out, _port) = (handle, input, output, port);
            _reader = new Thread(ReadLoop) { IsBackground = true, Name = "cable-read", Priority = ThreadPriority.Highest };
            _pinger = new Thread(PingLoop) { IsBackground = true, Name = "cable-ping" };
            _reader.Start();
            _pinger.Start();
        }

        private bool Send(byte type, byte connection, ReadOnlySpan<byte> data = default)
        {
            var frame = CableFrames.Frame(type, connection, data);
            lock (_write)
            {
                if (_ended) return false;
                int result = Usb.libusb_bulk_transfer(_handle, _out, frame, frame.Length, out int sent, 1000);
                if (result == Usb.ErrorNoDevice) _ended = _gone = true;
                return result == 0 && sent == frame.Length;
            }
        }

        private void PingLoop()
        {
            while (!_ended)
            {
                Send(CableFrames.Ping, 0);
                if (!Answering) CloseAll();
                Thread.Sleep(PingMs);
            }
        }

        private void ReadLoop()
        {
            var buffer = new byte[16384];
            while (!_ended)
            {
                int result = Usb.libusb_bulk_transfer(_handle, _in, buffer, buffer.Length, out int count, 500);
                if (result == Usb.ErrorNoDevice) { _ended = _gone = true; break; }
                if (result < 0 && result != Usb.ErrorTimeout) { Thread.Sleep(100); continue; }
                foreach (var (type, id, data) in CableFrames.Read(buffer, count))
                {
                    Interlocked.Exchange(ref _answered, Environment.TickCount64);
                    switch (type)
                    {
                        case CableFrames.Open: Connect(id); break;
                        case CableFrames.Close: Drop(id); break;
                        case CableFrames.Data when _connections.TryGetValue(id, out var client):
                            try { client.GetStream().Write(data); }
                            catch (Exception e) when (e is IOException or InvalidOperationException) { Drop(id); }
                            break;
                    }
                }
            }
            CloseAll();
            _pinger.Join();
            Usb.libusb_close(_handle);
            Ended = true;
        }

        private void Connect(byte id)
        {
            Drop(id);
            var client = new TcpClient(AddressFamily.InterNetwork) { NoDelay = true };
            try { client.Connect(IPAddress.Loopback, _port); }
            catch (SocketException) { client.Dispose(); Send(CableFrames.Close, id); return; }
            _connections[id] = client;
            new Thread(() =>
            {
                var buffer = new byte[CableFrames.MaxData];
                try
                {
                    var stream = client.GetStream();
                    int n;
                    while ((n = stream.Read(buffer)) > 0 && Send(CableFrames.Data, id, buffer.AsSpan(0, n))) { }
                }
                catch (Exception e) when (e is IOException or InvalidOperationException) { }
                // Only if it is still this one: the number may have been used again.
                if (_connections.TryRemove(new KeyValuePair<byte, TcpClient>(id, client))) Send(CableFrames.Close, id);
                client.Dispose();
            }) { IsBackground = true, Name = "cable-tcp" }.Start();
        }

        private void Drop(byte id) { if (_connections.TryRemove(id, out var client)) client.Dispose(); }

        private void CloseAll() { foreach (var id in _connections.Keys) Drop(id); }

        /// <param name="giveBack">Resets the phone's USB, which returns to charging and file transfer.</param>
        public void End(bool giveBack)
        {
            lock (_write)
            {
                // "Not found" is the expected answer: the phone came back as another device.
                if (giveBack && !_gone && !_ended) Usb.libusb_reset_device(_handle);
                _ended = true;
            }
            _reader.Join(2000);
        }
    }

    /// <summary>The few libusb-1.0 calls needed; the library comes with practically every distribution.</summary>
    private static class Usb
    {
        public const int ErrorAccess = -3, ErrorNoDevice = -4, ErrorTimeout = -7;
        private const string Library = "libusb-1.0.so.0";

        [StructLayout(LayoutKind.Sequential)]
        public struct Device
        {
            public byte Length, Type;
            public ushort UsbVersion;
            public byte Class, SubClass, Protocol, MaxPacket;
            public ushort Vendor, Product, Release;
            public byte Manufacturer, Name, Serial, Configurations;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Config
        {
            public byte Length, Type;
            public ushort TotalLength;
            public byte InterfaceCount, Value, Name, Attributes, MaxPower;
            public nint Interfaces, Extra;
            public int ExtraLength;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Interface { public nint Alts; public int Count; }

        [StructLayout(LayoutKind.Sequential)]
        public struct InterfaceAlt
        {
            public byte Length, Type, Number, Alternate, EndpointCount, Class, SubClass, Protocol, Name;
            public nint Endpoints, Extra;
            public int ExtraLength;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct Endpoint
        {
            public byte Length, Type, Address, Attributes;
            public ushort MaxPacket;
            public byte Interval, Refresh, SynchAddress;
            public nint Extra;
            public int ExtraLength;
        }

        [DllImport(Library)] public static extern int libusb_init(out nint context);
        [DllImport(Library)] public static extern void libusb_exit(nint context);
        [DllImport(Library)] public static extern nint libusb_get_device_list(nint context, out nint list);
        [DllImport(Library)] public static extern void libusb_free_device_list(nint list, int unref);
        [DllImport(Library)] public static extern int libusb_get_device_descriptor(nint device, out Device descriptor);
        [DllImport(Library)] public static extern int libusb_get_active_config_descriptor(nint device, out nint config);
        [DllImport(Library)] public static extern void libusb_free_config_descriptor(nint config);
        [DllImport(Library)] public static extern byte libusb_get_bus_number(nint device);
        [DllImport(Library)] public static extern int libusb_get_port_numbers(nint device, byte[] ports, int length);
        [DllImport(Library)] public static extern int libusb_open(nint device, out nint handle);
        [DllImport(Library)] public static extern void libusb_close(nint handle);
        [DllImport(Library)] public static extern int libusb_claim_interface(nint handle, int number);
        [DllImport(Library)] public static extern int libusb_reset_device(nint handle);
        [DllImport(Library)] public static extern int libusb_get_string_descriptor_ascii(nint handle, byte index, byte[] data, int length);
        [DllImport(Library)] public static extern int libusb_control_transfer(nint handle, byte requestType, byte request, ushort value, ushort index, byte[] data, ushort length, uint timeout);
        [DllImport(Library)] public static extern int libusb_bulk_transfer(nint handle, byte endpoint, byte[] data, int length, out int transferred, uint timeout);
    }
}
