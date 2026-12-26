using System.Buffers.Binary;

namespace Mobilepad.Companion;

/// <summary>
/// What travels on the direct cable (docs/ARQUITETURA-MULTIPROTOCOLO.md): small frames that carry
/// TCP connections of the app to the companion's own port. u8 type, u8 connection, u16 LE length, bytes.
/// Twin of android net/AccessoryLink.kt (CableFrames).
/// </summary>
public static class CableFrames
{
    /// <summary>Keep-alive from the PC, sent back as is by an app that is open.</summary>
    public const byte Ping = 0;
    public const byte Open = 1;
    public const byte Data = 2;
    public const byte Close = 3;

    public const int Header = 4;

    /// <summary>A frame is always shorter than one 512-byte USB packet: a full one would leave the reader waiting for more.</summary>
    public const int MaxData = 500;

    public static byte[] Frame(byte type, byte connection, ReadOnlySpan<byte> data = default)
    {
        if (data.Length > MaxData) throw new ArgumentOutOfRangeException(nameof(data));
        var frame = new byte[Header + data.Length];
        frame[0] = type;
        frame[1] = connection;
        BinaryPrimitives.WriteUInt16LittleEndian(frame.AsSpan(2), (ushort)data.Length);
        data.CopyTo(frame.AsSpan(Header));
        return frame;
    }

    /// <summary>The whole frames of one transfer; anything malformed ends the reading of it.</summary>
    public static IEnumerable<(byte Type, byte Connection, ArraySegment<byte> Data)> Read(byte[] buffer, int count)
    {
        int at = 0;
        while (at + Header <= count)
        {
            int length = buffer[at + 2] | buffer[at + 3] << 8;
            if (length > MaxData || at + Header + length > count) yield break;
            yield return (buffer[at], buffer[at + 1], new ArraySegment<byte>(buffer, at + Header, length));
            at += Header + length;
        }
    }
}
