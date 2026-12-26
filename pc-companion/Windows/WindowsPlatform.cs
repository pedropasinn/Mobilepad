using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;

namespace Mobilepad.Companion;

/// <summary>Windows backend: ViGEmBus Xbox 360 controllers and SendInput keyboard.</summary>
public sealed class WindowsPlatform(ViGEmClient vigem) : IPlatform
{
    public byte OsCode => Protocol.OsWindows;

    public IVirtualPad CreatePad() => new ViGEmPad(vigem.CreateXbox360Controller());

    public IKeyboardOutput CreateKeyboard() => new KeyboardInjector();
}

internal sealed class ViGEmPad : IVirtualPad
{
    private readonly IXbox360Controller _pad;

    public event Action<byte, byte, byte>? Feedback;

    public ViGEmPad(IXbox360Controller pad)
    {
        _pad = pad;
        _pad.AutoSubmitReport = false;
        _pad.FeedbackReceived += (_, e) => Feedback?.Invoke(e.LargeMotor, e.SmallMotor, e.LedNumber);
        try { _pad.Connect(); }
        catch (System.ComponentModel.Win32Exception e) when (e.NativeErrorCode == 0)
        {
            // ViGEmBus is there, but the controller never came up: Windows has no driver for it
            // (xusb22, missing in Windows Server). The original message says "completed successfully".
            throw new InvalidOperationException(L.T(
                "Windows non ha avviato il controller Xbox 360: manca il suo driver (succede su Windows Server)",
                "Windows did not start the Xbox 360 controller: its driver is missing (it happens on Windows Server)",
                "Windows 未能启动 Xbox 360 控制器：缺少驱动程序（Windows Server 上会出现）",
                "Windows 未能啟動 Xbox 360 控制器：缺少驅動程式（Windows Server 上會出現）",
                "Windows が Xbox 360 コントローラーを起動できませんでした：ドライバーがありません（Windows Server で発生します）",
                "o Windows não iniciou o controle de Xbox 360: falta o driver dele (acontece no Windows Server)"), e);
        }
    }

    public void Update(ControllerState s)
    {
        _pad.SetButtonsFull(s.Buttons);
        _pad.SetAxisValue(Xbox360Axis.LeftThumbX, s.LeftX);
        _pad.SetAxisValue(Xbox360Axis.LeftThumbY, s.LeftY);
        _pad.SetAxisValue(Xbox360Axis.RightThumbX, s.RightX);
        _pad.SetAxisValue(Xbox360Axis.RightThumbY, s.RightY);
        _pad.SetSliderValue(Xbox360Slider.LeftTrigger, s.LeftTrigger);
        _pad.SetSliderValue(Xbox360Slider.RightTrigger, s.RightTrigger);
        _pad.SubmitReport();
    }

    public void Dispose() => _pad.Disconnect();
}
