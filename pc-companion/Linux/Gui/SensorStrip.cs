using System.Drawing;

namespace Mobilepad.Companion.Gui;

internal sealed partial class CompanionWindow
{
    private readonly string _wheel = L.T("Volante", "Steering", "方向盘", "方向盤", "ハンドル", "Volante");
    private readonly string _shake = L.T("Scuoti", "Shake", "摇动", "搖動", "振る", "Sacudir");
    private readonly string _off = L.T("Sensori spenti", "Sensors off", "传感器关闭", "感測器關閉", "センサー停止", "Sensores desligados");
    private readonly string _lost = L.T("Senza segnale", "No signal", "无信号", "無訊號", "受信なし", "Sem sinal");
    private readonly string _waiting = L.T("Nessun dato sensore", "No sensor data", "无传感器数据", "無感測器資料", "センサーデータなし", "Sem dados de sensores");

    // Returns the remaining space for the gamepad. Narrow cells stack IMU and gesture readings.
    private Rectangle PaintSensors(Graphics g, Rectangle area, MotionPreview? m, bool expired)
    {
        const TextFormatFlags center = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter;
        if (m is null || expired || m.Enabled == 0)
        {
            Draw.Text(g, m is null ? _waiting : expired ? _lost : _off, _captionFont,
                new Rectangle(0, area.Bottom - 18, area.Width, 18), expired ? Palette.Warning : Palette.Muted, center);
            area.Height -= 20;
            return area;
        }
        bool wheel = (m.Enabled & MotionPreview.Tilt) != 0;
        bool shake = (m.Enabled & MotionPreview.Shake) != 0;
        bool imu = (m.Enabled & MotionPreview.Imu) != 0;
        int height = (wheel || shake ? 32 : 0) + (imu ? 34 : 0);
        var strip = new Rectangle(0, area.Bottom - height, area.Width, height);
        Draw.Well(g, strip, 10);
        int y = strip.Top;
        void Meter(int left, int width, string caption, bool fresh, float v, bool bipolar, Color ink)
        {
            Draw.Text(g, fresh ? caption : (bipolar ? _wheel : _shake) + " · " + _lost, _captionFont, new Rectangle(left, y + 1, width, 19),
                fresh ? ink : Palette.Warning, center);
            int start = left + 10, length = width - 20;
            using var bg = new SolidBrush(Color.FromArgb(46, Color.White));
            g.FillRectangle(bg, start, y + 22, length, 4);
            if (!fresh) return;
            float zero = bipolar ? start + length / 2f : start;
            float end = zero + Math.Clamp(v, bipolar ? -1 : 0, 1) * length / (bipolar ? 2 : 1);
            using var fg = new SolidBrush(ink);
            g.FillRectangle(fg, Math.Min(zero, end), y + 22, Math.Abs(end - zero), 4);
            if (bipolar) Draw.Dot(g, new PointF(end, y + 24), 7, ink);
        }
        if (wheel)
        {
            string pitch = (strip.Width >= 340 || !shake) && (m.Enabled & MotionPreview.Pitch) != 0 ? $"  Y {m.Y / 327.68:+0;-0;0}%" : "";
            Meter(0, shake ? strip.Width / 2 : strip.Width, $"{_wheel} {m.X / 327.68:+0;-0;0}%{pitch}",
                (m.Fresh & MotionPreview.Tilt) != 0, m.X / 32768f, true, Palette.AccentLight);
        }
        if (shake)
        {
            bool hit = (m.Fresh & MotionPreview.Hit) != 0;
            int left = wheel ? strip.Width / 2 : 0;
            Meter(left, strip.Width - left, hit ? $"{_shake} ✓" : $"{_shake} {m.ShakeMg / 1000f:0.00} g",
                (m.Fresh & MotionPreview.Shake) != 0, hit ? 1 : m.ShakeMg / 2000f, false, hit ? Palette.Success : Palette.Orange.Top);
        }
        if (wheel || shake) y += 32;
        if (imu)
        {
            if ((m.Fresh & MotionPreview.Imu) == 0)
                Draw.Text(g, $"IMU · {_lost}", _captionFont, new Rectangle(0, y, strip.Width, 34), Palette.Warning, center);
            else
            {
                string source = (m.Enabled & MotionPreview.Dsu) != 0 ? "DSU" : "IMU";
                string accel = $"{source}  g    X {m.Ax / 1000f:0.00}   Y {m.Ay / 1000f:0.00}   Z {m.Az / 1000f:0.00}";
                string gyro = $"°/s    X {m.Gx / 10f:0.0}   Y {m.Gy / 10f:0.0}   Z {m.Gz / 10f:0.0}";
                Draw.Text(g, accel, _captionFont, new Rectangle(0, y, strip.Width, 17), Palette.Teal.Top, center);
                Draw.Text(g, gyro, _captionFont, new Rectangle(0, y + 16, strip.Width, 17), Palette.Blue.Top, center);
            }
        }
        area.Height -= height + 4;
        return area;
    }
}
