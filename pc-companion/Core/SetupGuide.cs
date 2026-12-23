using System.Text;

namespace Mobilepad.Companion;

public enum GuideOs { Windows, Linux }

/// <summary>
/// One numbered step of the setup guide. <paramref name="Url"/> is a page to open (shown with Copy
/// and Open, and as a QR code for the app); <paramref name="Commands"/> are shell lines to copy.
/// </summary>
public sealed record GuideStep(string Id, string Title, string Body, string? Url = null, IReadOnlyList<string>? Commands = null);

/// <summary>
/// "How to set up": what to install where and how to connect, the same text in the Windows and the
/// Linux window. Also remembers that the guide was shown, so it opens by itself only once.
/// </summary>
public static class SetupGuide
{
    public const string ReleasesUrl = "https://github.com/pedropasinn/Mobilepad/releases";
    public const string ReadmeUrl = "https://github.com/pedropasinn/Mobilepad#getting-started";
    public const string ViGEmBusUrl = "https://github.com/nefarius/ViGEmBus/releases";
    public const string UdevRule = "70-mobilepad-uinput.rules";

    /// <summary>As in the README: run in the companion's folder, where the rule file is.</summary>
    public static readonly IReadOnlyList<string> UinputCommands =
    [
        "sudo modprobe uinput",
        $"sudo cp {UdevRule} /etc/udev/rules.d/",
        "sudo udevadm control --reload && sudo udevadm trigger",
        "sudo usermod -aG input $USER",
    ];

    private const int Tcp = CompanionServer.PreferredPort;
    private const int Discovery = CompanionServer.DiscoveryPort;
    private const int StateFirst = PhoneSession.InputPortFirst;
    private const int StateLast = PhoneSession.InputPortFirst + PhoneSession.InputPortCount - 1;

    public static string Title => L.T("Come configurare", "How to set up", "如何设置", "如何設定", "セットアップ方法", "Como configurar");

    public static string Subtitle => L.T(
        "Telefono → companion → il gioco vede un controller Xbox 360",
        "Phone → companion → the game sees an Xbox 360 controller",
        "手机 → 伴侣程序 → 游戏看到 Xbox 360 控制器",
        "手機 → 伴侶程式 → 遊戲看到 Xbox 360 控制器",
        "スマホ → コンパニオン → ゲームからは Xbox 360 コントローラー", "Celular → companion → o jogo vê um controle de Xbox 360");

    public static string CopyText => L.T("Copia", "Copy", "复制", "複製", "コピー", "Copiar");
    public static string CopiedText => L.T("Copiato", "Copied", "已复制", "已複製", "コピーしました", "Copiado");
    public static string OpenText => L.T("Apri", "Open", "打开", "開啟", "開く", "Abrir");

    /// <summary>One line for the terminal and --help: where the guide is.</summary>
    public static string TerminalHint(string executable) => L.T(
        $"Guida alla configurazione: {executable} --guide · {ReadmeUrl}",
        $"Setup guide: {executable} --guide · {ReadmeUrl}",
        $"设置指南：{executable} --guide · {ReadmeUrl}",
        $"設定指南：{executable} --guide · {ReadmeUrl}",
        $"セットアップ ガイド：{executable} --guide · {ReadmeUrl}", $"Guia de configuração: {executable} --guide · {ReadmeUrl}");

