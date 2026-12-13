// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace GtaLatencyOsd;

/// <summary>
/// 读取加速器（UU / 迅游 / 奇游 / 雷神…）的隧道延迟：
/// 1) 优先截取 UU 的悬浮球/主窗口，用 Windows OCR 识别界面上显示的 ms 数值（这是 UU 自己测的端到端隧道延迟）；
/// 2) 同时测量“本机 → 加速器服务器”的入口 RTT，作为识别失败时的补充。
/// </summary>
public sealed class UuAccelerator : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;
        public uint RemoteAddr;
        public uint RemotePort;
        public uint OwningPid;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string cls, string title);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr h, out RECT r);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr h);

    [DllImport("user32.dll")]
    private static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);

    private readonly AppConfig _cfg;
    private readonly string _ocrScript;
    private readonly string _tempDir;

    private Thread _thread;
    private volatile bool _running;

    public int? TunnelMs { get; private set; }
    public int? EntryMs { get; private set; }
    public string Status { get; private set; } = "未检测";
    public DateTime LastUpdate { get; private set; }

    public UuAccelerator(AppConfig cfg, string ocrScript)
    {
        _cfg = cfg;
        _ocrScript = ocrScript;
        _tempDir = Path.Combine(Path.GetTempPath(), "GtaLatencyOsd");
        try { Directory.CreateDirectory(_tempDir); } catch { }
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "uu-accelerator" };
        _thread.Start();
    }

    public void Stop() => _running = false;

    public void Dispose() => Stop();

    private void Loop()
    {
        while (_running)
        {
            try
            {
                EntryMs = ReadEntryRtt();
                int? tunnel = null;
                if (File.Exists(_ocrScript))
                    tunnel = TryReadOverlay();

                if (tunnel.HasValue)
                {
                    TunnelMs = tunnel;
                    Status = "已读取加速器延迟";
                }
                else if (EntryMs.HasValue)
                {
                    Status = "仅入口延迟（未读到加速器显示值）";
                }
                else
                {
                    Status = "未检测到加速器";
                }
                LastUpdate = DateTime.Now;
            }
            catch { }

            for (int i = 0; i < Math.Max(2, _cfg.UuOcrIntervalSeconds) && _running; i++)
                Thread.Sleep(1000);
        }
    }

    /// <summary>本机 → UU 服务器（UU 进程的 443 远端）的 TCP 握手 RTT。</summary>
    private int? ReadEntryRtt()
    {
        var pids = new HashSet<int>();
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (UdpPeerCapture.IsAcceleratorProcess(p.ProcessName)) pids.Add(p.Id);
                }
                catch { }
            }
        }
        catch { }
        if (pids.Count == 0) return null;

        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, 2, 4, 0); // TCP_TABLE_OWNER_PID_CONNECTIONS
        if (size <= 0) return null;

        var buffer = Marshal.AllocHGlobal(size);
        var targets = new List<(string ip, int port)>();
        try
        {
            if (GetExtendedTcpTable(buffer, ref size, false, 2, 4, 0) != 0) return null;
            int count = Marshal.ReadInt32(buffer);
            int rowSize = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();
            for (int i = 0; i < count; i++)
            {
                var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(buffer + 4 + i * rowSize);
                if (!pids.Contains((int)row.OwningPid)) continue;
                if (row.RemoteAddr == 0) continue;
                int remotePort = ((int)(row.RemotePort & 0xFF) << 8) | (int)((row.RemotePort >> 8) & 0xFF);
                if (remotePort <= 0) continue;
                var ip = new IPAddress(BitConverter.GetBytes(row.RemoteAddr)).ToString();
                if (ip.StartsWith("127.") || ip.StartsWith("192.168.") || ip.StartsWith("10.") || ip.StartsWith("172.") || ip.StartsWith("169.254.")) continue;
                if (!targets.Any(t => t.ip == ip)) targets.Add((ip, remotePort));
            }
        }
        finally { Marshal.FreeHGlobal(buffer); }

        int? best = null;
        foreach (var (ip, port) in targets.Take(4))
        {
            int? rtt = TcpRtt(ip, port, 1200) ?? TcpRtt(ip, 443, 1200);
            if (!rtt.HasValue)
            {
                try
                {
                    using var ping = new System.Net.NetworkInformation.Ping();
                    var reply = ping.Send(ip, 800);
                    if (reply.Status == System.Net.NetworkInformation.IPStatus.Success) rtt = (int)reply.RoundtripTime;
                }
                catch { }
            }
            if (rtt.HasValue && (!best.HasValue || rtt < best)) best = rtt;
        }
        return best;
    }

    private static int? TcpRtt(string ip, int port, int timeoutMs)
    {
        try
        {
            using var c = new TcpClient();
            var sw = Stopwatch.StartNew();
            var task = c.ConnectAsync(ip, port);
            if (!task.Wait(timeoutMs)) return null;
            sw.Stop();
            return (int)sw.Elapsed.TotalMilliseconds;
        }
        catch { return null; }
    }

    /// <summary>截 UU 悬浮球/窗口 → 放大 3 倍 → Windows OCR → 取“xx ms”。</summary>
    private int _missStreak;

    private int? TryReadOverlay()
    {
        // 只截 UU 的小悬浮窗；主窗口（CEF）又大又读不到数字，且截图很耗 CPU，直接跳过
        var candidates = new (string cls, string title)[]
        {
            ("BALL_PING", "PING_FORM"),
            ("BALL_FORM", "BALL_FORM"),
        };

        foreach (var (cls, title) in candidates)
        {
            IntPtr hwnd = FindWindow(cls, title);
            if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd)) continue;

            using var bmp = CaptureWindow(cls, title);
            if (bmp == null) continue;

            using var big = new Bitmap(bmp.Width * 3, bmp.Height * 3);
            using (var g = Graphics.FromImage(big))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(bmp, 0, 0, big.Width, big.Height);
            }

            string png = Path.Combine(_tempDir, "uu-overlay.png");
            big.Save(png, ImageFormat.Png);

            string text = RunOcr(png);
            if (string.IsNullOrWhiteSpace(text)) continue;

            var m = Regex.Match(text, @"(\d{1,3})\s*(?:ms|MS|Ms|毫秒)");
            if (m.Success && int.TryParse(m.Groups[1].Value, out int ms) && ms > 0 && ms < 500)
                return ms;
        }
        return null;
    }

    private string RunOcr(string imagePath)
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -File \"{_ocrScript}\" -Path \"{imagePath}\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var p = Process.Start(psi);
            if (p == null) return "";
            string output = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(8000)) { try { p.Kill(); } catch { } }
            return output;
        }
        catch { return ""; }
    }

    private static Bitmap CaptureWindow(string cls, string title)
    {
        IntPtr h = FindWindow(cls, title);
        if (h == IntPtr.Zero) return null;
        if (!GetWindowRect(h, out var r)) return null;

        int w = r.Right - r.Left;
        int hh = r.Bottom - r.Top;
        // 悬浮球一般很小；超过 500x300 的一定不是我们要的窗口，避免大图 OCR 拖慢 CPU
        if (w <= 0 || hh <= 0 || w > 500 || hh > 300) return null;

        var bmp = new Bitmap(w, hh, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            bool ok = false;
            IntPtr hdc = g.GetHdc();
            try { ok = PrintWindow(h, hdc, 2); } catch { }
            g.ReleaseHdc(hdc);

            if (!ok || IsMostlyBlack(bmp))
            {
                if (IsWindowVisible(h))
                {
                    try { g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, hh)); } catch { }
                }
            }
        }
        return IsMostlyBlack(bmp) ? null : bmp;
    }

    private static bool IsMostlyBlack(Bitmap bmp)
    {
        // 用 LockBits 代替逐像素 GetPixel（GetPixel 非常慢）
        var rect = new Rectangle(0, 0, bmp.Width, bmp.Height);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int samples = 0, dark = 0;
            unsafe
            {
                byte* ptr = (byte*)data.Scan0;
                for (int y = 0; y < bmp.Height; y += 4)
                {
                    byte* row = ptr + y * data.Stride;
                    for (int x = 0; x < bmp.Width; x += 4)
                    {
                        int i = x * 4;
                        samples++;
                        if (row[i] < 12 && row[i + 1] < 12 && row[i + 2] < 12) dark++;
                    }
                }
            }
            return samples > 0 && dark > samples * 0.95;
        }
        finally { bmp.UnlockBits(data); }
    }
}
