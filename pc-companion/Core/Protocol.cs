using System.Buffers.Binary;

namespace Mobilepad.Companion;

/// <summary>
/// Wire format shared with the phone (compatible with Remote Gamepad).
/// Phone -> PC: u16 length | u8 major | u8 minor | u16 sequence | u8 type | payload
/// PC -> phone: u16 length | u8 major | u8 minor | u8 type | payload
/// All integers little-endian, except the 64-bit device id in the hello (big-endian).
/// </summary>
public static class Protocol
{
    public const byte Major = 1;
    public const byte Minor = 22;
    public const int RxHeaderSize = 7;
    public const int TxHeaderSize = 5;

    public const byte TypeHello = 0;
    public const byte TypeState = 1;
    public const byte TypeFeedback = 2;
    /// <summary>Mobilepad extension: u8 HID modifiers, u8 count, count × u8 HID key usages.</summary>
    public const byte TypeKeyboard = 16;
    /// <summary>Mobilepad extension: phone motion sample. For diagnostics only.</summary>
    public const byte TypeMotion = 17;

    /// <summary>Mobilepad extension, phone → PC, empty: asks for the programs it may start.</summary>
    public const byte TypeLaunchListRequest = 30;
    /// <summary>PC → phone: UTF-8 JSON array of { id, name, layout? } (see <see cref="Launchers"/>).</summary>
    public const byte TypeLaunchList = 31;
    /// <summary>Phone → PC: UTF-8 id of the entry to start.</summary>
    public const byte TypeLaunch = 32;
    /// <summary>PC → phone: u8 1 started / 0 failed, then the UTF-8 id.</summary>
    public const byte TypeLaunchResult = 33;
    /// <summary>PC → phone: UTF-8 name of the controller layout to switch to.</summary>
    public const byte TypeLayout = 34;
    /// <summary>
    /// PC → phone, every <see cref="HeartbeatMs"/> over TCP, Mobilepad only: u32 PC time in ms (wraps),
    /// u16 last round trip in 0.1 ms (0xFFFF unknown), u8 flags (<see cref="HeartbeatFlagStalled"/>).
    /// </summary>
    public const byte TypeHeartbeat = 35;
    /// <summary>Phone → PC: the u32 of the heartbeat it answers.</summary>
    public const byte TypeHeartbeatEcho = 36;
    /// <summary>Phone → PC, empty: the user disconnected on purpose; the pad goes at once instead of waiting for a reconnection.</summary>
    public const byte TypeGoodbye = 37;
    /// <summary>PC → phone, once after the reply: UTF-8 name of this computer (over the cable the phone cannot know it).</summary>
    public const byte TypeHostName = 38;
    // Phone → PC over TCP: mode flags, fresh flags, i16 steer X/Y, i16 shake mg, type-17 sample.
    public const byte TypeMotionPreview = 39;

    public const int HeartbeatMs = 500;
    /// <summary>Heartbeat flag: no state for <see cref="PhoneSession.StallMs"/>, the pad was set to neutral.</summary>
    public const byte HeartbeatFlagStalled = 1;

    /// <summary>
    /// True when a state with sequence <paramref name="seq"/> is older than the last one applied
    /// (<paramref name="last"/>, -1 before the first): UDP can reorder and duplicate datagrams, and
    /// an older state applied after a newer one would undo a press or a release. Sequences count
    /// modulo 65535; only a short window behind counts as old, so a phone whose counter jumped
    /// (restart, wrap) is followed instead of ignored. Equal sequences are applied (the state is
    /// absolute, so a duplicate changes nothing, and some senders never advance the counter).
    /// </summary>
    public static bool IsStale(int last, ushort seq)
    {
        if (last < 0) return false;
        int behind = ((last - seq) % 65535 + 65535) % 65535;
        return behind is > 0 and <= StaleWindow;
    }

    public const int StaleWindow = 1024;

    public const byte OsWindows = 1;
    public const byte OsLinux = 2;
    public const byte OsMac = 3;

    /// <summary>Extension block appended to hello and reply when both sides are Mobilepad.</summary>
    public static readonly byte[] ExtensionMagic = "MBP"u8.ToArray();
    public const byte ExtensionVersion = 1;

    public static byte[] Frame(byte type, ReadOnlySpan<byte> payload)
    {
        var packet = new byte[TxHeaderSize + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(packet, (ushort)packet.Length);
        packet[2] = Major;
        packet[3] = Minor;
        packet[4] = type;
        payload.CopyTo(packet.AsSpan(TxHeaderSize));
        return packet;
    }

    public static bool TryParse(ReadOnlySpan<byte> packet, out PhoneMessage message)
    {
        message = default;
        if (packet.Length < RxHeaderSize) return false;
        int length = BinaryPrimitives.ReadUInt16LittleEndian(packet);
        if (length < RxHeaderSize || length > packet.Length) return false;
        message = new PhoneMessage(
            packet[2], packet[3],
            BinaryPrimitives.ReadUInt16LittleEndian(packet[4..]),
            packet[6],
            packet[RxHeaderSize..length].ToArray());
        return true;
    }
}

public readonly record struct PhoneMessage(byte Major, byte Minor, ushort Sequence, byte Type, byte[] Payload);

/// <summary>Xbox 360 report: XUSB button bits, signed sticks, 0-255 triggers.</summary>
public readonly record struct ControllerState(
    ushort Buttons, short LeftX, short LeftY, short RightX, short RightY, byte LeftTrigger, byte RightTrigger)
{
    public static bool TryDecode(ReadOnlySpan<byte> p, out ControllerState state)
    {
        state = default;
        if (p.Length < 12) return false;
        state = new ControllerState(
            BinaryPrimitives.ReadUInt16LittleEndian(p),
            BinaryPrimitives.ReadInt16LittleEndian(p[2..]),
            BinaryPrimitives.ReadInt16LittleEndian(p[4..]),
            BinaryPrimitives.ReadInt16LittleEndian(p[6..]),
            BinaryPrimitives.ReadInt16LittleEndian(p[8..]),
            p[10], p[11]);
        return true;
    }
}
