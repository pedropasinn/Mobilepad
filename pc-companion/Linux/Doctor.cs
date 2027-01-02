using System.Diagnostics;

namespace Mobilepad.Companion;

/// <summary>
/// <c>mobilepad-companion --doctor</c>: what a multi-controller night needs checked at a glance. Phones adb
/// sees and whether each one allowed USB debugging, the virtual pads and their names, gamepads over
/// Bluetooth (a phone in Bluetooth mode and on the cable at once plays twice), the fixed player slots and
/// where the log is.
/// </summary>
internal static class Doctor
{
    public static int Run()
    {
        int problems = 0;
        Console.WriteLine($"Mobilepad Companion {typeof(Doctor).Assembly.GetName().Version?.ToString(3)} · --doctor");
        Console.WriteLine();

        int? port = CompanionServer.RunningPort();
        Head(L.T("Companion", "Companion", "伴侣程序", "伴侶程式", "コンパニオン", "Companion"));
        if (port is int p) Ok(L.T($"in esecuzione, porta {p}", $"running, port {p}", $"正在运行，端口 {p}", $"正在執行，連接埠 {p}", $"実行中、ポート {p}", $"aberto, porta {p}"));
        else { problems++; Bad(L.T("non in esecuzione", "not running", "未运行", "未執行", "実行されていません", "fechado")); }

        Head("USB (adb)");
        string? adb = AdbBridge.FindAdb();
        if (adb is null) { problems++; Bad(L.T("adb non trovato", "adb not found", "未找到 adb", "找不到 adb", "adb が見つかりません", "adb não encontrado")); }
        else
        {
            var lines = Run(adb, "devices -l").Split('\n').Skip(1).Where(l => l.Trim().Length > 0).ToList();
            if (lines.Count == 0) Info(L.T("nessun telefono", "no phone", "没有手机", "沒有手機", "電話なし", "nenhum celular"));
            foreach (var line in lines)
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                string serial = parts[0], state = parts.Length > 1 ? parts[1] : "?";
                string model = parts.FirstOrDefault(x => x.StartsWith("model:"))?[6..] ?? "";
                if (state == "device")
                {
                    bool reversed = Run(adb, $"-s {serial} reverse --list").Contains("47800");
                    if (reversed) Ok($"{serial} {model}: " + L.T("pronto, porta 47800 inoltrata", "ready, port 47800 forwarded", "就绪，已转发端口 47800", "就緒，已轉送連接埠 47800", "準備完了、ポート 47800 を転送済み", "pronto, porta 47800 encaminhada"));
                    else { problems++; Bad($"{serial} {model}: " + L.T("manca adb reverse (il companion lo crea da solo in pochi secondi)", "no adb reverse (the companion makes it within seconds)", "缺少 adb reverse（伴侣程序几秒内会自动创建）", "缺少 adb reverse（伴侶程式幾秒內會自動建立）", "adb reverse がありません（コンパニオンが数秒で作成します）", "sem adb reverse (o companion faz isso em segundos)")); }
                }
                else if (state == "unauthorized") { problems++; Bad($"{serial}: " + L.T("accetta \"Consenti debug USB\" sul telefono", "accept \"Allow USB debugging\" on the phone", "请在手机上接受“允许 USB 调试”", "請在手機上接受「允許 USB 偵錯」", "電話で「USB デバッグを許可」を承認してください", "aceite \"Permitir depuração USB\" no celular")); }
                else { problems++; Bad($"{serial}: {state}"); }
            }
        }

