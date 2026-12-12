// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace GtaLatencyOsd;

/// <summary>左侧性能监测面板（FPS / CPU / GPU / 内存 / 网络），和延迟悬浮窗同一进程。</summary>
public sealed class PerfPanelForm : Form
{
    private static readonly Color ColText = Color.FromArgb(255, 232, 240, 248);
    private static readonly Color ColDim = Color.FromArgb(255, 150, 168, 185);
    private static readonly Color ColGreen = Color.FromArgb(255, 118, 219, 142);
    private static readonly Color ColYellow = Color.FromArgb(255, 240, 200, 90);
    private static readonly Color ColRed = Color.FromArgb(255, 240, 110, 110);
    private static readonly Color ColLine = Color.FromArgb(255, 90, 170, 255);

    private readonly PerfMonitor _perf;
    private readonly AppConfig _cfg;
    private readonly System.Windows.Forms.Timer _timer;

    private Bitmap _buffer;
    private Font _fontTitle, _fontBig, _fontRow, _fontSmall;
    private SolidBrush _brText, _brDim, _brGreen, _brYellow, _brRed, _brLine;
    private Pen _penLine;

    private int _lastX = int.MinValue, _lastY;
    private bool _moveMode, _dragging;
    private Point _dragCursor;
    private int _posX = int.MinValue, _posY = int.MinValue;

