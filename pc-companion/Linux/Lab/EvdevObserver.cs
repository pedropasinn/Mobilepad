using System.Runtime.InteropServices;

namespace Mobilepad.Companion.Lab;

/// <summary>
/// Stage <c>obs</c> on Linux: reads the controller from its evdev node (/dev/input/eventN), which is
/// what SDL, Steam and Wine read. USB and Wi-Fi: the companion's own uinput Xbox 360 pad (several
/// phones → the pad whose mark axis carries a fingerprint). Bluetooth: the phone as a HID gamepad
/// (android bt/HidDescriptor.kt), mapped back to the XUSB layout of the CSVs as WgiObserver does.
/// It sleeps until the kernel has something: every report is recorded (none is merged with the next), at
/// the time the kernel stamped on it, so neither this thread's turn on the CPU nor a core kept busy by
/// constant reading gets into the measurement.
/// </summary>
public sealed class EvdevObserver : ILabObserver
{
    private readonly Func<List<EvdevNode>> _find;
    private readonly Func<EvdevDevice, ControllerState> _map;
    private readonly string _mark;
    private readonly bool _byMark;
    private readonly List<EvdevDevice> _candidates = [];
    private EvdevDevice? _device;
    private long _nextSearch;
    private string _deviceText = "evdev (no controller found)";
    private LabRow[] _rows = [];
    private int _count, _quantum;
    private long _reports, _lastNs;
    private bool _present;
    private ControllerState _last;
    private volatile bool _run;
    private Thread? _thread;

    private EvdevObserver(Func<List<EvdevNode>> find, Func<EvdevDevice, ControllerState> map, string mark, bool byMark)
    {
        _find = find;
        _map = map;
        _mark = mark;
        _byMark = byMark;
    }

    public string Kind => "evdev";
    public string Device => _deviceText;
    public int Quantum => _quantum;
    public int Count => Volatile.Read(ref _count);
    /// <summary>Reports read; there is no polling, so no rate either.</summary>
    public long Polls => Interlocked.Read(ref _reports);
    public double PollHz => 0;

    /// <summary>The companion's uinput pad (USB and Wi-Fi links).</summary>
    public static EvdevObserver VirtualPad(string mark) => new(FindVirtualPads, MapXbox, mark, byMark: true);

    /// <summary>The phone as a Bluetooth HID gamepad.</summary>
    public static EvdevObserver Bluetooth() => new(() => FindBluetooth() is { } node ? [node] : [], MapHid, "", byMark: false);

    public void Start(int capacity)
    {
        _rows = new LabRow[Math.Max(1024, capacity)];
        _count = 0;
        _reports = 0;
        _lastNs = 0;
        _present = false;
        CloseAll();
        _nextSearch = 0;
        _run = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Mobilepad lab observer (evdev)" };
        _thread.Start();
    }

    public List<LabRow> Stop()
    {
        _run = false;
        _thread?.Join(1000);
        return _rows.Take(Count).ToList();
    }

    public void Dispose()
    {
        _run = false;
        _thread?.Join(1000);
        CloseAll();
    }

    private void Loop()
    {
        Record(LabTime.NowNs(), default, false, first: true);
        while (_run)
        {
            if (_device is null)
            {
                if (Find()) Record(LabTime.NowNs(), _map(_device!), true);
                else Thread.Sleep(2);
                continue;
            }
            var device = _device;
            if (!device.Wait(50)) continue;
            if (device.Drain(t => Record(t, _map(device), true))) continue;
            // Unplugged, or gone with the session: search again (reconnect tests).
            Record(LabTime.NowNs(), default, false);
            CloseAll();
        }
    }

    private void Record(long tNs, ControllerState state, bool present, bool first = false)
    {
        if (present) Interlocked.Increment(ref _reports);
        if (!first && present == _present && (!present || state == _last)) return;
        _present = present;
        _last = state;
        // The first row is read from this side's clock and the next ones carry the kernel's: keep them in order.
        _lastNs = tNs = Math.Max(tNs, _lastNs);
        if (_count >= _rows.Length) return;
        _rows[_count] = new LabRow(-1, Stages.Obs, tNs, state, present);
        Volatile.Write(ref _count, _count + 1);
    }