        Head(L.T("Controller", "Controllers", "控制器", "控制器", "コントローラー", "Controles"));
        var devices = InputDevices();
        var pads = devices.Where(d => d.Name.StartsWith(PlayerSlots.BaseName)).ToList();
        if (pads.Count == 0) Info(L.T("nessun controller virtuale", "no virtual controller", "没有虚拟控制器", "沒有虛擬控制器", "仮想コントローラーなし", "nenhum controle virtual"));
        foreach (var d in pads) Ok($"{d.Name} ({d.Event})" + (d.Bus == "0003" && d.Phys.Length == 0 ? "" : $" · bus {d.Bus}"));
        if (pads.GroupBy(d => d.Name).Any(g => g.Count() > 1))
        {
            problems++;
            Bad(L.T("due controller con lo stesso nome: gli emulatori li distinguono solo dall'ordine", "two controllers with the same name: emulators can only tell them apart by order", "两个控制器同名：模拟器只能按顺序区分", "兩個控制器同名：模擬器只能依順序區分", "同じ名前のコントローラーが 2 つ：エミュレーターは順番でしか区別できません", "dois controles com o mesmo nome: os emuladores só os distinguem pela ordem"));
        }
        var bluetooth = devices.Where(d => d.Bus == "0005" && d.Handlers.Contains("js")).ToList();
        foreach (var d in bluetooth) Info($"Bluetooth: {d.Name} ({d.Event})");
        if (bluetooth.Count > 0 && pads.Count > 0)
            Info(L.T("un telefono connesso sia via Bluetooth sia via cavo comanda due giocatori: usane uno solo", "a phone connected both over Bluetooth and by cable plays twice: use one", "同一部手机同时通过蓝牙和数据线连接会控制两个玩家：只用一种", "同一支手機同時以藍牙和傳輸線連接會控制兩個玩家：只用一種", "同じ電話を Bluetooth とケーブルの両方で接続すると 2 人分になります：どちらか一方に", "um celular ligado por Bluetooth e por cabo joga em dobro: use só um"));

        Head(L.T("Posti dei giocatori", "Player slots", "玩家位置", "玩家位置", "プレイヤースロット", "Lugares dos jogadores"));
        string slotsFile = Path.Combine(Launchers.ConfigDir, "slots.json");
        // The ends of the ids only: this output is what people paste in a bug report.
        Info(File.Exists(slotsFile) ? System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(slotsFile), "\"[0-9A-Fa-f]{12}([0-9A-Fa-f]{4})\"", "\"…$1\"") : L.T("nessuno ancora", "none yet", "暂无", "尚無", "まだありません", "nenhum ainda"));

        Head(L.T("Registro", "Log", "日志", "記錄", "ログ", "Registro"));
        Info(Log.DefaultFilePath);

        Console.WriteLine();
        return problems == 0 ? 0 : 1;
    }

    private sealed record InputDevice(string Name, string Bus, string Phys, string Event, string Handlers);

    /// <summary>The input devices the kernel lists in /proc/bus/input/devices.</summary>
    private static List<InputDevice> InputDevices()
    {
        var list = new List<InputDevice>();
        if (!File.Exists("/proc/bus/input/devices")) return list;
        foreach (var block in File.ReadAllText("/proc/bus/input/devices").Split("\n\n"))
        {
            string Get(string prefix) => block.Split('\n').FirstOrDefault(l => l.StartsWith(prefix))?[prefix.Length..].Trim() ?? "";
            string name = Get("N: Name=").Trim('"');
            if (name.Length == 0) continue;
            string bus = Get("I: Bus=").Split(' ').FirstOrDefault() ?? "";
            string handlers = Get("H: Handlers=");
            string ev = handlers.Split(' ').FirstOrDefault(h => h.StartsWith("event")) ?? "";
            list.Add(new InputDevice(name, bus, Get("P: Phys="), ev, handlers));
        }
        return list;
    }

    private static string Run(string file, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(file, arguments) { RedirectStandardOutput = true, RedirectStandardError = true })!;
            string output = process.StandardOutput.ReadToEnd();
            process.WaitForExit(5000);
            return output;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return ""; }
    }

    private static void Head(string text) { Console.WriteLine(); Console.WriteLine(text); }
    private static void Ok(string text) => Console.WriteLine($"  ok  {text}");
    private static void Bad(string text) => Console.WriteLine($"  !!  {text}");
    private static void Info(string text) => Console.WriteLine($"      {text}");
}
