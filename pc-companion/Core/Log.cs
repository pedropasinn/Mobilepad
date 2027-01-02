namespace Mobilepad.Companion;

public static class Log
{
    private static readonly List<string> Lines = [];
    private static string? _file;

    /// <summary>Largest the log file grows before it is moved to <c>.1</c> and started again.</summary>
    public const long MaxFileBytes = 2 * 1024 * 1024;

    public static event Action<string>? Written;

    /// <summary>Also appends every line to <paramref name="path"/> (rotated at <see cref="MaxFileBytes"/>).</summary>
    public static void ToFile(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Logs of older versions have the phones' whole ids in them.
            PrivateFile.Restrict(path);
            PrivateFile.Restrict(path + ".1");
            _file = path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Where the companion keeps its log on this system: the state folder (XDG) or AppData.</summary>
    public static string DefaultFilePath
    {
        get
        {
            if (OperatingSystem.IsWindows())
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mobilepad", "companion.log");
            var xdg = Environment.GetEnvironmentVariable("XDG_STATE_HOME");
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(string.IsNullOrEmpty(xdg) ? Path.Combine(home, ".local", "state") : xdg, "mobilepad", "companion.log");
        }
    }

    public static void Write(string message)
    {
        // Date and time: a log read days later (a bug report, a test night) must say when.
        var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}";
        lock (Lines)
        {
            Lines.Add(line);
            if (Lines.Count > 200) Lines.RemoveAt(0);
            if (_file is { } file)
            {
                try
                {
                    if (File.Exists(file) && new FileInfo(file).Length > MaxFileBytes) File.Move(file, file + ".1", overwrite: true);
                    if (!File.Exists(file)) PrivateFile.Write(file, "");
                    File.AppendAllText(file, line + Environment.NewLine);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }
        Written?.Invoke(line);
    }
}
