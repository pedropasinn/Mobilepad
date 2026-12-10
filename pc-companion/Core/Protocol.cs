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
    /// <summary>Mobilepad extension: phone motion sample. Xbox 360 has no gyro, so the companion ignores it.</summary>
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
    /// Mobilepad extension v2, both directions over TCP: u32 token (+ u32 last round trip in µs,
    /// phone → PC). The companion echoes the payload; the phone measures the round trip and treats
    /// a link without echoes for a few seconds as dead (Wi-Fi drops send no FIN).
    /// </summary>
    public const byte TypePing = 35;

    public const byte OsWindows = 1;
    public const byte OsLinux = 2;
    public const byte OsMac = 3;

    /// <summary>Extension block appended to hello and reply when both sides are Mobilepad.</summary>
    public static readonly byte[] ExtensionMagic = "MBP"u8.ToArray();
    /// <summary>2: heartbeat (<see cref="TypePing"/>). The phone only relies on it when the reply says ≥ 2.</summary>
    public const byte ExtensionVersion = 2;

    /// <summary>
    /// Whether sequence <paramref name="a"/> comes after <paramref name="b"/>; the phone counts mod 65535.
    /// Equal counts as newer: a sender that never increments (older apps) keeps working.
    /// </summary>
    public static bool IsNewer(ushort a, ushort b)
    {
        int delta = ((a - b) % 65535 + 65535) % 65535;
        return delta < 32768;
    }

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
