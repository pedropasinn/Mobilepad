using System.Runtime.InteropServices;

namespace Mobilepad.Companion;

/// <summary>
/// On Linux .NET ignores <see cref="Thread.Priority"/>: with a game keeping every core busy, the
/// thread that receives the phone's states waits for a scheduler slice (~4 ms median measured under
/// load, against ~0.05 ms idle). A negative nice value for that one thread lets it run at once.
/// Lowering nice needs root or CAP_SYS_NICE (e.g. <c>sudo setcap cap_sys_nice+ep mobilepad-companion</c>);
/// without it nothing changes and the companion runs as before.
/// </summary>
internal static class ThreadBoost
{
    private const int PrioProcess = 0;
    private const int Nice = -10;
    private static int _reported;

    [DllImport("libc", SetLastError = true)]
    private static extern int setpriority(int which, int who, int prio);

    /// <summary>Raises the calling thread (on Linux the nice value is per thread: who = 0 is the caller).</summary>
    public static void RaiseCurrentThread()
    {
        if (!OperatingSystem.IsLinux()) return;
        try
        {
            bool ok = setpriority(PrioProcess, 0, Nice) == 0;
            if (Interlocked.Exchange(ref _reported, 1) == 0)
                Log.Write(ok ? $"Input thread priority: nice {Nice}" : "Input thread priority: unchanged (no CAP_SYS_NICE)");
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
    }
}