    public static IReadOnlyList<GuideStep> Steps(GuideOs os)
    {
        bool windows = os == GuideOs.Windows;
        return
        [
            new GuideStep("app",
                L.T("Installa l'app sul telefono", "Install the app on the phone", "在手机上安装应用", "在手機上安裝 App", "スマホにアプリをインストール", "Instale o app no celular"),
                L.T("Scarica Mobilepad-<versione>.apk (Android 9 o successivo) dalla pagina Releases e installalo.",
                    "Download Mobilepad-<version>.apk (Android 9 or later) from the Releases page and install it.",
                    "从 Releases 页面下载 Mobilepad-<版本>.apk（Android 9 或更高版本）并安装。",
                    "從 Releases 頁面下載 Mobilepad-<版本>.apk（Android 9 或更新版本）並安裝。",
                    "Releases ページから Mobilepad-<バージョン>.apk（Android 9 以降）をダウンロードしてインストールします。", "Baixe Mobilepad-<versão>.apk (Android 9 ou mais novo) na página de Releases e instale."),
                Url: ReleasesUrl),

            new GuideStep("usb",
                L.T("Cavo USB", "USB cable", "USB 数据线", "USB 傳輸線", "USB ケーブル", "Cabo USB"),
                windows
                    ? L.T("Sul telefono attiva il debug USB (Impostazioni → Opzioni sviluppatore), collegalo e accetta \"Consentire debug USB\". Il companion imposta adb reverse da solo; serve adb (Android platform-tools) nel PATH, in C:\\platform-tools o accanto all'exe. Nell'app tocca \"Connetti via USB\".",
                        "On the phone turn on USB debugging (Settings → Developer options), plug it in and accept \"Allow USB debugging\". The companion sets up adb reverse by itself; it needs adb (Android platform-tools) in PATH, in C:\\platform-tools or next to the exe. In the app tap \"Connect via USB\".",
                        "在手机上开启 USB 调试（设置 → 开发者选项），接上数据线并在“允许 USB 调试”提示中点允许。伴侣程序会自动设置 adb reverse；需要 adb（Android platform-tools）位于 PATH、C:\\platform-tools 或 exe 旁边。在应用中点按“通过 USB 连接”。",
                        "在手機上開啟 USB 偵錯（設定 → 開發人員選項），接上傳輸線並在「允許 USB 偵錯」提示中點允許。伴侶程式會自動設定 adb reverse；需要 adb（Android platform-tools）位於 PATH、C:\\platform-tools 或 exe 旁邊。在 App 中點按「透過 USB 連線」。",
                        "スマホで USB デバッグをオンにし（設定 → 開発者向けオプション）、ケーブルでつないで「USB デバッグを許可」を承認します。adb reverse はコンパニオンが自動で設定します。adb（Android platform-tools）が PATH、C:\\platform-tools、または exe と同じ場所に必要です。アプリで「USB で接続」をタップします。", "No celular, ative a depuração USB (Configurações → Opções do desenvolvedor), ligue o cabo e aceite \"Permitir depuração USB\". O companion faz o adb reverse sozinho; ele precisa do adb (Android platform-tools) no PATH, em C:\\platform-tools ou ao lado do exe. No app, toque em \"Jogar\".")
                    : L.T("Sul telefono attiva il debug USB (Impostazioni → Opzioni sviluppatore), collegalo e accetta \"Consentire debug USB\". Il companion imposta adb reverse da solo; serve adb (Android platform-tools) nel PATH. Nell'app tocca \"Connetti via USB\".",
                        "On the phone turn on USB debugging (Settings → Developer options), plug it in and accept \"Allow USB debugging\". The companion sets up adb reverse by itself; it needs adb (Android platform-tools) in PATH. In the app tap \"Connect via USB\".",
                        "在手机上开启 USB 调试（设置 → 开发者选项），接上数据线并在“允许 USB 调试”提示中点允许。伴侣程序会自动设置 adb reverse；需要 adb（Android platform-tools）位于 PATH 中。在应用中点按“通过 USB 连接”。",
                        "在手機上開啟 USB 偵錯（設定 → 開發人員選項），接上傳輸線並在「允許 USB 偵錯」提示中點允許。伴侶程式會自動設定 adb reverse；需要 adb（Android platform-tools）位於 PATH 中。在 App 中點按「透過 USB 連線」。",
                        "スマホで USB デバッグをオンにし（設定 → 開発者向けオプション）、ケーブルでつないで「USB デバッグを許可」を承認します。adb reverse はコンパニオンが自動で設定します。adb（Android platform-tools）が PATH に必要です。アプリで「USB で接続」をタップします。", "No celular, ative a depuração USB (Configurações → Opções do desenvolvedor), ligue o cabo e aceite \"Permitir depuração USB\". O companion faz o adb reverse sozinho; ele precisa do adb (Android platform-tools) no PATH. No app, toque em \"Jogar\".")),

            new GuideStep("wifi",
                "Wi‑Fi",
                L.T("Telefono e computer sulla stessa rete. Nell'app tocca \"Cerca\", oppure \"Scansiona QR\" e inquadra il codice nella finestra del companion.",
                    "Phone and computer on the same network. In the app tap \"Search\", or \"Scan QR\" and frame the code in the companion window.",
                    "手机和电脑连接同一网络。在应用中点按“搜索”，或点“扫描二维码”并对准伴侣程序窗口中的二维码。",
                    "手機和電腦連接同一網路。在 App 中點按「搜尋」，或點「掃描 QR 碼」並對準伴侶程式視窗中的 QR 碼。",
                    "スマホと PC を同じネットワークに接続します。アプリで「検索」をタップするか、「QR を読み取る」でコンパニオンのウィンドウのコードを読み取ります。", "Celular e computador na mesma rede. No app, toque em \"Procurar\", ou em \"Escanear QR\" e aponte para o código da janela do companion.")
                + " " + (windows
                    ? L.T($"Consenti il companion sulle reti private quando Windows Firewall lo chiede (TCP {Tcp}, UDP {Discovery} per la ricerca, UDP {StateFirst}–{StateLast} per gli stati del controller).",
                        $"Allow the companion on private networks when Windows Firewall asks (TCP {Tcp}, UDP {Discovery} for search, UDP {StateFirst}–{StateLast} for controller states).",
                        $"Windows 防火墙询问时，请允许伴侣程序在专用网络上通信（TCP {Tcp}、UDP {Discovery} 用于搜索、UDP {StateFirst}–{StateLast} 用于手柄状态）。",
                        $"Windows 防火牆詢問時，請允許伴侶程式在私人網路上通訊（TCP {Tcp}、UDP {Discovery} 用於搜尋、UDP {StateFirst}–{StateLast} 用於手把狀態）。",
                        $"Windows ファイアウォールの確認が出たら、プライベート ネットワークでコンパニオンを許可してください（TCP {Tcp}、UDP {Discovery} は検索、UDP {StateFirst}–{StateLast} はコントローラーの状態）。", $"Permita o companion em redes privadas quando o Firewall do Windows perguntar (TCP {Tcp}, UDP {Discovery} para a busca, UDP {StateFirst}–{StateLast} para os comandos).")
                    : L.T($"Se c'è un firewall attivo, apri TCP {Tcp}, UDP {Discovery} (ricerca) e UDP {StateFirst}–{StateLast} (stati del controller).",
                        $"If a firewall is active, open TCP {Tcp}, UDP {Discovery} (search) and UDP {StateFirst}–{StateLast} (controller states).",
                        $"如果启用了防火墙，请开放 TCP {Tcp}、UDP {Discovery}（搜索）和 UDP {StateFirst}–{StateLast}（手柄状态）。",
                        $"如果啟用了防火牆，請開放 TCP {Tcp}、UDP {Discovery}（搜尋）和 UDP {StateFirst}–{StateLast}（手把狀態）。",
                        $"ファイアウォールが有効な場合は TCP {Tcp}、UDP {Discovery}（検索）、UDP {StateFirst}–{StateLast}（コントローラーの状態）を開放してください。", $"Se houver um firewall ativo, libere TCP {Tcp}, UDP {Discovery} (busca) e UDP {StateFirst}–{StateLast} (comandos)."))),

            new GuideStep("bluetooth",
                "Bluetooth",
                L.T("Non serve il companion: il telefono stesso diventa un gamepad Bluetooth. Nell'app scegli \"PC · Android · TV\", tocca \"Attiva Bluetooth\", poi \"Rendi visibile\", e associalo dal computer. I giochi vedono un gamepad generico, non un controller Xbox.",
                    "Needs no companion: the phone itself becomes a Bluetooth gamepad. In the app pick \"PC · Android · TV\", tap \"Turn on Bluetooth\", then \"Make visible\", and pair it from the computer. Games see a generic gamepad, not an Xbox controller.",
                    "不需要伴侣程序：手机本身会成为蓝牙手柄。在应用中选择“PC · Android · TV”，点按“开启蓝牙”，再点“设为可见”，然后在电脑上配对。游戏看到的是通用手柄，而不是 Xbox 控制器。",
                    "不需要伴侶程式：手機本身會成為藍牙手把。在 App 中選擇「PC · Android · TV」，點按「開啟藍牙」，再點「設為可見」，然後在電腦上配對。遊戲看到的是通用手把，而不是 Xbox 控制器。",
                    "コンパニオンは不要です。スマホ自体が Bluetooth ゲームパッドになります。アプリで「PC · Android · TV」を選び、「Bluetooth をオンにする」、続けて「検出可能にする」をタップし、PC 側でペアリングします。ゲームからは Xbox コントローラーではなく汎用ゲームパッドとして見えます。", "Não precisa do companion: o próprio celular vira um controle Bluetooth. No app, escolha \"PC · Android · TV\", toque em \"Ativar Bluetooth\", depois em \"Tornar visível\", e pareie pelo computador. Os jogos veem um controle genérico, não um de Xbox.")),

            windows
                ? new GuideStep("vigembus",
                    L.T("Windows: driver ViGEmBus", "Windows: ViGEmBus driver", "Windows：ViGEmBus 驱动", "Windows：ViGEmBus 驅動程式", "Windows：ViGEmBus ドライバー", "Windows: driver ViGEmBus"),
                    L.T("ViGEmBus crea il controller Xbox virtuale. Senza, il companion mostra un avviso e si chiude: installa il driver e riavvia il companion. Serve anche .NET 8 Desktop Runtime.",
                        "ViGEmBus creates the virtual Xbox controller. Without it the companion shows a notice and closes: install the driver and start the companion again. The .NET 8 Desktop Runtime is needed too.",
                        "ViGEmBus 用于创建虚拟 Xbox 控制器。没有它，伴侣程序会显示提示并退出：请安装驱动后重新启动伴侣程序。还需要 .NET 8 Desktop Runtime。",
                        "ViGEmBus 用於建立虛擬 Xbox 控制器。沒有它，伴侶程式會顯示提示並結束：請安裝驅動程式後重新啟動伴侶程式。還需要 .NET 8 Desktop Runtime。",
                        "ViGEmBus は仮想 Xbox コントローラーを作成します。未インストールの場合、コンパニオンは通知を表示して終了します。ドライバーをインストールしてからコンパニオンを起動し直してください。.NET 8 Desktop Runtime も必要です。", "O ViGEmBus cria o controle virtual de Xbox. Sem ele, o companion mostra um aviso e fecha: instale o driver e abra o companion de novo. O .NET 8 Desktop Runtime também é necessário."),
                    Url: ViGEmBusUrl)
                : new GuideStep("uinput",
                    L.T("Linux: accesso a uinput", "Linux: access to uinput", "Linux：uinput 访问权限", "Linux：uinput 存取權限", "Linux：uinput へのアクセス", "Linux: acesso ao uinput"),
                    L.T($"Il companion crea il controller tramite /dev/uinput. Se segnala di non avere accesso, esegui questi comandi nella sua cartella (lì c'è la regola udev {UdevRule}), poi esci e rientra.",
                        $"The companion creates the controller through /dev/uinput. If it reports that it has no access, run these in its folder (the udev rule {UdevRule} is there), then log out and back in.",
                        $"伴侣程序通过 /dev/uinput 创建控制器。如果提示没有访问权限，请在它所在的文件夹中运行以下命令（udev 规则 {UdevRule} 就在那里），然后注销并重新登录。",
                        $"伴侶程式透過 /dev/uinput 建立控制器。如果提示沒有存取權限，請在它所在的資料夾中執行以下指令（udev 規則 {UdevRule} 就在那裡），然後登出並重新登入。",
                        $"コンパニオンは /dev/uinput でコントローラーを作成します。アクセスできないと表示された場合は、そのフォルダーで次のコマンドを実行し（udev ルール {UdevRule} はそこにあります）、ログアウトして再ログインしてください。", $"O companion cria o controle por /dev/uinput. Se ele avisar que não tem acesso, rode estes comandos na pasta dele (a regra udev {UdevRule} está lá), depois saia da sessão e entre de novo."),
                    Commands: UinputCommands),

            new GuideStep("test",
                L.T("Verifica che funzioni", "Check that it works", "确认可以使用", "確認可以使用", "動作を確認", "Confira se funciona"),
                windows
                    ? L.T("Con il telefono collegato, compare in \"Dispositivi collegati\". I giochi vedono un controller Xbox 360 (XInput), con vibrazione; Windows lo elenca anche in \"Configura controller di gioco USB\" (joy.cpl).",
                        "With the phone connected it is listed under \"Connected devices\". Games see an Xbox 360 controller (XInput), with rumble; Windows also lists it in \"Set up USB game controllers\" (joy.cpl).",
                        "手机连接后会出现在“已连接的设备”中。游戏会看到一个 Xbox 360 控制器（XInput），支持震动；Windows 的“设置 USB 游戏控制器”(joy.cpl) 中也会列出它。",
                        "手機連接後會出現在「已連接的裝置」中。遊戲會看到一個 Xbox 360 控制器（XInput），支援震動；Windows 的「設定 USB 遊戲控制器」(joy.cpl) 中也會列出它。",
                        "スマホを接続すると「接続中の機器」に表示されます。ゲームからは Xbox 360 コントローラー（XInput）として見え、振動にも対応します。Windows の「USB ゲーム コントローラーのセットアップ」(joy.cpl) にも表示されます。", "Com o celular conectado, ele aparece em \"Dispositivos conectados\". Os jogos veem um controle de Xbox 360 (XInput), com vibração; o Windows também o lista em \"Configurar controladores de jogo USB\" (joy.cpl).")
                    : L.T("Con il telefono collegato, la scheda Controller del companion mostra dal vivo ogni pulsante e levetta. Giochi, Steam e Wine vedono un controller Xbox 360 cablato, \"Microsoft X-Box 360 pad\", con vibrazione.",
                        "With the phone connected, the companion's Controller tab shows every button and stick live. Games, Steam and Wine see a wired Xbox 360 controller, \"Microsoft X-Box 360 pad\", with rumble.",
                        "手机连接后，伴侣程序的“手柄”标签页会实时显示每个按键和摇杆。游戏、Steam 和 Wine 会看到一个有线 Xbox 360 控制器“Microsoft X-Box 360 pad”，支持震动。",
                        "手機連接後，伴侶程式的「手把」分頁會即時顯示每個按鍵和搖桿。遊戲、Steam 和 Wine 會看到一個有線 Xbox 360 控制器「Microsoft X-Box 360 pad」，支援震動。",
                        "スマホを接続すると、コンパニオンの「コントローラー」タブにすべてのボタンとスティックがリアルタイムで表示されます。ゲーム、Steam、Wine からは有線の Xbox 360 コントローラー「Microsoft X-Box 360 pad」として見え、振動にも対応します。", "Com o celular conectado, a aba Controle do companion mostra cada botão e analógico ao vivo. Jogos, Steam e Wine veem um controle de Xbox 360 com fio, \"Microsoft X-Box 360 pad\", com vibração.")),
        ];
    }

