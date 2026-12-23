using System.Globalization;

namespace Mobilepad.Companion;

/// <summary>
/// Messages in the user's language: Italian, English, Chinese (simplified and traditional), Japanese
/// or Portuguese; English for every other language. The language picked in the window
/// (<see cref="FilePath"/>) wins over the system's.
/// </summary>
public static class L
{
    /// <summary>Codes and names of the languages, in the order the window lists them.</summary>
    public static readonly (string Code, string Name)[] All =
        [("en", "English"), ("pt", "Português"), ("it", "Italiano"), ("ja", "日本語"), ("zh-Hans", "简体中文"), ("zh-Hant", "繁體中文")];

    private static string? _code;
    public static string Code => _code ??= Detect(Saved(), Environment.GetEnvironmentVariable, CultureInfo.CurrentUICulture.Name);

    private static string FilePath => Path.Combine(Launchers.ConfigDir, "language");

    public static string T(string italian, string english, string chineseSimplified, string chineseTraditional, string japanese, string? portuguese = null) =>
        Code switch
        {
            "it" => italian,
            "zh-Hans" => chineseSimplified,
            "zh-Hant" => chineseTraditional,
            "ja" => japanese,
            "pt" => portuguese ?? english,
            _ => english,
        };

    /// <summary>Uses <paramref name="code"/> from now on; texts already on screen change when they are built again.</summary>
    public static void Choose(string code)
    {
        _code = Match(code) ?? "en";
        try
        {
            Directory.CreateDirectory(Launchers.ConfigDir);
            File.WriteAllText(FilePath, _code);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"language: {e.Message}");
        }
    }

    private static string? Saved()
    {
        try { return File.Exists(FilePath) ? File.ReadAllText(FilePath).Trim() : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// The saved choice, else the environment (the Linux build has no culture data, so .NET cannot
    /// tell the system's language there), else .NET's culture.
    /// </summary>
    public static string Detect(string? saved, Func<string, string?> environment, string culture)
    {
        if (Match(saved) is { } chosen) return chosen;
        // Same order as gettext: the first one set decides.
        foreach (var name in new[] { "LC_ALL", "LC_MESSAGES", "LANG" })
            if (environment(name) is { Length: > 0 } value && value is not ("C" or "POSIX") && !value.StartsWith("C."))
                return Match(value) ?? "en";
        return Match(culture) ?? "en";
    }

    private static string? Match(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var name = tag.Trim().Split('.', '@')[0].Replace('_', '-');
        return name.Split('-')[0].ToLowerInvariant() switch
        {
            "it" => "it",
            "ja" => "ja",
            "pt" => "pt",
            "en" => "en",
            // zh-TW, zh-HK, zh-MO and zh-Hant-* use traditional characters.
            "zh" => name.Contains("Hant", StringComparison.OrdinalIgnoreCase) || name.EndsWith("TW") || name.EndsWith("HK") || name.EndsWith("MO") ? "zh-Hant" : "zh-Hans",
            _ => null,
        };
    }
}
