using System.Globalization;

namespace Mobilepad.Companion.Lab;

/// <summary>Names of the tests and of what they check, the same on the Linux and the Windows window.</summary>
public static class LabTexts
{
    private static string T(string it, string en, string zhs, string zht, string ja) => L.T(it, en, zhs, zht, ja, LabPortuguese.Find(en));

    public static string Label(string test) => test switch
    {
        LabTests.Latency => T("Latenza", "Latency", "延迟", "延遲", "遅延"),
        LabTests.Tap => T("Tocchi", "Taps", "短按", "短按", "短押し"),
        LabTests.Idle => T("Risveglio", "Wake-up", "唤醒", "喚醒", "復帰"),
        LabTests.Multi => T("Combo", "Combos", "组合", "組合", "同時押し"),
        LabTests.Analog => T("Levetta", "Stick", "摇杆", "搖桿", "スティック"),
        LabTests.Reliability => T("Affidabilità", "Reliability", "可靠性", "可靠性", "信頼性"),
        LabTests.Throughput => T("Carico", "Load", "负载", "負載", "負荷"),
        LabTests.Reconnect => T("Riconnessione", "Reconnect", "重连", "重新連線", "再接続"),
        LabTests.Drop => T("Caduta", "Drop", "断线", "斷線", "切断"),
        _ => test,
    };

    public static string LinkLabel(string link) => link switch { LabLinks.Usb => "USB", LabLinks.Wifi => "Wi‑Fi", LabLinks.Bluetooth => "Bluetooth", _ => link };

    /// <summary>What the newer tests do; null for the ones each window already describes.</summary>
    public static string? Description(string test) => test switch
    {
        LabTests.Tap => T("Tocchi brevissimi, da 5 a 40 ms: il gioco li vede tutti?", "Very short presses, 5 to 40 ms: does the game see every one?",
            "5 到 40 毫秒的极短按键：游戏能全部看到吗？", "5 到 40 毫秒的極短按鍵：遊戲能全部看到嗎？", "5～40 ms のごく短い押下：ゲームはすべて認識するか？"),
        LabTests.Idle => T("Una pressione dopo 1,5–4 s di silenzio: la radio che dorme ritarda il primo comando?", "A press after 1.5 to 4 s of silence: does a dozing radio delay the first input?",
            "静止 1.5～4 秒后按键：休眠的无线电会延迟首个输入吗？", "靜止 1.5～4 秒後按鍵：休眠的無線電會延遲首個輸入嗎？", "1.5～4 秒の静止後の押下：休止した無線で最初の入力が遅れるか？"),
        LabTests.Drop => T("Il collegamento muore senza avviso con un pulsante premuto: quando viene rilasciato, quando torna.", "The link dies without warning with a button held: when it lets go, when it is back.",
            "按住按钮时连接突然中断：何时松开、何时恢复。", "按住按鈕時連線突然中斷：何時放開、何時恢復。", "ボタンを押したまま予告なく切断：いつ離れ、いつ戻るか。"),
        _ => null,
    };

    public static string CheckName(string key) => key switch
    {
        "p50" => T("ritardo tipico", "typical delay", "典型延迟", "典型延遲", "通常の遅延"),
        "p95" => T("ritardo nei casi lenti", "delay when slow", "较慢时延迟", "較慢時延遲", "遅いときの遅延"),
        "missed_presses" => T("tocchi non visti", "presses missed", "漏掉的按键", "漏掉的按鍵", "見逃した押下"),
        "lost" => T("persi per strada", "lost on the way", "途中丢失", "途中遺失", "途中の欠落"),
        "out_of_order" => T("fuori ordine", "out of order", "乱序", "亂序", "順序違い"),
        "intact" => T("arrivati interi", "arrived whole", "完整到达", "完整送達", "完全に到着"),
        "rate" => T("aggiornamenti", "updates", "更新率", "更新率", "更新"),
        "not_back" => T("volte in cui non è tornato", "times it did not come back", "未恢复次数", "未恢復次數", "戻らなかった回数"),
        "not_released" => T("pulsante rimasto premuto", "button left held", "按钮未松开", "按鈕未放開", "押されたままのボタン"),
        "release_ms" => T("rilascio dopo la caduta", "let go after the drop", "断开后松开", "斷開後放開", "切断後に離れるまで"),
        "back_ms" => T("ritorno", "back in", "恢复用时", "恢復用時", "復帰まで"),
        "stuck" => T("bloccati alla fine", "stuck at the end", "结束时卡住", "結束時卡住", "終了時の押しっぱなし"),
        _ => key,
    };