    public PerfPanelForm(PerfMonitor perf, AppConfig cfg)
    {
        _perf = perf;
        _cfg = cfg;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        Text = "GTA5 性能监测";

        _brText = new SolidBrush(ColText);
        _brDim = new SolidBrush(ColDim);
        _brGreen = new SolidBrush(ColGreen);
        _brYellow = new SolidBrush(ColYellow);
        _brRed = new SolidBrush(ColRed);
        _brLine = new SolidBrush(ColLine);
        _penLine = new Pen(ColLine, 2f);
        _penLine.LineJoin = LineJoin.Round;

        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, __) => Render();
        _timer.Start();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
    }

    protected override void WndProc(ref Message m)
    {
        if (_moveMode)
        {
            switch (m.Msg)
            {
                case 0x0201:
                    _dragging = true;
                    _dragCursor = Cursor.Position;
                    Native.SetCapture(Handle);
                    return;
                case 0x0200:
                    if (_dragging)
                    {
                        var p = Cursor.Position;
                        _posX += p.X - _dragCursor.X;
                        _posY += p.Y - _dragCursor.Y;
                        _dragCursor = p;
                        Native.SetWindowPos(Handle, IntPtr.Zero, _posX, _posY, 0, 0,
                            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                        return;
                    }
                    break;
                case 0x0202:
                    if (_dragging) { EndMoveMode(); return; }
                    break;
            }
        }

        if (m.Msg == 0x0014) // WM_ERASEBKGND
        {
            m.Result = (IntPtr)1;
            return;
        }
        base.WndProc(ref m);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Render();
    }

    private float UiScale => Math.Clamp(_cfg.Scale, 0.6f, 2.0f);

    private void EnsureFonts(float s)
    {
        if (_fontTitle != null) return;
        _fontTitle = new Font("Microsoft YaHei UI", 9.5f * s, FontStyle.Bold);
        _fontBig = new Font("Consolas", 20f * s, FontStyle.Bold);
        _fontRow = new Font("Microsoft YaHei UI", 8.5f * s, FontStyle.Regular);
        _fontSmall = new Font("Microsoft YaHei UI", 7.5f * s, FontStyle.Regular);
    }

    public void BeginMoveMode()
    {
        _moveMode = true;
        _dragging = false;
        long ex = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, (IntPtr)(ex & ~(long)Native.WS_EX_TRANSPARENT));
        Cursor = Cursors.SizeAll;
        Program.Log("perf panel move mode on");
        Render();
    }

    private void EndMoveMode()
    {
        _moveMode = false;
        _dragging = false;
        try { Native.ReleaseCapture(); } catch { }
        long ex = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, (IntPtr)(ex | Native.WS_EX_TRANSPARENT));
        Cursor = Cursors.Default;
        _cfg.PerfPanelX = _posX;
        _cfg.PerfPanelY = _posY;
        _cfg.Save();
        Program.Log($"perf panel moved to {_posX},{_posY}");
    }

    private void Render()
    {
        try
        {
            if (!Visible) return;

            float s = UiScale;
            EnsureFonts(s);

            int pad = (int)(10 * s);
            int titleH = (int)(20 * s);
            int bigH = (int)(34 * s);
            int rowH = (int)(18 * s);
            int chartH = (int)(38 * s);
            int width = (int)(330 * s);
            int height = pad * 2 + titleH + bigH + rowH * 5 + chartH * 2 + (int)(6 * s);

            if (_buffer == null || _buffer.Width != width || _buffer.Height != height)
            {
                _buffer?.Dispose();
                _buffer = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            }

            var sample = _perf.Snapshot();
            var (fpsHist, tempHist) = _perf.History();

            using (var g = Graphics.FromImage(_buffer))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
                g.Clear(Color.Transparent);

                using (var bg = new SolidBrush(Color.FromArgb(Math.Clamp(_cfg.BackgroundOpacity, 80, 235), 8, 12, 18)))
                    g.FillRectangle(bg, 0, 0, width, height);

                int y = pad;

                using (var accent = new SolidBrush(ColYellow))
                    g.FillRectangle(accent, 0, 0, (int)(3 * s), height);

                g.DrawString("性能监测", _fontTitle, _brText, pad, y);
                string gpuName = string.IsNullOrEmpty(sample.GpuName) ? "" : sample.GpuName;
                if (gpuName.Length > 22) gpuName = gpuName.Substring(0, 22);
                g.DrawString(gpuName, _fontSmall, _brDim, width - pad - g.MeasureString(gpuName, _fontSmall).Width, y + (int)(4 * s));
                y += titleH;

                // FPS 大字
                string fpsText = sample.Fps.HasValue ? $"{sample.Fps.Value:F0}" : "—";
                g.DrawString(fpsText, _fontBig, sample.Fps.HasValue ? _brGreen : _brDim, pad, y);
                var fpsSize = g.MeasureString(fpsText, _fontBig);
                string fpsHint = sample.Fps.HasValue ? "FPS" : "FPS · " + _perf.FpsStatus;
                g.DrawString(fpsHint, _fontSmall, _brDim, pad + fpsSize.Width + (int)(4 * s), y + (int)(16 * s));
                y += bigH;

                // CPU / GPU / 内存 / 网络
                string cpu = $"CPU {Fmt(sample.CpuLoad, "F0", "%")} · {Fmt(sample.CpuMhz, "F2", "GHz")} · {Fmt(sample.CpuTemp, "F0", "°C")}";
                g.DrawString(cpu, _fontRow, _brText, pad, y); y += rowH;

                string gpu = $"GPU {Fmt(sample.GpuLoad, "F0", "%")} · {Fmt(sample.GpuTemp, "F0", "°C")} · {Fmt(sample.GpuMhz, "F0", "MHz")}";
                g.DrawString(gpu, _fontRow, _brText, pad, y); y += rowH;

                string gpu2 = $"功耗 {Fmt(sample.GpuPower, "F1", "W")} · 显存 {Fmt(sample.GpuMemGb, "F1", "GB")} · 内存 {Fmt(sample.RamUsedGb, "F1", "GB")}";
                g.DrawString(gpu2, _fontRow, _brDim, pad, y); y += rowH;

                string net = $"网络 ↓ {Fmt(sample.NetDownMBs, "F2", "MB/s")}  ↑ {Fmt(sample.NetUpMBs, "F2", "MB/s")}";
                g.DrawString(net, _fontRow, _brDim, pad, y); y += rowH + (int)(4 * s);

                // FPS 曲线
                DrawChart(g, new Rectangle(pad, y, width - pad * 2, chartH), fpsHist, 0, Math.Max(60, MaxOf(fpsHist) * 1.15), ColLine);
                y += chartH + (int)(2 * s);

                // GPU 温度曲线
                DrawChart(g, new Rectangle(pad, y, width - pad * 2, chartH), tempHist, 30, 100, Color.FromArgb(255, 240, 150, 90));
            }

            var screen = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            if (_posX == int.MinValue)
            {
                _posX = _cfg.PerfPanelX >= 0 ? _cfg.PerfPanelX : (int)(16 * s);
                _posY = _cfg.PerfPanelY >= 0 ? _cfg.PerfPanelY : (int)(24 * s);
            }
            _posX = Math.Max(screen.Left, Math.Min(_posX, screen.Right - width));
            _posY = Math.Max(screen.Top, Math.Min(_posY, screen.Bottom - height));

            _lastX = _posX;
            _lastY = _posY;
            Blit(_buffer, _posX, _posY);
        }
        catch (Exception ex)
        {
            Program.Log("perf panel render: " + ex.Message);
        }
    }

    private static string Fmt(double? v, string fmt, string unit) =>
        v.HasValue ? v.Value.ToString(fmt) + " " + unit : "—";

    private static double MaxOf(IReadOnlyList<double> values)
    {
        double m = 0;
        foreach (var v in values) if (v > m) m = v;
        return m;
    }

    private void DrawChart(Graphics g, Rectangle rect, IReadOnlyList<double> values, double min, double max, Color color)
    {
        if (rect.Width <= 4 || rect.Height <= 4) return;

        using (var bg = new SolidBrush(Color.FromArgb(90, 20, 30, 42)))
            g.FillRectangle(bg, rect);

        if (values == null || values.Count < 2) return;

        double range = Math.Max(1, max - min);
        var pts = new List<PointF>(values.Count);
        for (int i = 0; i < values.Count; i++)
        {
            double v = Math.Clamp(values[i], min, max);
            float px = rect.Left + rect.Width * i / (float)(values.Count - 1);
            float py = rect.Bottom - (float)((v - min) / range * rect.Height);
            pts.Add(new PointF(px, py));
        }

        using var pen = new Pen(color, 2f) { LineJoin = LineJoin.Round };
        g.DrawLines(pen, pts.ToArray());
    }

    private void Blit(Bitmap bmp, int x, int y)
    {
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr oldObj = Native.SelectObject(memDc, hBitmap);

        try
        {
            var size = new Native.SIZE { CX = bmp.Width, CY = bmp.Height };
            var src = new Native.POINT { X = 0, Y = 0 };
            var dst = new Native.POINT { X = x, Y = y };
            var blend = new Native.BLENDFUNCTION
            {
                BlendOp = Native.AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = (byte)Math.Clamp(_cfg.WindowOpacity, 40, 255),
                AlphaFormat = Native.AC_SRC_ALPHA,
            };
            Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
        }
        finally
        {
            Native.SelectObject(memDc, oldObj);
            Native.DeleteObject(hBitmap);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _timer?.Stop();
        _buffer?.Dispose();
        _fontTitle?.Dispose(); _fontBig?.Dispose(); _fontRow?.Dispose(); _fontSmall?.Dispose();
        _brText?.Dispose(); _brDim?.Dispose(); _brGreen?.Dispose(); _brYellow?.Dispose(); _brRed?.Dispose(); _brLine?.Dispose();
        _penLine?.Dispose();
        base.OnFormClosing(e);
    }
}
