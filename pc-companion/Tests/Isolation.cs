using System.Runtime.CompilerServices;

namespace Mobilepad.Companion.Tests;

/// <summary>The tests read neither the settings nor the language of whoever runs them.</summary>
internal static class Isolation
{
    [ModuleInitializer]
    internal static void Start()
    {
        Environment.SetEnvironmentVariable("XDG_CONFIG_HOME", Directory.CreateTempSubdirectory("mobilepad-tests").FullName);
        Environment.SetEnvironmentVariable("LC_ALL", "en_US.UTF-8");
    }
}
