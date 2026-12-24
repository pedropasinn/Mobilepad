namespace Mobilepad.Companion.Lab;

/// <summary>What the Lab engine needs from Linux: the evdev observer and whether a link is ready.</summary>
public static class LinuxLab
{
    private static string T(string it, string en, string zhs, string zht, string ja) => L.T(it, en, zhs, zht, ja, LabPortuguese.Find(en));

    public static ILabObserver? CreateObserver(string link, string mark) =>
        link == LabLinks.Bluetooth ? EvdevObserver.Bluetooth() : EvdevObserver.VirtualPad(mark);

    public static string? CheckLink(CompanionServer server, string link)
    {
        switch (link)
        {
            case LabLinks.Usb when !server.Sessions.Any(s => s.IsUsb):
                return T("Collega prima il telefono via USB nell'app.", "Connect the phone over USB in the app first.", "请先在应用中通过 USB 连接手机。", "請先在 App 中透過 USB 連接手機。", "まずアプリで USB 接続してください。");
            case LabLinks.Wifi when !server.Sessions.Any(s => !s.IsUsb):
                return T("Collega prima il telefono via Wi‑Fi nell'app (ADB serve comunque, anche via cavo).", "Connect the phone over Wi‑Fi in the app first (ADB is still needed, by cable is fine).",
                    "请先在应用中通过 Wi‑Fi 连接手机（仍需要 ADB，可用数据线）。", "請先在 App 中透過 Wi‑Fi 連接手機（仍需要 ADB，可用傳輸線）。", "まずアプリで Wi‑Fi 接続してください（ADB は必要、ケーブルで可）。");
            case LabLinks.Usb or LabLinks.Wifi when EvdevObserver.VirtualPadProblem() is { } problem:
                return problem;
            case LabLinks.Bluetooth:
                // The kernel creates the event device shortly after the HID link comes up.
                for (int i = 0; i < 20; i++)
                {
                    if (EvdevObserver.FindBluetooth() is not null) return null;
                    Thread.Sleep(100);
                }
                return EvdevObserver.BluetoothProblem() ?? T("Linux non vede il gamepad Bluetooth: associa Mobilepad via Bluetooth e attivalo nell'app.",
                    "Linux does not see the Bluetooth gamepad: pair Mobilepad over Bluetooth and turn it on in the app.",
                    "Linux 未检测到蓝牙手柄：请通过蓝牙配对 Mobilepad 并在应用中开启。", "Linux 未偵測到藍牙手把：請透過藍牙配對 Mobilepad 並在 App 中開啟。",
                    "Linux が Bluetooth ゲームパッドを認識していません：Mobilepad を Bluetooth でペアリングし、アプリで有効にしてください。");
        }
        return null;
    }
}
