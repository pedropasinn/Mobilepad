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
        bool terminal = args.Contains("--terminal") || args.Contains("--battery") || !desktop;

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
        $"  {Executable}              " + L.T("finestra (terminale se non c'è un display)", "window (terminal when there is no display)", "窗口（没有显示器时使用终端）", "視窗（沒有顯示器時使用終端機）", "ウィンドウ（ディスプレイがなければターミナル）", "janela (terminal quando não há tela)"),
        $"  {Executable} --terminal   " + L.T("senza finestra: codice QR e registro nel terminale", "no window: QR code and log in the terminal", "无窗口：在终端中显示二维码和日志", "無視窗：在終端機中顯示 QR 碼和記錄", "ウィンドウなし：QR コードとログをターミナルに表示", "sem janela: código QR e registro no terminal"),
        $"  {Executable} --doctor     " + L.T("controlla telefoni, cavo, controller e posti dei giocatori", "check phones, cable, controllers and player slots", "检查手机、数据线、控制器和玩家位置", "檢查手機、傳輸線、控制器和玩家位置", "電話、ケーブル、コントローラー、プレイヤースロットを確認", "confere celulares, cabo, controles e lugares dos jogadores"),
        $"  {Executable} --reconnect-hold <s>  " + L.T($"quanto aspetta un telefono caduto (predefinito {CompanionServer.ReconnectHoldSeconds} s)", $"how long a dropped phone's controller waits for it (default {CompanionServer.ReconnectHoldSeconds} s)", $"掉线手机的控制器等待时间（默认 {CompanionServer.ReconnectHoldSeconds} 秒）", $"斷線手機的控制器等待時間（預設 {CompanionServer.ReconnectHoldSeconds} 秒）", $"切断された電話のコントローラーを待つ時間（既定 {CompanionServer.ReconnectHoldSeconds} 秒）", $"quanto o controle espera um celular que caiu (padrão {CompanionServer.ReconnectHoldSeconds} s)"),
        $"  {Executable} --keyboard ask|usb|all  " + L.T("chi può premere tasti sul PC: chiede (predefinito), solo via cavo, tutti", "who may press keys on the PC: ask (default), cable only, everyone", "谁可以在电脑上按键：询问（默认）、仅数据线、所有人", "誰可以在電腦上按鍵：詢問（預設）、僅傳輸線、所有人", "PC のキー入力を許可する相手：確認（既定）、ケーブルのみ、全員", "quem pode apertar teclas no PC: pergunta (padrão), só pelo cabo, todos"),
        $"  {Executable} --guide      " + L.T("stampa la guida alla configurazione", "print the setup guide", "输出设置指南", "輸出設定指南", "セットアップ ガイドを表示", "mostra o guia de configuração"),
        SetupGuide.TerminalHint(Executable));

    private static string AccessHelp() => string.Join("\n",
        L.T("Per dare accesso a uinput:", "To give access to uinput:", "授予 uinput 访问权限：", "授予 uinput 存取權限：", "uinput へのアクセスを許可するには：", "Para dar acesso ao uinput:"),
        "  sudo modprobe uinput",
        "  sudo cp 70-mobilepad-uinput.rules /etc/udev/rules.d/ && sudo udevadm control --reload && sudo udevadm trigger",
        L.T("  sudo usermod -aG input $USER   (poi esci e rientra)", "  sudo usermod -aG input $USER   (then log out and back in)", "  sudo usermod -aG input $USER   （然后注销并重新登录）", "  sudo usermod -aG input $USER   （然後登出並重新登入）", "  sudo usermod -aG input $USER   （その後ログアウトして再ログイン）", "  sudo usermod -aG input $USER   (depois saia da sessão e entre de novo)"));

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
        // The arguments (scripted Lab runs) are for the first window, not for one built again later.
        string[]? first = args;
        App.CreateMainWindow = () =>
        {
            var window = new CompanionWindow(server, adb, first);
            first = null;
            return window;
        };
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

    /// <summary>The server with the options given: <c>--reconnect-hold &lt;seconds&gt;</c>, <c>--keyboard</c>, fixed player slots.</summary>
    private static CompanionServer NewServer(string[] args)
    {
        TimeSpan? hold = null;
        int i = Array.IndexOf(args, "--reconnect-hold");
        if (i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int seconds) && seconds is >= 0 and <= 3600)
            hold = TimeSpan.FromSeconds(seconds);
        var slots = new PlayerSlots(Path.Combine(Launchers.ConfigDir, "slots.json"));
        return new CompanionServer(new LinuxPlatform(), reconnectHold: hold, slots: slots, keyboard: KeyboardAccess.FromArgs(args, slots.Known));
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
        Console.WriteLine(Paint(Accent, "Wi‑Fi ") + L.T("Nell'app: \"Scansiona QR\", \"Cerca\" oppure inserisci ", "In the app: \"Scan QR\", \"Search\" or enter ", "在应用中：“扫描二维码”、“搜索”或输入 ", "在 App 中：「掃描 QR 碼」、「搜尋」或輸入 ", "アプリで「QR を読み取る」「検索」、または入力 ", "No app: \"Escanear QR\", \"Procurar\" ou digite ") +
                          string.Join(" / ", addresses.Select(a => Paint(Bold, $"{a}:{server.Port}"))));
        Console.WriteLine(Paint(Accent, "USB   ") + adb.Status);
        Console.WriteLine(Paint(Dim, SetupGuide.TerminalHint(Executable)));
        Console.WriteLine(Paint(Dim, L.T("Ctrl+C per uscire.", "Ctrl+C to quit.", "按 Ctrl+C 退出。", "按 Ctrl+C 結束。", "Ctrl+C で終了。", "Ctrl+C para sair.")));
        Console.WriteLine();

        Log.Written += Console.WriteLine;
        adb.StatusChanged += () => Console.WriteLine(Paint(Accent, "USB   ") + adb.Status);
        Log.Write(L.T($"In ascolto sulla porta {server.Port} ({string.Join(", ", addresses)})",
                      $"Listening on port {server.Port} ({string.Join(", ", addresses)})", $"正在监听端口 {server.Port}（{string.Join(", ", addresses)}）", $"正在監聽連接埠 {server.Port}（{string.Join(", ", addresses)}）", $"ポート {server.Port} で待機中（{string.Join(", ", addresses)}）", $"Escutando na porta {server.Port} ({string.Join(", ", addresses)})"));

        if (args.Contains("--battery")) return Lab.BatteryCommand.RunAsync(server, adb, args).GetAwaiter().GetResult();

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
