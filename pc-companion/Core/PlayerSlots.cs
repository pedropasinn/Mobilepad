using System.Text.Json;

namespace Mobilepad.Companion;

/// <summary>
/// A fixed player slot for each phone, kept across reconnects and restarts: the same phone always gets
/// the same slot, so emulators that tell identical pads apart by order (Dolphin's evdev/0, evdev/1) never
/// swap players 3 and 4 after a reconnect. Slot 0 keeps the usual pad name; the others are named after
/// their slot (<see cref="PadName"/>), which lets emulators map each phone by name.
/// </summary>
public sealed class PlayerSlots
{
    public const int MaxSlots = 8;
    public const string BaseName = "Microsoft X-Box 360 pad";

    private sealed record Entry(int Slot, long LastSeen);

    private readonly string? _path;
    private readonly Dictionary<ulong, Entry> _known = new();

    /// <param name="path">Where the slots are kept; null keeps them in memory only (tests, the bench).</param>
    public PlayerSlots(string? path)
    {
        _path = path;
        if (path is null || !File.Exists(path)) return;
        try
        {
            var saved = JsonSerializer.Deserialize<Dictionary<string, long[]>>(File.ReadAllText(path)) ?? new();
            foreach (var (key, value) in saved)
                if (ulong.TryParse(key, System.Globalization.NumberStyles.HexNumber, null, out ulong id) && value.Length == 2 && value[0] is >= 0 and < MaxSlots)
                    _known[id] = new Entry((int)value[0], value[1]);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    /// <summary>The pad name for <paramref name="slot"/>: the usual one for the first, numbered after.</summary>
    public static string PadName(int slot) => slot <= 0 ? BaseName : $"{BaseName} {slot + 1}";

    /// <summary>
    /// The slot of <paramref name="deviceId"/>, given the slots of the phones connected now. A known phone
    /// keeps its slot unless another connected phone holds it; a new one gets the lowest slot no known phone
    /// has (the one seen longest ago gives its slot up when all are taken). Id 0 (a phone that does not say
    /// who it is) gets the lowest free slot and is not remembered.
    /// </summary>
    public int Assign(ulong deviceId, IReadOnlyCollection<int> busy)
    {
        lock (_known)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            int slot;
            if (deviceId != 0 && _known.TryGetValue(deviceId, out var entry) && !busy.Contains(entry.Slot))
                slot = entry.Slot;
            else
            {
                var taken = new HashSet<int>(busy);
                if (deviceId == 0) return Lowest(taken);
                foreach (var (id, e) in _known) if (id != deviceId) taken.Add(e.Slot);
                slot = Lowest(taken);
                if (slot >= MaxSlots)
                {
                    // Every slot belongs to some phone: the one seen longest ago (and not connected) lends its own.
                    var oldest = _known.Where(p => p.Key != deviceId && !busy.Contains(p.Value.Slot)).OrderBy(p => p.Value.LastSeen).FirstOrDefault();
                    if (oldest.Key == 0) return Lowest(new HashSet<int>(busy));
                    _known.Remove(oldest.Key);
                    slot = oldest.Value.Slot;
                }
            }
            _known[deviceId] = new Entry(slot, now);
            Save();
            return slot;
        }
    }

    private static int Lowest(HashSet<int> taken)
    {
        int slot = 0;
        while (taken.Contains(slot)) slot++;
        return slot;
    }

    private void Save()
    {
        if (_path is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var data = _known.ToDictionary(p => p.Key.ToString("X16"), p => new[] { (long)p.Value.Slot, p.Value.LastSeen });
            File.WriteAllText(_path, JsonSerializer.Serialize(data));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
