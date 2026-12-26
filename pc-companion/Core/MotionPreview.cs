using System.Buffers.Binary;

namespace Mobilepad.Companion;

/// <summary>Read-only diagnostics, never injected into the Xbox pad. Units: mg and tenths of °/s.</summary>
public sealed record MotionPreview(long Received, byte Enabled, byte Fresh, short X, short Y, short ShakeMg,
    short Ax, short Ay, short Az, short Gx, short Gy, short Gz, bool Legacy)
{
    public const byte Tilt = 1, Shake = 2, Imu = 4, Dsu = 8, Hit = 16, Pitch = 32;
    public bool Expired(long now) => now - Received > 750;

    public static MotionPreview? Decode(byte[] data, bool legacy, long now)
    {
        if (data.Length != (legacy ? 16 : 24)) return null;
        short Read(int i) => BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(i));
        int start = legacy ? 4 : 12; // skip sensor timestamp
        return new(now, legacy ? Imu : data[0], legacy ? Imu : data[1],
            legacy ? (short)0 : Read(2), legacy ? (short)0 : Read(4), legacy ? (short)0 : Read(6),
            Read(start), Read(start+2), Read(start+4), Read(start+6), Read(start+8), Read(start+10), legacy);
    }
}
