// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Management;

namespace GtaLatencyOsd;

/// <summary>
/// 性能监测：FPS（PresentMon）、CPU 负载/频率/温度、GPU（NVML）负载/温度/频率/功耗/显存、内存、网络。
/// 不加载任何内核驱动，避免和 BattlEye 冲突。
/// </summary>
public sealed class PerfMonitor : IDisposable
{
    // ---------------- NVML ----------------
    [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")]
    private static extern int NvmlInit();
    [DllImport("nvml.dll", EntryPoint = "nvmlShutdown")]
    private static extern int NvmlShutdown();
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetCount_v2")]
    private static extern int NvmlDeviceGetCount(out uint count);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
    private static extern int NvmlDeviceGetHandleByIndex(uint index, out IntPtr handle);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")]
    private static extern int NvmlGetTemp(IntPtr dev, int sensor, out uint temp);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetUtilizationRates")]
    private static extern int NvmlGetUtil(IntPtr dev, out NvmlUtil util);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetClockInfo")]
    private static extern int NvmlGetClock(IntPtr dev, int type, out uint mhz);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetPowerUsage")]
    private static extern int NvmlGetPower(IntPtr dev, out uint mw);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetMemoryInfo")]
    private static extern int NvmlGetMem(IntPtr dev, out NvmlMem mem);
    [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetName")]
    private static extern int NvmlGetName(IntPtr dev, StringBuilder name, uint len);

    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlUtil { public uint Gpu; public uint Memory; }
    [StructLayout(LayoutKind.Sequential)]
    private struct NvmlMem { public ulong Total; public ulong Free; public ulong Used; }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    public sealed class Sample
    {
        public double? Fps;
        public double? CpuLoad;
        public double? CpuMhz;
        public double? CpuTemp;
        public double? GpuLoad;
        public double? GpuTemp;
        public double? GpuMhz;
        public double? GpuPower;
        public double? GpuMemGb;
        public double? RamUsedGb;
        public double? NetDownMBs;
        public double? NetUpMBs;
        public string GpuName = "";
        public DateTime At = DateTime.Now;
    }

    private readonly object _lock = new();
    private Sample _current = new();
    private readonly List<double> _fpsHistory = new();
    private readonly List<double> _tempHistory = new();

    private IntPtr _gpu = IntPtr.Zero;
    private bool _nvmlOk;
    private bool _running;
    private Thread _thread;

    private long _prevIdle, _prevKernel, _prevUser;
    private DateTime _nextTempProbe = DateTime.MinValue;
    private double? _cpuTemp;
    private long _prevNetRecv = -1, _prevNetSent = -1;
    private DateTime _prevNetAt = DateTime.MinValue;

    private Process _presentMon;
    private double _fpsSumMs;
    private int _fpsFrames;
    private DateTime _fpsWindow = DateTime.Now;
    private DateTime _fpsLastFrameAt = DateTime.MinValue;

    public bool NvmlAvailable => _nvmlOk;
    public string FpsStatus { get; private set; } = "启动中";
    public string LastError { get; private set; } = "";

    public void Start()
    {
        if (_running) return;
        _running = true;

        try
        {
            if (NvmlInit() == 0)
            {
                NvmlDeviceGetCount(out uint count);
                if (count > 0 && NvmlDeviceGetHandleByIndex(0, out _gpu) == 0)
                {
                    _nvmlOk = true;
                    var sb = new StringBuilder(96);
                    NvmlGetName(_gpu, sb, 96);
                    _current.GpuName = sb.ToString();
                }
            }
        }
        catch { _nvmlOk = false; }

        _thread = new Thread(Loop) { IsBackground = true, Name = "perf-monitor" };
        _thread.Start();

        StartPresentMon();
    }

    public void Stop()
    {
        _running = false;
        StopPresentMon();
        try { if (_nvmlOk) NvmlShutdown(); } catch { }
    }

    public Sample Snapshot()
    {
        lock (_lock)
        {
            var s = new Sample
            {
                Fps = _current.Fps,
                CpuLoad = _current.CpuLoad,
                CpuMhz = _current.CpuMhz,
                CpuTemp = _current.CpuTemp,
                GpuLoad = _current.GpuLoad,
                GpuTemp = _current.GpuTemp,
                GpuMhz = _current.GpuMhz,
                GpuPower = _current.GpuPower,
                GpuMemGb = _current.GpuMemGb,
                RamUsedGb = _current.RamUsedGb,
                NetDownMBs = _current.NetDownMBs,
                NetUpMBs = _current.NetUpMBs,
                GpuName = _current.GpuName,
                At = _current.At,
            };
            return s;
        }
    }

    public (double[] fps, double[] temp) History()
    {
        lock (_lock)
        {
            return (_fpsHistory.ToArray(), _tempHistory.ToArray());
        }
    }

    private void Loop()
    {
        while (_running)
        {
            try
            {
                var s = new Sample { At = DateTime.Now };

                // CPU 负载
                if (GetSystemTimes(out long idle, out long kernel, out long user))
                {
                    if (_prevKernel != 0 || _prevUser != 0)
                    {
                        long dIdle = idle - _prevIdle;
                        long dKernel = kernel - _prevKernel;
                        long dUser = user - _prevUser;
                        long total = dKernel + dUser;
                        if (total > 0)
                            s.CpuLoad = Math.Round((1.0 - (double)dIdle / total) * 100.0, 0);
                    }
                    _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
                }

                s.CpuMhz = ReadCpuMhz();
                s.CpuTemp = ProbeCpuTemp();

                // 内存
                var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
                if (GlobalMemoryStatusEx(ref mem))
                    s.RamUsedGb = Math.Round((mem.ullTotalPhys - mem.ullAvailPhys) / 1024.0 / 1024 / 1024, 1);

                // GPU
                if (_nvmlOk)
                {
                    if (NvmlGetUtil(_gpu, out var util) == 0) s.GpuLoad = util.Gpu;
                    if (NvmlGetTemp(_gpu, 0, out uint t) == 0) s.GpuTemp = t;
                    if (NvmlGetClock(_gpu, 0, out uint mhz) == 0) s.GpuMhz = mhz;
                    if (NvmlGetPower(_gpu, out uint mw) == 0) s.GpuPower = Math.Round(mw / 1000.0, 1);
                    if (NvmlGetMem(_gpu, out var gm) == 0)
                        s.GpuMemGb = Math.Round(gm.Used / 1024.0 / 1024 / 1024, 1);
                }

                // 网络（所有 Up 的非回环网卡）
                long recv = 0, sent = 0;
                foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    try
                    {
                        var st = nic.GetIPStatistics();
                        recv += st.BytesReceived;
                        sent += st.BytesSent;
                    }
                    catch { }
                }

                var now = DateTime.Now;
                if (_prevNetRecv >= 0 && (now - _prevNetAt).TotalSeconds > 0.2)
                {
                    double sec = (now - _prevNetAt).TotalSeconds;
                    s.NetDownMBs = Math.Round((recv - _prevNetRecv) / 1024.0 / 1024 / sec, 2);
                    s.NetUpMBs = Math.Round((sent - _prevNetSent) / 1024.0 / 1024 / sec, 2);
                }
                _prevNetRecv = recv; _prevNetSent = sent; _prevNetAt = now;

                // FPS：PresentMon 每秒统计一次
                if ((now - _fpsWindow).TotalSeconds >= 1.0)
                {
                    double? fps = null;
                    lock (_lock)
                    {
                        // 用「平均帧时间」换算 FPS：先对 msBetweenPresents 求均值，再 1000/均值。
                        // 旧实现累加 1000/帧时间 再平均，会让高帧率帧权重过大，FPS 虚高。
                        if (_fpsFrames >= 3 && _fpsSumMs > 0)
                        {
                            double avgMs = _fpsSumMs / _fpsFrames;
                            if (avgMs >= 1.0 && avgMs <= 1000.0)
                                fps = Math.Round(1000.0 / avgMs, 0);
                        }
                        _fpsSumMs = 0;
                        _fpsFrames = 0;
                    }

                    // 超过 1.5 秒没有新帧，认为游戏不在出帧（最小化/退到后台/已退出）
                    if ((now - _fpsLastFrameAt).TotalSeconds > 1.5) fps = null;
                    s.Fps = fps;
                    _fpsWindow = now;
                }
                else
                {
                    lock (_lock) s.Fps = _current.Fps;
                }

                lock (_lock)
                {
                    _current = s;
                    if (s.Fps.HasValue) { _fpsHistory.Add(s.Fps.Value); if (_fpsHistory.Count > 120) _fpsHistory.RemoveAt(0); }
                    if (s.GpuTemp.HasValue) { _tempHistory.Add(s.GpuTemp.Value); if (_tempHistory.Count > 120) _tempHistory.RemoveAt(0); }
                }
            }
            catch (Exception ex) { LastError = ex.Message; }

            Thread.Sleep(1000);
        }
    }

    private double? ProbeCpuTemp()
    {
        if (DateTime.Now < _nextTempProbe) return _cpuTemp;
        _nextTempProbe = DateTime.Now.AddSeconds(10);
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI",
                "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature");
            foreach (ManagementBaseObject mo in searcher.Get())
            {
                var raw = Convert.ToDouble(mo["CurrentTemperature"]);
                _cpuTemp = Math.Round(raw / 10.0 - 273.15, 1);
                break;
            }
        }
        catch { _cpuTemp = null; }
        return _cpuTemp;
    }

    private static double? ReadCpuMhz()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var mhz = key?.GetValue("~MHz");
            if (mhz is int v) return Math.Round(v / 1000.0, 2);
        }
        catch { }
        return null;
    }

    // ---------------- PresentMon FPS ----------------

    private void StartPresentMon()
    {
        try
        {
            var exe = FindPresentMon();
            if (exe == null) { Program.Log("perf: PresentMon not found, FPS disabled"); return; }

            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            foreach (var arg in new[]
            {
                // 不过滤进程：PresentMon 在找不到目标进程时会直接退出（code=1），
                // 改为抓全部，再在 CSV 里按进程名筛选 GTA5。
                "--v1_metrics", "--output_stdout", "--no_console_stats",
                "--stop_existing_session", "--session_name", "GTAOSD_FPS", "--no_track_input",
            })
                psi.ArgumentList.Add(arg);

            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.Exited += (_, __) =>
            {
                try
                {
                    int code = p.HasExited ? p.ExitCode : -999;
                    FpsStatus = code == 0 ? "PresentMon 已退出" : (UdpPeerCapture.IsElevated ? "PresentMon 启动失败" : "FPS 需要管理员权限");
                    Program.Log($"perf: PresentMon exited code={code}, elevated={UdpPeerCapture.IsElevated}");
                    if (code != 0)
                    {
                        try
                        {
                            var diag = RunPresentMonDiagnostics(3);
                            Program.Log("perf: auto diag -> " + diag);
                        }
                        catch { }
                    }
                }
                catch { }
            };
            p.OutputDataReceived += (_, e) => OnPresentLine(e.Data);
            p.ErrorDataReceived += (_, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data)) return;
                Program.Log("presentmon: " + e.Data);
            };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            _presentMon = p;
            Program.Log("perf: PresentMon started " + exe);
        }
        catch (Exception ex)
        {
            Program.Log("perf: PresentMon failed " + ex.Message);
        }
    }

    private void StopPresentMon()
    {
        try
        {
            if (_presentMon != null && !_presentMon.HasExited)
        {
            try { _presentMon.Kill(true); } catch { }
            FpsStatus = "已停止";
        }
        }
        catch { }
        _presentMon = null;
    }

    private int _msIndex = -1;
    private int _appIndex = -1;

    private void OnPresentLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        try
        {
            if (_msIndex < 0)
            {
                if (!line.StartsWith("Application", StringComparison.OrdinalIgnoreCase)) return;
                var cols = line.Split(',');
                _appIndex = Array.FindIndex(cols, c => c.Trim().Equals("Application", StringComparison.OrdinalIgnoreCase));
                _msIndex = Array.FindIndex(cols, c => c.Trim().Equals("msBetweenPresents", StringComparison.OrdinalIgnoreCase));
                if (_msIndex < 0) _msIndex = Array.FindIndex(cols, c => c.Trim().Equals("MsBetweenPresents", StringComparison.OrdinalIgnoreCase));
                if (_msIndex < 0) _msIndex = Array.FindIndex(cols, c => c.Trim().Equals("FrameTime", StringComparison.OrdinalIgnoreCase));
                Program.Log($"perf: PresentMon header parsed, msIndex={_msIndex}");
                return;
            }

            var parts = line.Split(',');
            if (parts.Length <= _msIndex) return;

            if (_appIndex >= 0 && _appIndex < parts.Length)
            {
                var app = parts[_appIndex];
                bool target = app.Contains("GTA5", StringComparison.OrdinalIgnoreCase);
                if (!target) return;
            }
            if (!double.TryParse(parts[_msIndex], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out double ms)) return;

            // 过滤异常帧时间：<0.2ms（明显错误）或 >1000ms（切场景/卡顿尖峰）
            if (ms < 0.2 || ms > 1000.0) return;

            lock (_lock)
            {
                var nowT = DateTime.Now;
                // 中间断流超过 1 秒，重新开窗，避免把加载画面计入平均
                if ((nowT - _fpsLastFrameAt).TotalSeconds > 1.0)
                {
                    _fpsSumMs = 0;
                    _fpsFrames = 0;
                }
                _fpsLastFrameAt = nowT;
                _fpsSumMs += ms;
                _fpsFrames++;
            }
        }
        catch { }
    }

    private static string FindPresentMon()
    {
        // 1) winget 安装的官方 PresentMon Console（最可靠，会打印明确错误）
        try
        {
            var winget = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Microsoft\WinGet\Packages");
            if (Directory.Exists(winget))
            {
                foreach (var dir in Directory.GetDirectories(winget, "Intel.PresentMon*"))
                {
                    var exe = Path.Combine(dir, "presentmon.exe");
                    if (File.Exists(exe)) return exe;
                }
            }
        }
        catch { }

        // 2) 程序目录自带
        var local = Path.Combine(AppContext.BaseDirectory, "PresentMon_x64.exe");
        if (File.Exists(local)) return local;
        var local2 = Path.Combine(AppContext.BaseDirectory, "presentmon.exe");
        if (File.Exists(local2)) return local2;

        // 3) NVIDIA/Intel 自带
        var candidates = new[]
        {
            @"C:\Program Files\NVIDIA Corporation\FrameViewSDK\bin\PresentMon_x64.exe",
            @"C:\Program Files\Intel\PresentMonSharedService\PresentMon_x64.exe",
        };
        foreach (var c in candidates) { try { if (File.Exists(c)) return c; } catch { } }
        return null;
    }

    /// <summary>诊断：同步跑一次 PresentMon，把 stdout/stderr/退出码写到 app 目录。</summary>
    public string RunPresentMonDiagnostics(int seconds = 4)
    {
        var exe = FindPresentMon();
        if (exe == null) return "找不到 PresentMon_x64.exe";

        var path = Path.Combine(AppContext.BaseDirectory, "presentmon-diag.txt");
        var sb = new StringBuilder();
        sb.AppendLine("exe: " + exe);
        sb.AppendLine("elevated: " + UdpPeerCapture.IsElevated);
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var a in new[] { "--v1_metrics", "--output_stdout", "--no_console_stats",
                         "--stop_existing_session", "--session_name", "GTAOSD_DIAG",
                         "--timed", seconds.ToString() })
                psi.ArgumentList.Add(a);

            using var p = Process.Start(psi);
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit(seconds * 1000 + 5000);

            sb.AppendLine("exit: " + (p.HasExited ? p.ExitCode : -999));
            sb.AppendLine("--- stdout ---");
            sb.AppendLine(stdout.Length > 4000 ? stdout.Substring(0, 4000) : stdout);
            sb.AppendLine("--- stderr ---");
            sb.AppendLine(stderr);
        }
        catch (Exception ex)
        {
            sb.AppendLine("EX: " + ex);
        }

        try { File.WriteAllText(path, sb.ToString()); } catch { }
        Program.Log("perf diag written: " + path);
        return path;
    }

    public void Dispose() => Stop();
}
