using System.Globalization;
using System.Text.Json;

namespace Mobilepad.Companion;

/// <summary>
/// The names given to the phones in the window, in one private file. Before, each had a file with the phone's
/// whole id for a name (<c>player-ID.txt</c>), which anyone on the computer could list: those move in here.
/// </summary>
public sealed class PlayerNames
{
    public const string FileName = "player-names.json";

    private readonly string _path;
    private readonly Dictionary<ulong, string> _names = [];

    public PlayerNames(string folder)
    {
        _path = Path.Combine(folder, FileName);
        try
        {
            if (File.Exists(_path))
                foreach (var (key, name) in JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(_path)) ?? [])
                    if (Id(key) is { } id) _names[id] = name;
            if (Directory.Exists(folder)) MoveIn(Directory.GetFiles(folder, "player-*.txt"));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write($"{FileName}: {e.Message}"); }
    }

    private void MoveIn(string[] old)
    {
        var moved = new List<string>();
        foreach (var file in old)
        {
            if (Id(Path.GetFileNameWithoutExtension(file)["player-".Length..]) is not { } id) continue;
            _names.TryAdd(id, File.ReadAllText(file).Trim());
            moved.Add(file);
        }
        if (moved.Count > 0 && Save()) moved.ForEach(File.Delete);
    }

    private static ulong? Id(string text) => text.Length == 16 && ulong.TryParse(text, NumberStyles.HexNumber, null, out ulong id) ? id : null;

    public string this[ulong deviceId] => _names.GetValueOrDefault(deviceId, "");

    /// <returns>Whether it was kept for the next time.</returns>
    public bool Set(ulong deviceId, string name)
    {
        _names[deviceId] = name;
        return Save();
    }

    private bool Save() => PrivateFile.Write(_path, JsonSerializer.Serialize(_names.ToDictionary(p => p.Key.ToString("X16"), p => p.Value)));
}
