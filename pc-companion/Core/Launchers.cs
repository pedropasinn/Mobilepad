using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mobilepad.Companion;

/// <summary>One program the phone may start on this computer.</summary>
public sealed record Launcher(string Id, string Name, string Command, string Layout);

/// <summary>
/// Programs the phone can start (a game library, single games), from <c>launchers.json</c> in the
/// companion's configuration folder:
/// <code>[{ "id": "es-de", "name": "ES-DE", "command": "es-de", "layout": "" }]</code>
/// The phone only ever names an <c>id</c>; the command comes from this file and nowhere else, so
/// a phone cannot run anything the owner of the computer did not list. The file is read again at
/// every request: editing it needs no restart. <c>layout</c> is optional, a controller layout the
/// app switches to when it starts the entry (a <c>LayoutPreset</c> name).
/// </summary>
public static class Launchers
{
    public static string ConfigDir
    {
        get
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Mobilepad");
            var xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(string.IsNullOrEmpty(xdg) ? Path.Combine(home, ".config") : xdg, "mobilepad");
        }
    }

    public static string FilePath => Path.Combine(ConfigDir, "launchers.json");

    /// <summary>
    /// A file a script writes a layout name into ("NINTENDO_3DS") to have every connected phone
    /// switch to it; see <see cref="CompanionServer"/>.
    /// </summary>
    public static string LayoutRequestPath => Path.Combine(ConfigDir, "layout-request");

    public static List<Launcher> Load()
    {
        var list = new List<Launcher>();
        try
        {
            if (!File.Exists(FilePath)) return list;
            using var doc = JsonDocument.Parse(File.ReadAllText(FilePath),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;
            foreach (var e in doc.RootElement.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) continue;
                string id = Text(e, "id"), command = Text(e, "command");
                if (id.Length == 0 || command.Length == 0 || list.Any(l => l.Id == id)) continue;
                string name = Text(e, "name");
                list.Add(new Launcher(id, name.Length == 0 ? id : name, command, Text(e, "layout")));
            }
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            Log.Write($"launchers.json: {e.Message}");
        }
        return list;
    }

    /// <summary>
    /// Adds an entry for the program at <paramref name="path"/> at the end of the list, leaving the
    /// others as they are written. Returns what went wrong, or null.
    /// </summary>
    public static string? Add(string path, string? file = null)
    {
        file ??= FilePath;
        try
        {
            var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
            var root = File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file), null, options) : new JsonArray();
            // A file someone is in the middle of editing is not ours to replace.
            if (root is not JsonArray list) return "launchers.json: not a list";
            var ids = list.OfType<JsonObject>().Select(o => o["id"]?.ToString()).ToHashSet();
            var (name, command) = Describe(path);
            string slug = string.Join("-", name.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries)), id = slug;
            for (int n = 2; ids.Contains(id); n++) id = $"{slug}-{n}";
            list.Add(new JsonObject { ["id"] = id, ["name"] = name, ["command"] = command });
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var temporary = file + ".new";
            File.WriteAllText(temporary, list.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            File.Move(temporary, file, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return $"launchers.json: {e.Message}";
        }
    }

    /// <summary>Name and command for a program file; a .desktop entry gives its own name and is started by the desktop.</summary>
    private static (string Name, string Command) Describe(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        if (OperatingSystem.IsWindows()) return (name, $"\"{path}\"");
        string quoted = "'" + path.Replace("'", "'\\''") + "'";
        if (!path.EndsWith(".desktop")) return (name, quoted);
        var title = File.ReadLines(path).FirstOrDefault(l => l.StartsWith("Name="));
        return (title is null ? name : title["Name=".Length..].Trim(), $"gio launch {quoted}");
    }

    private static string Text(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    /// <summary>What the phone gets: ids, names and layouts, never the commands.</summary>
    public static byte[] ListJson(IEnumerable<Launcher> launchers)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartArray();
            foreach (var l in launchers)
            {
                w.WriteStartObject();
                w.WriteString("id", l.Id);
                w.WriteString("name", l.Name);
                if (l.Layout.Length > 0) w.WriteString("layout", l.Layout);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        return buffer.ToArray();
    }

    /// <summary>Starts the entry called <paramref name="id"/>, detached from the companion; false when there is none or it did not start.</summary>
    public static bool Start(string id)
    {
        string shown = ForLog(id);
        var launcher = Load().FirstOrDefault(l => l.Id == id);
        if (launcher is null)
        {
            Log.Write($"launcher '{shown}': not in launchers.json");
            return false;
        }
        try
        {
            var info = new ProcessStartInfo { UseShellExecute = false, CreateNoWindow = true };
            if (OperatingSystem.IsWindows())
            {
                info.FileName = "cmd.exe";
                info.Arguments = "/c " + launcher.Command;
            }
            else
            {
                info.FileName = "/bin/sh";
                info.ArgumentList.Add("-c");
                // Its own session where the system has setsid: closing the companion must not take the game with it.
                info.ArgumentList.Add("if command -v setsid >/dev/null 2>&1; then exec setsid -f /bin/sh -c \"$0\"; else exec /bin/sh -c \"$0\"; fi");
                info.ArgumentList.Add(launcher.Command);
            }
            using var process = Process.Start(info);
            Log.Write($"launcher '{shown}': started");
            return process is not null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            Log.Write($"launcher '{shown}': {e.Message}");
            return false;
        }
    }

    /// <summary>The id comes from the phone: no line breaks that would fake lines of the log, and not a page of it.</summary>
    internal static string ForLog(string id) => string.Concat(id.Take(64).Select(c => char.IsControl(c) ? '?' : c));

    public static string Utf8(byte[] payload) => Encoding.UTF8.GetString(payload).Trim();
}