    /// <summary>"2.9 ms"; "—" when the run has nothing to judge this by.</summary>
    public static string CheckValue(LabCheck c) => c is { AtLeast: false, Value: 9999 } ? "—" : c.Value.ToString(c.Value >= 100 && c.Unit != "%" ? "0" : "0.#", CultureInfo.CurrentCulture) + (c.Unit.Length == 0 ? "" : " " + c.Unit);

    /// <summary>"typical delay 2.9 ms (up to 8.4)".</summary>
    public static string Check(LabCheck c)
    {
        string N(double v) => v.ToString("0.#", CultureInfo.CurrentCulture);
        string unit = c.Unit.Length == 0 ? "" : " " + c.Unit;
        // 9999 = the run has nothing to judge this by.
        string value = c is { AtLeast: false, Value: 9999 } ? "—" : N(c.Value) + unit;
        if (c.Limit == 0 || (c.AtLeast && c.Limit == 100)) return $"{CheckName(c.Key)} {value}";
        string limit = c.AtLeast ? T("min.", "at least", "至少", "至少", "最低") : T("max", "up to", "至多", "至多", "最大");
        return $"{CheckName(c.Key)} {value} ({limit} {N(c.Limit)})";
    }

    public static string Battery => T("Test completo", "Full test", "全部测试", "全部測試", "一括テスト");

    /// <summary>A stage in words; the files keep the short names.</summary>
    public static string StageName(string name) => name switch
    {
        "cmd→state" => T("App: tocco → stato", "App: touch → state", "应用：触摸 → 状态", "App：觸控 → 狀態", "アプリ：タッチ → 状態"),
        "state→send" => T("App: invio", "App: sending", "应用：发送", "App：傳送", "アプリ：送信"),
        "send→recv" => T("Telefono → PC", "Phone → PC", "手机 → 电脑", "手機 → 電腦", "スマホ → PC"),
        "recv→submit" => T("Companion", "Companion", "伴侣程序", "伴侶程式", "コンパニオン"),
        "submit_start→submit" => T("Controller virtuale", "Virtual pad", "虚拟手柄", "虛擬手把", "仮想パッド"),
        "submit_start→obs" => T("Controller → gioco", "Pad → game", "手柄 → 游戏", "手把 → 遊戲", "パッド → ゲーム"),
        "cmd→obs" => T("Totale", "Total", "总计", "總計", "合計"),
        _ => name,
    };

    /// <summary>What to try when a check fails; null when the number says it all.</summary>
    public static string? Advice(string key, string link) => (key, link) switch
    {
        ("p50" or "p95" or "rate" or "lost", LabLinks.Wifi) => T("Se puoi, collega il PC al router con un cavo; il telefono resta sulla rete a 5 GHz. Per l'attesa minima, usa l'USB.", "If you can, wire the PC to the router and keep the phone on the 5 GHz network. For the least delay, use USB.",
            "如有可能，用网线连接电脑和路由器，手机使用 5 GHz 网络。想要最低延迟，请用 USB。", "如有可能，用網路線連接電腦和路由器，手機使用 5 GHz 網路。想要最低延遲，請用 USB。", "できれば PC を有線でルーターにつなぎ、スマホは 5 GHz 帯に。遅延を最小にするなら USB を使ってください。"),
        ("p50" or "p95" or "rate" or "lost" or "missed_presses" or "intact", LabLinks.Usb) => T("Ripeti il test; se resta così, prova un altro cavo o un'altra porta.", "Run it again; if it stays, try another cable or port.",
            "请重新测试；若仍如此，请更换数据线或接口。", "請重新測試；若仍如此，請更換傳輸線或連接埠。", "もう一度実行し、変わらなければ別のケーブルかポートを試してください。"),
        ("p50" or "p95" or "rate", LabLinks.Bluetooth) => T("Chiudi i programmi che cercano di continuo dispositivi Bluetooth (come il cambio automatico degli auricolari) e avvicina il telefono.", "Close programs that keep looking for Bluetooth devices (such as earbud auto-switching) and bring the phone closer.",
            "关闭持续搜索蓝牙设备的程序（例如耳机自动切换），并让手机靠近电脑。", "關閉持續搜尋藍牙裝置的程式（例如耳機自動切換），並讓手機靠近電腦。", "Bluetooth 機器を探し続けるソフト（イヤホンの自動切り替えなど）を閉じ、スマホを PC に近づけてください。"),
        _ => null,
    };
}
