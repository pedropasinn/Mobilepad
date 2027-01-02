namespace Mobilepad.Companion;

/// <summary>
/// Virtual pads of phones whose link dropped without a goodbye (Wi‑Fi blip, cable pulled, app
/// killed). The pad stays plugged in, neutral, for <see cref="Hold"/>: a phone that comes back with
/// the same device id in that time gets the same pad back, so the game keeps the same player slot
/// and does not pause on "controller disconnected". After that it is unplugged as before.
/// </summary>
public sealed class PadParking : IDisposable
{
    private sealed record Entry(IVirtualPad Pad, byte Led, long ParkedAt);

    private readonly Dictionary<ulong, Entry> _parked = new();
    private readonly System.Threading.Timer _sweep;
    private bool _disposed;

    public TimeSpan Hold { get; }

    /// <summary>Pads kept at a time; one more sends the oldest away. Made-up phones must not fill the computer with pads.</summary>
    public const int MaxParked = PlayerSlots.MaxSlots;

    /// <summary>Raised (on a timer thread) when a pad is parked, taken over or unplugged.</summary>
    public event Action? Changed;

    public PadParking(TimeSpan hold)
    {
        Hold = hold;
        _sweep = new System.Threading.Timer(_ => Sweep(), null, 1000, 1000);
    }

    public int Count { get { lock (_parked) return _parked.Count; } }

    /// <summary>Keeps <paramref name="pad"/> (already neutral) for the phone <paramref name="deviceId"/>.</summary>
    public void Park(ulong deviceId, IVirtualPad pad, byte led)
    {
        IVirtualPad? replaced = null;
        Entry? pushedOut = null;
        lock (_parked)
        {
            if (_disposed) { replaced = pad; }
            else
            {
                if (_parked.TryGetValue(deviceId, out var old) && !ReferenceEquals(old.Pad, pad)) replaced = old.Pad;
                _parked[deviceId] = new Entry(pad, led, Environment.TickCount64);
                if (_parked.Count > MaxParked)
                {
                    var oldest = _parked.MinBy(p => p.Value.ParkedAt);
                    _parked.Remove(oldest.Key);
                    pushedOut = oldest.Value;
                }
            }
        }
        DisposeQuietly(replaced);
        if (pushedOut is not null) DisposeQuietly(pushedOut.Pad);
        Changed?.Invoke();
    }

    /// <summary>The pad parked for <paramref name="deviceId"/>, removed from the parking; null when there is none.</summary>
    public IVirtualPad? TakeOver(ulong deviceId, out byte led)
    {
        led = 255;
        Entry? entry;
        lock (_parked)
        {
            if (!_parked.Remove(deviceId, out entry)) return null;
        }
        led = entry.Led;
        Changed?.Invoke();
        return entry.Pad;
    }

    private void Sweep()
    {
        List<IVirtualPad>? expired = null;
        lock (_parked)
        {
            long now = Environment.TickCount64;
            foreach (var (id, e) in _parked.ToList())
            {
                if (now - e.ParkedAt < Hold.TotalMilliseconds) continue;
                _parked.Remove(id);
                (expired ??= new()).Add(e.Pad);
            }
        }
        if (expired is null) return;
        foreach (var pad in expired) DisposeQuietly(pad);
        Log.Write(L.T("Controller virtuale rimosso: il telefono non è tornato", "Virtual controller removed: the phone did not come back",
            "虚拟控制器已移除：手机未重新连接", "虛擬控制器已移除：手機未重新連線", "仮想コントローラーを削除しました：電話が戻りませんでした", "Controle virtual removido: o celular não voltou"));
        Changed?.Invoke();
    }

    private static void DisposeQuietly(IVirtualPad? pad)
    {
        try { pad?.Dispose(); } catch { /* already gone */ }
    }

    public void Dispose()
    {
        List<IVirtualPad> all;
        lock (_parked)
        {
            if (_disposed) return;
            _disposed = true;
            all = _parked.Values.Select(e => e.Pad).ToList();
            _parked.Clear();
        }
        _sweep.Dispose();
        foreach (var pad in all) DisposeQuietly(pad);
    }
}