    private void CloseAll()
    {
        foreach (var d in _candidates) d.Dispose();
        _candidates.Clear();
        _device = null;
    }

    /// <summary>Opens the controller of this run; false while it is not there (yet).</summary>
    private bool Find()
    {
        // The node list changes on (re)connection; looking it up all the time would be wasteful.
        if (_candidates.Count == 0)
        {
            long now = Environment.TickCount64;
            if (now < _nextSearch) return false;
            _nextSearch = now + 20;
            foreach (var node in _find())
                if (EvdevDevice.TryOpen(node, out var opened, out _)) _candidates.Add(opened!);
        }
        // One candidate is taken as it is; with several, the one showing a fingerprint mark wins.
        for (int i = _candidates.Count - 1; i >= 0; i--)
        {
            var c = _candidates[i];
            if (!c.Drain())
            {
                c.Dispose();
                _candidates.RemoveAt(i);
                continue;
            }
            var s = _map(c);
            int value = _mark == "ry" ? s.RightY : s.RightX;
            if (_candidates.Count > 1 && _byMark && Fingerprint.DecodeModulo(value) < 0) continue;
            _device = c;
            foreach (var other in _candidates.Where(o => o != c)) other.Dispose();
            _candidates.Clear();
            _candidates.Add(c);
            _quantum = c.StickQuantum(_byMark ? [AbsX, AbsY, AbsRx, AbsRy] : [AbsX, AbsY, AbsZ, AbsRz]);
            _deviceText = $"{c.Node.Name} ({c.Node.Path}, {c.Node.Vendor:X4}:{c.Node.Product:X4})";
            return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- discovery

    private const ushort AbsX = 0x00, AbsY = 0x01, AbsZ = 0x02, AbsRx = 0x03, AbsRy = 0x04, AbsRz = 0x05;
    private const ushort AbsGas = 0x09, AbsBrake = 0x0A, AbsHat0X = 0x10, AbsHat0Y = 0x11;

    /// <summary>Xbox 360 pads made through uinput (under /sys/devices/virtual): the companion's own.</summary>
    public static List<EvdevNode> FindVirtualPads() =>
        EvdevNode.All().Where(n => n.Virtual && n.Vendor == 0x045E && n.Product == 0x028E).ToList();

    /// <summary>A Bluetooth joystick that is not an Xbox pad; one named "Mobilepad" is preferred.</summary>
    public static EvdevNode? FindBluetooth()
    {
        var all = EvdevNode.All().Where(n => n.Joystick && !n.Virtual && n.Bus == 0x05 && !(n.Vendor == 0x045E && n.Product == 0x028E)).ToList();
        return all.FirstOrDefault(n => n.Name.Contains("Mobilepad", StringComparison.OrdinalIgnoreCase)) ?? all.FirstOrDefault();
    }

    /// <summary>Why the virtual pad cannot be read, or null when it can.</summary>
    public static string? VirtualPadProblem()
    {
        var pads = FindVirtualPads();
        if (pads.Count == 0)
            return L.T("Il controller virtuale non c'è ancora: collega il telefono nell'app.", "The virtual controller is not there yet: connect the phone in the app.",
                "虚拟手柄尚未出现：请在应用中连接手机。", "虛擬手把尚未出現：請在 App 中連接手機。", "仮想コントローラーがまだありません：アプリでスマホを接続してください。", "O controle virtual ainda não existe: conecte o celular pelo app.");
        foreach (var pad in pads)
        {
            if (EvdevDevice.TryOpen(pad, out var d, out var error))
            {
                d!.Dispose();
                return null;
            }
            return PermissionText(pad.Path, error);
        }
        return null;
    }

    public static string? BluetoothProblem()
    {
        var node = FindBluetooth();
        if (node is null) return null;
        if (EvdevDevice.TryOpen(node, out var d, out var error))
        {
            d!.Dispose();
            return null;
        }
        return PermissionText(node.Path, error);
    }

    private static string PermissionText(string path, string error) =>
        L.T($"Non posso leggere {path} ({error}): aggiungiti al gruppo input (sudo usermod -aG input $USER) ed esci e rientra.",
            $"Cannot read {path} ({error}): add yourself to the input group (sudo usermod -aG input $USER), then log out and back in.",
            $"无法读取 {path}（{error}）：请将自己加入 input 组（sudo usermod -aG input $USER），然后注销并重新登录。",
            $"無法讀取 {path}（{error}）：請將自己加入 input 群組（sudo usermod -aG input $USER），然後登出並重新登入。",
            $"{path} を読めません（{error}）：input グループに参加し（sudo usermod -aG input $USER）、ログインし直してください。", $"Não foi possível ler {path} ({error}): entre no grupo input (sudo usermod -aG input $USER), depois saia da sessão e entre de novo.");

    // ---------------------------------------------------------------- mappings

    // Linux key code -> XUSB bit, as UinputPad (and the kernel xpad driver) lay them out.
    private static readonly (ushort Key, ushort Bit)[] XboxKeys =
    [
        (0x130, 0x1000), (0x131, 0x2000), (0x133, 0x4000), (0x134, 0x8000), // A B X Y
        (0x136, 0x0100), (0x137, 0x0200),                                   // LB RB
        (0x13A, 0x0020), (0x13B, 0x0010), (0x13C, 0x0400),                  // Back Start Guide
        (0x13D, 0x0040), (0x13E, 0x0080),                                   // LS RS
    ];

    private static ushort Hat(EvdevDevice d)
    {
        ushort bits = 0;
        int hx = d.Abs[AbsHat0X], hy = d.Abs[AbsHat0Y];
        if (hx < 0) bits |= 0x0004;
        if (hx > 0) bits |= 0x0008;
        if (hy < 0) bits |= 0x0001;
        if (hy > 0) bits |= 0x0002;
        return bits;
    }

    private static ushort Keys(EvdevDevice d)
    {
        ushort bits = 0;
        foreach (var (key, bit) in XboxKeys)
            if (d.Keys[key]) bits |= bit;
        return bits;
    }

    /// <summary>The uinput pad: UinputPad wrote Y axes as ~y (evdev Y points down), so ~ again restores them.</summary>
    public static ControllerState MapXbox(EvdevDevice d) => new(
        (ushort)(Keys(d) | Hat(d)),
        (short)d.Abs[AbsX], (short)~d.Abs[AbsY], (short)d.Abs[AbsRx], (short)~d.Abs[AbsRy],
        (byte)Math.Clamp(d.Abs[AbsZ], 0, 255), (byte)Math.Clamp(d.Abs[AbsRz], 0, 255));

    /// <summary>
    /// The HID gamepad: buttons in HID slots land on BTN_GAMEPAD + slot (hid-input), which are the same
    /// codes as the Xbox layout above; X/Y/Z/Rz are the sticks (Y axes un-inverted: the phone sent −y−1),
    /// Brake/Accelerator are LT/RT.
    /// </summary>
    public static ControllerState MapHid(EvdevDevice d)
    {
        short Axis(ushort code) => (short)Math.Clamp(Math.Round(d.Normalized(code) * 65535) - 32768, short.MinValue, short.MaxValue);
        short Unflip(short v) => (short)Math.Clamp(-v - 1, short.MinValue, short.MaxValue);
        byte Trigger(ushort code) => (byte)Math.Clamp(Math.Round(d.Normalized(code) * 255), 0, 255);
        return new ControllerState((ushort)(Keys(d) | Hat(d)), Axis(AbsX), Unflip(Axis(AbsY)), Axis(AbsZ), Unflip(Axis(AbsRz)),
            Trigger(AbsBrake), Trigger(AbsGas));
    }
}

/// <summary>One /dev/input/eventN as sysfs and udev describe it.</summary>
public sealed record EvdevNode(string Path, string Name, ushort Bus, ushort Vendor, ushort Product, bool Virtual, bool Joystick)
{
    public static IEnumerable<EvdevNode> All()
    {
        const string root = "/sys/class/input";
        if (!Directory.Exists(root)) yield break;
        foreach (var dir in Directory.GetDirectories(root, "event*"))
        {
            var node = TryRead(dir);
            if (node is not null) yield return node;
        }
    }

    /// <summary>
    /// Made by a program of this PC (uinput). BlueZ also puts Bluetooth controllers under
    /// /devices/virtual, through uhid, and those are real.
    /// </summary>
    public static bool MadeHere(string sysPath) => sysPath.Contains("/virtual/") && !sysPath.Contains("/uhid/");

    private static EvdevNode? TryRead(string dir)
    {
        try
        {
            var device = System.IO.Path.Combine(dir, "device");
            string Read(string file) => File.ReadAllText(System.IO.Path.Combine(device, file)).Trim();
            ushort Hex(string file) => Convert.ToUInt16(Read(file), 16);
            var name = Read("name");
            var real = new DirectoryInfo(dir).ResolveLinkTarget(true)?.FullName ?? dir;
            var evName = System.IO.Path.GetFileName(dir);
            bool joystick = false;
            var dev = File.ReadAllText(System.IO.Path.Combine(dir, "dev")).Trim(); // "13:N"
            var udev = $"/run/udev/data/c{dev}";
            if (File.Exists(udev)) joystick = File.ReadAllText(udev).Contains("ID_INPUT_JOYSTICK=1");
            return new EvdevNode($"/dev/input/{evName}", name, Hex("id/bustype"), Hex("id/vendor"), Hex("id/product"),
                MadeHere(real), joystick);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException)
        {
            return null;
        }
    }
}

/// <summary>An evdev node opened without blocking; key and axis state follow its events up to each SYN_REPORT.</summary>
public sealed class EvdevDevice : IDisposable
{
    private const int ORdOnly = 0, ONonBlock = 0x800, OCloExec = 0x80000;
    private const int EAgain = 11;
    private const ushort EvSyn = 0, EvKey = 1, EvAbs = 3, SynReport = 0, SynDropped = 3;
    private const int EventSize = 24; // struct input_event on 64-bit: timeval (16) + type + code + value

    private int _fd;
    private readonly byte[] _buffer = new byte[EventSize * 64];
    private readonly int[] _pendingAbs = new int[0x40];
    private readonly bool[] _pendingKeys = new bool[0x300];
    private readonly (int Min, int Max, int Fuzz)[] _range = new (int, int, int)[0x40];
    private bool _dropped;

    public EvdevNode Node { get; }
    public int[] Abs { get; } = new int[0x40];
    public bool[] Keys { get; } = new bool[0x300];

    private EvdevDevice(EvdevNode node, int fd)
    {
        Node = node;
        _fd = fd;
        Resync();
    }

    public static bool TryOpen(EvdevNode node, out EvdevDevice? device, out string error)
    {
        device = null;
        error = "";
        int fd = open(node.Path, ORdOnly | ONonBlock | OCloExec);
        if (fd < 0)
        {
            error = Marshal.GetLastPInvokeErrorMessage();
            return false;
        }
        device = new EvdevDevice(node, fd);
        return true;
    }

    /// <summary>0..1 position of an axis within its reported range.</summary>
    public double Normalized(ushort code)
    {
        var (min, max, _) = _range[code];
        return max > min ? (Abs[code] - min) / (double)(max - min) : 0;
    }

    /// <summary>
    /// How far a 16-bit stick value may be from what was sent: axes with fewer steps, and the fuzz the
    /// pad declares (16 on an Xbox 360 pad, ours included: the kernel smooths out changes that small).
    /// </summary>
    public int StickQuantum(ReadOnlySpan<ushort> axes)
    {
        int quantum = 1;
        foreach (var code in axes)
        {
            var (min, max, fuzz) = _range[code];
            if (max > min) quantum = Math.Max(quantum, Math.Max(fuzz, (int)Math.Ceiling(65535.0 / (max - min))));
        }
        return quantum;
    }

    /// <summary>Sleeps until there is something to read (or the device is gone), at most <paramref name="ms"/>.</summary>
    public unsafe bool Wait(int ms)
    {
        var p = new PollFd { Fd = _fd, Events = 1 };
        return poll(&p, 1, ms) > 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd { public int Fd; public short Events; public short Revents; }

    /// <summary>Reads every pending event; <paramref name="report"/> gets the kernel's time (UTC ns) of each complete one. False when the device is gone.</summary>
    public unsafe bool Drain(Action<long>? report = null)
    {
        if (_fd < 0) return false;
        while (true)
        {
            nint n;
            fixed (byte* p = _buffer) n = read(_fd, p, _buffer.Length);
            if (n < 0) return Marshal.GetLastPInvokeError() == EAgain;
            if (n == 0) return false;
            for (int off = 0; off + EventSize <= n; off += EventSize)
            {
                ushort type = BitConverter.ToUInt16(_buffer, off + 16);
                ushort code = BitConverter.ToUInt16(_buffer, off + 18);
                int value = BitConverter.ToInt32(_buffer, off + 20);
                switch (type)
                {
                    case EvKey when code < _pendingKeys.Length:
                        if (!_dropped) _pendingKeys[code] = value != 0;
                        break;
                    case EvAbs when code < _pendingAbs.Length:
                        if (!_dropped) _pendingAbs[code] = value;
                        break;
                    case EvSyn when code == SynDropped:
                        // The kernel buffer overflowed: discard until the next report and read the state afresh.
                        _dropped = true;
                        break;
                    case EvSyn when code == SynReport:
                        if (_dropped)
                        {
                            _dropped = false;
                            Resync();
                        }
                        else
                        {
                            Array.Copy(_pendingAbs, Abs, Abs.Length);
                            Array.Copy(_pendingKeys, Keys, Keys.Length);
                        }
                        report?.Invoke(BitConverter.ToInt64(_buffer, off) * 1_000_000_000L + BitConverter.ToInt64(_buffer, off + 8) * 1000);
                        break;
                }
            }
            if (n < _buffer.Length) return true;
        }
    }

    /// <summary>Current key bits and axis values straight from the kernel (EVIOCGKEY, EVIOCGABS).</summary>
    private unsafe void Resync()
    {
        var keyBits = new byte[0x300 / 8];
        fixed (byte* p = keyBits)
            if (ioctl(_fd, Ioc(2, 0x18, (uint)keyBits.Length), p) >= 0)
                for (int k = 0; k < 0x300; k++) _pendingKeys[k] = (keyBits[k / 8] & (1 << (k % 8))) != 0;
        var info = stackalloc int[6]; // value, minimum, maximum, fuzz, flat, resolution
        for (int a = 0; a < 0x40; a++)
        {
            if (ioctl(_fd, Ioc(2, (uint)(0x40 + a), 24), info) < 0) continue;
            _pendingAbs[a] = info[0];
            _range[a] = (info[1], info[2], info[3]);
        }
        Array.Copy(_pendingAbs, Abs, Abs.Length);
        Array.Copy(_pendingKeys, Keys, Keys.Length);
    }

    private static nuint Ioc(uint dir, uint nr, uint size) => (nuint)((dir << 30) | (size << 16) | ((uint)'E' << 8) | nr);

    public void Dispose()
    {
        if (_fd >= 0) close(_fd);
        _fd = -1;
    }

    [DllImport("libc", SetLastError = true)] private static extern int open(string path, int flags);
    [DllImport("libc", SetLastError = true)] private static extern unsafe nint read(int fd, byte* buffer, nint count);
    [DllImport("libc", SetLastError = true)] private static extern unsafe int ioctl(int fd, nuint request, void* argument);
    [DllImport("libc")] private static extern int close(int fd);
    [DllImport("libc", SetLastError = true)] private static extern unsafe int poll(PollFd* fds, nuint count, int timeout);
}
