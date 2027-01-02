using System.Globalization;
using System.Text.Json;

namespace Mobilepad.Companion;

/// <summary>
/// Which phones may press keys on this computer (the PC keys of macros). Keys can open programs and type
/// commands, so over the network a phone gets them only after someone at the computer said yes once; until
/// then everything else of its controller works. A phone that came by cable is allowed from then on.
/// The phone is recognised by its device id, 64 random bits it never shows: keep the id out of logs.
/// </summary>
public sealed class KeyboardAccess
{
    public enum Mode
    {
        /// <summary>Phones on the cable and the ones allowed before.</summary>
        Ask,
        /// <summary>Phones on the cable only.</summary>
        Usb,
        /// <summary>Anyone who reaches the port, as before.</summary>
        All,
    }

    public const string FileName = "keyboard-phones.json";

    private readonly Mode _mode;
    private readonly string? _path;
    private readonly HashSet<ulong> _allowed = [];

    /// <param name="path">Where the allowed phones are kept; null keeps them in memory only (tests, the bench).</param>
    /// <param name="known">Phones this computer already played with: allowed when <paramref name="path"/> does not exist yet, so that an update changes nothing for them.</param>
    public KeyboardAccess(Mode mode = Mode.Ask, string? path = null, IEnumerable<ulong>? known = null)
    {
        _mode = mode;
        _path = path;
        if (path is null) return;
        if (!File.Exists(path))
        {
            _allowed.UnionWith((known ?? []).Where(id => id != 0));
            // Written even when empty: a phone that connects from now on is not one from before.
            Save();
            return;
        }
        try
        {
            foreach (var text in JsonSerializer.Deserialize<string[]>(File.ReadAllText(path)) ?? [])
                if (ulong.TryParse(text, NumberStyles.HexNumber, null, out ulong id) && id != 0) _allowed.Add(id);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Log.Write($"{FileName}: {e.Message}"); }
    }

    /// <summary>The access of a real companion: <c>--keyboard ask|usb|all</c> and the file in the configuration folder.</summary>
    public static KeyboardAccess FromArgs(string[] args, IEnumerable<ulong>? known = null)
    {
        int i = Array.IndexOf(args, "--keyboard");
        var mode = Mode.Ask;
        // A misspelt word must not open more than the default does.
        if (i >= 0 && i + 1 < args.Length)
            mode = args[i + 1].ToLowerInvariant() switch { "all" => Mode.All, "usb" => Mode.Usb, _ => Mode.Ask };
        return new KeyboardAccess(mode, Path.Combine(Launchers.ConfigDir, FileName), known);
    }

    public bool Allows(ulong deviceId, bool usb)
    {
        if (usb || _mode == Mode.All) return true;
        if (_mode == Mode.Usb || deviceId == 0) return false;
        lock (_allowed) return _allowed.Contains(deviceId);
    }

    /// <summary>Is there a question to put to the person at the computer? Not with <see cref="Mode.Usb"/>: that is an answer.</summary>
    public bool CanAllow(ulong deviceId) => _mode == Mode.Ask && deviceId != 0;

    public void Allow(ulong deviceId)
    {
        if (deviceId == 0) return;
        lock (_allowed)
        {
            if (!_allowed.Add(deviceId)) return;
            Save();
        }
    }

    private void Save()
    {
        if (_path is not null) PrivateFile.Write(_path, JsonSerializer.Serialize(_allowed.Select(id => id.ToString("X16"))));
    }
}

/// <summary>Files with the phones' ids: only this user may read them.</summary>
internal static class PrivateFile
{
    public static void Write(string path, string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".new";
            File.Delete(temporary);
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var writer = new StreamWriter(temporary, options)) writer.Write(text);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"{Path.GetFileName(path)}: {e.Message}"); }
    }
}
