using Avalonia;
using Mobilepad.Companion.Gui;
using QRCoder;

namespace Mobilepad.Companion;

internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        if (args.Contains("--help") || args.Contains("-h"))
        {
            Console.WriteLine(Usage());
            return 0;
        }
        if (args.Contains("--doctor")) return Doctor.Run();
        if (args.Contains("--guide"))
        {
            Console.Write(SetupGuide.PlainText(GuideOs.Linux));
            return 0;
        }
        // A window on a desktop; the terminal version with --terminal, over SSH or without a display.
        bool desktop = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } || Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 };
        bool terminal = args.Contains("--terminal") || !desktop;

        string? accessError = null;
        try
        {
            LinuxPlatform.CheckAccess();
        }
        catch (IOException e)
        {
            accessError = e.Message;
        }

        if (CompanionServer.RunningPort() is int running) return AlreadyRunning(running, terminal, args);
        Log.ToFile(Log.DefaultFilePath);
        if (terminal) return RunTerminal(args, accessError);
        return RunWindow(args, accessError);
    }

    private const string Executable = "mobilepad-companion";

    private static string Usage() => string.Join("\n",
        $"Mobilepad Companion {typeof(Program).Assembly.GetName().Version?.ToString(3)} · Linux",
        $"  {Executable}              " + L.T("finestra (terminale se non c'è un display)", "window (terminal when there is no display)", "窗口（没有显示器时使用终端）", "視窗（沒有顯示器時使用終端機）", "ウィンドウ（ディスプレイがなければターミナル）"),
        $"  {Executable} --terminal   " + L.T("senza finestra: codice QR e registro nel terminale", "no window: QR code and log in the terminal", "无窗口：在终端中显示二维码和日志", "無視窗：在終端機中顯示 QR 碼和記錄", "ウィンドウなし：QR コードとログをターミナルに表示"),
        $"  {Executable} --doctor     " + L.T("controlla telefoni, cavo, controller e posti dei giocatori", "check phones, cable, controllers and player slots", "检查手机、数据线、控制器和玩家位置", "檢查手機、傳輸線、控制器和玩家位置", "電話、ケーブル、コントローラー、プレイヤースロットを確認"),
        $"  {Executable} --reconnect-hold <s>  " + L.T($"quanto aspetta un telefono caduto (predefinito {CompanionServer.ReconnectHoldSeconds} s)", $"how long a dropped phone's controller waits for it (default {CompanionServer.ReconnectHoldSeconds} s)", $"掉线手机的控制器等待时间（默认 {CompanionServer.ReconnectHoldSeconds} 秒）", $"斷線手機的控制器等待時間（預設 {CompanionServer.ReconnectHoldSeconds} 秒）", $"切断された電話のコントローラーを待つ時間（既定 {CompanionServer.ReconnectHoldSeconds} 秒）"),
        $"  {Executable} --guide      " + L.T("stampa la guida alla configurazione", "print the setup guide", "输出设置指南", "輸出設定指南", "セットアップ ガイドを表示"),
        SetupGuide.TerminalHint(Executable));

    private static string AccessHelp() => string.Join("\n",
        L.T("Per dare accesso a uinput:", "To give access to uinput:", "授予 uinput 访问权限：", "授予 uinput 存取權限：", "uinput へのアクセスを許可するには："),
        "  sudo modprobe uinput",
        "  sudo cp 70-mobilepad-uinput.rules /etc/udev/rules.d/ && sudo udevadm control --reload && sudo udevadm trigger",
        L.T("  sudo usermod -aG input $USER   (poi esci e rientra)", "  sudo usermod -aG input $USER   (then log out and back in)", "  sudo usermod -aG input $USER   （然后注销并重新登录）", "  sudo usermod -aG input $USER   （然後登出並重新登入）", "  sudo usermod -aG input $USER   （その後ログアウトして再ログイン）"));

    private static AppBuilder Builder() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        // The window class matches mobilepad-companion.desktop, so the launcher and the dock show our icon.
        .With(new X11PlatformOptions { WmClass = "mobilepad-companion" })
        .LogToTrace();

    private static int RunWindow(string[] args, string? accessError)
    {
        if (accessError is not null)
        {
            App.CreateMainWindow = () => new MessageWindow("Mobilepad Companion", accessError, AccessHelp());
            Builder().StartWithClassicDesktopLifetime(args);
            return 1;
        }
        using var server = NewServer(args);
        using var adb = new AdbBridge(server.Port, () => server.Sessions.Any(s => s.IsUsb));
        App.CreateMainWindow = () => new CompanionWindow(server, adb, args);
        return Builder().StartWithClassicDesktopLifetime(args);
    }

    /// <summary>A second copy does not start: it shows how to reach the one that is running.</summary>
    private static int AlreadyRunning(int port, bool terminal, string[] args)
    {
        var addresses = CompanionServer.LocalAddresses();
        string message = CompanionServer.AlreadyRunningMessage(port);
        string list = string.Join("\n", addresses.Select(a => $"{a}:{port}"));
        if (!terminal)
        {
            App.CreateMainWindow = () => new MessageWindow("Mobilepad Companion", message, list);
            Builder().StartWithClassicDesktopLifetime(args);
            return 0;
        }
        Console.WriteLine(message);
        Console.WriteLine();
        using (var qr = QRCodeGenerator.GenerateQrCode($"mobilepad://connect?c={string.Join("_", addresses)}_{port}", QRCodeGenerator.ECCLevel.M))
            Console.WriteLine(new AsciiQRCode(qr).GetGraphicSmall());
        Console.WriteLine(list);
        return 0;
    }

    /// <summary>The server with the options given: <c>--reconnect-hold &lt;seconds&gt;</c>, fixed player slots.</summary>
    private static CompanionServer NewServer(string[] args)
    {
        TimeSpan? hold = null;
        int i = Array.IndexOf(args, "--reconnect-hold");
        if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int seconds) && seconds is >= 0 and <= 3600)
            hold = TimeSpan.FromSeconds(seconds);
        return new CompanionServer(new LinuxPlatform(), reconnectHold: hold, slots: new PlayerSlots(Path.Combine(Launchers.ConfigDir, "slots.json")));
    }

    private static int RunTerminal(string[] args, string? accessError)
    {
        if (accessError is not null)
        {
            Console.Error.WriteLine(Paint(Red, accessError));
            Console.Error.WriteLine();
            Console.Error.WriteLine(AccessHelp());
            return 1;
        }

        using var server = NewServer(args);
        using var adb = new AdbBridge(server.Port, () => server.Sessions.Any(s => s.IsUsb));

        var addresses = CompanionServer.LocalAddresses();
        var url = $"mobilepad://connect?c={string.Join("_", addresses)}_{server.Port}";
        var version = typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "";
        Console.WriteLine(Paint(Bold, $"Mobilepad Companion {version}") + Paint(Dim, " · Linux"));
        Console.WriteLine();
        using (var qr = QRCodeGenerator.GenerateQrCode(url, QRCodeGenerator.ECCLevel.M))
            Console.WriteLine(new AsciiQRCode(qr).GetGraphicSmall());
        Console.WriteLine(Paint(Accent, "Wi‑Fi ") + L.T("Nell'app: \"Scansiona QR\", \"Cerca\" oppure inserisci ", "In the app: \"Scan QR\", \"Search\" or enter ", "在应用中：“扫描二维码”、“搜索”或输入 ", "在 App 中：「掃描 QR 碼」、「搜尋」或輸入 ", "アプリで「QR を読み取る」「検索」、または入力 ") +
                          string.Join(" / ", addresses.Select(a => Paint(Bold, $"{a}:{server.Port}"))));
        Console.WriteLine(Paint(Accent, "USB   ") + adb.Status);
        Console.WriteLine(Paint(Dim, SetupGuide.TerminalHint(Executable)));
        Console.WriteLine(Paint(Dim, L.T("Ctrl+C per uscire.", "Ctrl+C to quit.", "按 Ctrl+C 退出。", "按 Ctrl+C 結束。", "Ctrl+C で終了。")));
        Console.WriteLine();

        Log.Written += Console.WriteLine;
        adb.StatusChanged += () => Console.WriteLine(Paint(Accent, "USB   ") + adb.Status);
        Log.Write(L.T($"In ascolto sulla porta {server.Port} ({string.Join(", ", addresses)})",
                      $"Listening on port {server.Port} ({string.Join(", ", addresses)})", $"正在监听端口 {server.Port}（{string.Join(", ", addresses)}）", $"正在監聽連接埠 {server.Port}（{string.Join(", ", addresses)}）", $"ポート {server.Port} で待機中（{string.Join(", ", addresses)}）"));

        var exit = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            exit.Set();
        };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => exit.Set();
        exit.Wait();
        return 0;
    }

    // Colours only on a terminal: piped output and log files stay plain.
    private static readonly bool Ansi = !Console.IsOutputRedirected && Environment.GetEnvironmentVariable("NO_COLOR") == null;
    private const string Bold = "1", Dim = "2", Red = "31", Accent = "38;5;111";
    private static string Paint(string style, string text) => Ansi ? $"\u001b[{style}m{text}\u001b[0m" : text;
}