    /// <summary>The guide as plain numbered text (terminal, clipboard).</summary>
    public static string PlainText(GuideOs os)
    {
        var text = new StringBuilder();
        text.AppendLine(Title);
        text.AppendLine(Subtitle);
        var steps = Steps(os);
        for (int i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            text.AppendLine();
            text.AppendLine($"{i + 1}. {step.Title}");
            text.AppendLine($"   {step.Body}");
            if (step.Url is not null) text.AppendLine($"   {step.Url}");
            foreach (var command in step.Commands ?? []) text.AppendLine($"     {command}");
        }
        return text.ToString();
    }

    // ------------------------------------------------------------------ first run

    private const string SeenFile = "setup-guide-seen";

    /// <summary>True until the guide was shown once or a phone connected (a marker file in the configuration folder).</summary>
    public static bool IsFirstRun(string? configDir = null) => !File.Exists(Path.Combine(configDir ?? Launchers.ConfigDir, SeenFile));

    public static void MarkSeen(string? configDir = null)
    {
        try
        {
            var dir = configDir ?? Launchers.ConfigDir;
            if (File.Exists(Path.Combine(dir, SeenFile))) return;
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, SeenFile), DateTime.UtcNow.ToString("o") + "\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Without a writable configuration folder the guide simply opens again next time.
        }
    }
}
