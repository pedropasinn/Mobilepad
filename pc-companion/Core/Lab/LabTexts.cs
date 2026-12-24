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

    private static string CheckName(string key) => key switch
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

    public static string Battery => T("Batteria", "Battery", "全部测试", "全部測試", "一括テスト");
}
