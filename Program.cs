// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Diagnostics;
using System.Windows.Forms;

namespace GtaLatencyOsd;

internal static class Program
{
    private static readonly string LogPath = Path.Combine(AppContext.BaseDirectory, "startup.log");

    internal static void Log(string msg)
    {
        try
        {
            File.AppendAllText(LogPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} {msg}{Environment.NewLine}");
        }
        catch { }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        try
        {
            Log("Main start, args=" + string.Join(" ", args));
            ApplicationConfiguration.Initialize();

            var dir = AppContext.BaseDirectory;
            var cfgPath = Path.Combine(dir, "config.json");
            var cfg = AppConfig.LoadOrCreate(cfgPath);
            Log($"config loaded, targets={cfg.Targets.Count}, peerCapture={cfg.EnablePeerCapture}");


            bool noElevate = Environment.GetEnvironmentVariable("GTAOSD_NO_ELEVATE") == "1";
            bool wantsAdmin = (cfg.EnablePeerCapture
                              || args.Contains("--install-autostart")
                              || args.Contains("--remove-autostart")) && !noElevate;

            // 自动提权：需要抓包或管理自启时，以管理员身份重启自身
            if (wantsAdmin && !UdpPeerCapture.IsElevated)
            {
                Log("not elevated, trying relaunch as admin");
                if (TryRelaunchElevated(args))
                {
                    Log("relaunch requested, exiting");
                    return;
                }
                Log("relaunch cancelled/failed, continue unelevated");
            }

            if (args.Contains("--install-autostart"))
            {
                bool ok = AutostartManager.Enable();
                Log("install autostart: " + ok);
                MessageBox.Show(ok ? "已添加开机自启（计划任务 GtaLatencyOsd）。" : "添加开机自启失败，请确认以管理员身份运行。",
                    "GTA5 延迟悬浮窗", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                return;
            }

            if (args.Contains("--remove-autostart"))
            {
                bool ok = AutostartManager.Disable();
                Log("remove autostart: " + ok);
                MessageBox.Show(ok ? "已取消开机自启。" : "取消开机自启失败。",
                    "GTA5 延迟悬浮窗", MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                return;
            }

            string instanceSuffix = Environment.GetEnvironmentVariable("GTAOSD_INSTANCE_SUFFIX") ?? "";
            using var mutex = new Mutex(true, "GtaLatencyOsd.SingleInstance" + instanceSuffix, out bool createdNew);
            if (!createdNew)
            {
                // 已有实例：把它显示出来，然后退出（不再弹“已经在运行”）
                IntPtr hwnd = Native.FindWindow(null, "GTA5 延迟悬浮窗");
                if (hwnd != IntPtr.Zero)
                {
                    Native.ShowWindow(hwnd, 5); // SW_SHOW
                    Native.SetForegroundWindow(hwnd);
                }
                return;
            }

            using var engine = new LatencyEngine(cfg);
            engine.Start();
            Log("engine started");

            using var capture = new UdpPeerCapture();
            if (cfg.EnablePeerCapture && !cfg.StartWithGame) capture.Start();
            Log($"peer capture: available={capture.Available} status={capture.Status}");

            string geoPath = string.IsNullOrWhiteSpace(cfg.GeoIpPath)
                ? Path.Combine(AppContext.BaseDirectory, "data", "ip2region_v4.xdb")
                : cfg.GeoIpPath;
            using var geo = new GeoIpService(geoPath);
            Log($"geoip: available={geo.Available} path={geoPath}");

            string exportDir = string.IsNullOrWhiteSpace(cfg.CsvExportDir)
                ? Path.Combine(AppContext.BaseDirectory, "exports")
                : cfg.CsvExportDir;
            var tracker = new SessionTracker(cfg.SampleHistory, cfg.SessionGapSeconds, exportDir);

            using var uu = new UuAccelerator(cfg, Path.Combine(AppContext.BaseDirectory, "uu-ocr.ps1"));
            if (cfg.EnableUuLatency) uu.Start();
            Log($"uu accelerator: enabled={cfg.EnableUuLatency}");

            using var perf = new PerfMonitor();
            perf.Start();
            Log("perf monitor started (nvml=" + perf.NvmlAvailable + ")");

            using var publicIp = new PublicIpService(60);
            publicIp.Start();
            Log("public ip service started");

            var form = new OverlayForm(engine, cfg, capture, geo, tracker, uu, publicIp, perf);

            Application.ThreadException += (_, e) => Log("ThreadException: " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("UnhandledException: " + e.ExceptionObject);

            Application.Run(form);
            Log("Application.Run exited");
        }
        catch (Exception ex)
        {
            Log("FATAL: " + ex);
            MessageBox.Show(ex.ToString(), "GTA5 延迟悬浮窗 - 启动失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static bool TryRelaunchElevated(string[] args)
    {
        try
        {
            var psi = new ProcessStartInfo(Application.ExecutablePath)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory,
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false; // 用户在 UAC 上点了“否”
        }
    }
}
