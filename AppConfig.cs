// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GtaLatencyOsd;

public sealed class TargetConfig
{
    /// <summary>显示名称，例如 “→ Rockstar ROS”。</summary>
    public string Name { get; set; } = "";

    /// <summary>主机名或 IP；“auto” 表示本机默认网关。</summary>
    public string Host { get; set; } = "";

    /// <summary>TCP 模式下的端口。</summary>
    public int Port { get; set; } = 443;

    /// <summary>icmp 或 tcp。</summary>
    public string Mode { get; set; } = "icmp";

    public int WarnMs { get; set; } = 80;
    public int BadMs { get; set; } = 160;

    /// <summary>每 N 个采样周期探测一次（TCP 目标默认稀疏一些，避免频繁连接）。</summary>
    public int EveryTicks { get; set; } = 1;

    /// <summary>ICMP 被拦截时的 TCP 兜底端口（0 = 不兜底；DNS 一般用 53）。</summary>
    public int FallbackTcpPort { get; set; } = 0;
}

public sealed class AppConfig
{
    public List<TargetConfig> Targets { get; set; } = new();
    public string TraceTarget { get; set; } = "prod.ros.rockstargames.com";

    /// <summary>逐跳追踪周期（秒）。</summary>
    public int TraceIntervalSeconds { get; set; } = 60;
    /// <summary>采样周期（毫秒）。</summary>
    public int IntervalMs { get; set; } = 1000;
    /// <summary>单次探测超时（毫秒）。</summary>
    public int ProbeTimeoutMs { get; set; } = 1500;
    /// <summary>滑动窗口样本数。</summary>
    public int SampleWindow { get; set; } = 30;

    public int WindowX { get; set; } = -1;   // -1 = 贴右边缘
    public int WindowY { get; set; } = 24;
    public float Scale { get; set; } = 1.0f;
    public int BackgroundOpacity { get; set; } = 205;

    /// <summary>抓取 GTA5 的 UDP 会话，显示战局对端 / 中继 IP 的 RTT（需要管理员权限）。</summary>
    public bool EnablePeerCapture { get; set; } = true;

    /// <summary>延迟曲线保留的采样点数（约等于秒数）。</summary>
    public int ChartSamples { get; set; } = 120;

    /// <summary>离线 IP 库路径（ip2region xdb），空 = app\data\ip2region_v4.xdb。</summary>
    public string GeoIpPath { get; set; } = "";

    /// <summary>对端消失多少秒算战局结束。</summary>
    public int SessionGapSeconds { get; set; } = 8;

    /// <summary>CSV 导出与历史采样上限（秒）。</summary>
    public int SampleHistory { get; set; } = 3600;

    /// <summary>CSV 导出目录，空 = app\exports。</summary>
    public string CsvExportDir { get; set; } = "";

    /// <summary>偏好区域：自动 / 亚服 / 欧服 / 美服。</summary>
    public string PreferredRegion { get; set; } = "自动";


    /// <summary>显示/隐藏热键（默认 Ctrl+Shift+F9，避开 Cheat Engine 的 Ctrl+Alt 组合）。</summary>
    public string HotkeyToggle { get; set; } = "Ctrl+Shift+F9";

    /// <summary>暂停热键（默认 Ctrl+Shift+F10）。</summary>
    public string HotkeyPause { get; set; } = "Ctrl+Shift+F10";


    /// <summary>悬浮窗整体不透明度（40-255，同时作用于文字与背景）。</summary>
    public int WindowOpacity { get; set; } = 255;

    /// <summary>性能面板开关热键。</summary>
    public string HotkeyPerfPanel { get; set; } = "Ctrl+Shift+F11";

    /// <summary>手动指定 R* ID（留空则自动从 Rockstar 日志读取）。</summary>
    public string RockstarIdOverride { get; set; } = "";

    /// <summary>更新通道：stable（正式版）/ beta（含预发布）。</summary>
    public string UpdateChannel { get; set; } = "stable";

    /// <summary>启动时检查更新（每 24 小时最多一次）。</summary>
    public bool CheckUpdateOnStart { get; set; } = true;

    /// <summary>上次检查更新的 UTC 时间（ISO8601）。</summary>
    public string LastUpdateCheckUtc { get; set; } = "";

    /// <summary>显示左侧性能监测面板（FPS/CPU/GPU/内存/网络）。</summary>
    public bool EnablePerfPanel { get; set; } = true;

    /// <summary>性能面板 X 坐标，-1 = 默认左侧。</summary>
    public int PerfPanelX { get; set; } = -1;

    /// <summary>性能面板 Y 坐标，-1 = 默认顶部。</summary>
    public int PerfPanelY { get; set; } = -1;

    /// <summary>保持置顶（防止被 Cheat Engine 等置顶窗口盖住）。</summary>
    public bool KeepTopmost { get; set; } = true;

    /// <summary>随游戏启动：常驻后台，只在 GTA5 运行时显示悬浮窗并抓包。</summary>
    public bool StartWithGame { get; set; } = true;

    /// <summary>读取 UU 加速器隧道延迟（OCR 悬浮球显示值 + 入口 RTT）。</summary>
    public bool EnableUuLatency { get; set; } = true;

    /// <summary>读取 UU 界面的间隔（秒）。</summary>
    public int UuOcrIntervalSeconds { get; set; } = 15;

    /// <summary>卡云提醒开关。</summary>
    public bool EnableStuckAlert { get; set; } = true;

    /// <summary>多少秒没有战局连接就判定“疑似卡云”。</summary>
    public int StuckCloudWarningSeconds { get; set; } = 120;

    /// <summary>战局进度条的参考时长（分钟）。</summary>
    public int SessionTargetMinutes { get; set; } = 30;

    /// <summary>“同步卡住”判定：已有对端但流量持续过低多少秒后提醒。</summary>
    public int SyncStuckSeconds { get; set; } = 60;

    /// <summary>只在检测到 GTA5 进程时显示悬浮窗。</summary>
    public bool HideWhenGameMissing { get; set; } = false;
    public string[] GameProcesses { get; set; } = { "GTA5_Enhanced", "GTA5" };

    [JsonIgnore] public string SavePath { get; set; }

    public static AppConfig Default() => new()
    {
        Targets = new List<TargetConfig>
        {
            new() { Name = "本机 → 网关",      Host = "auto",                          Mode = "icmp", WarnMs = 5,   BadMs = 20,  EveryTicks = 2 },
            new() { Name = "→ 阿里 DNS",       Host = "223.5.5.5",                     Port = 53, Mode = "auto", WarnMs = 40,  BadMs = 90,  EveryTicks = 2, FallbackTcpPort = 53 },
            new() { Name = "→ 腾讯 DNS",       Host = "119.29.29.29",                  Port = 53, Mode = "auto", WarnMs = 40,  BadMs = 90,  EveryTicks = 2, FallbackTcpPort = 53 },
            new() { Name = "→ Rockstar ROS",  Host = "prod.ros.rockstargames.com",    Port = 443, Mode = "tcp", WarnMs = 150, BadMs = 260, EveryTicks = 3 },
            new() { Name = "→ 云服务 CDN",     Host = "prod.cloud.rockstargames.com",  Port = 443, Mode = "tcp", WarnMs = 150, BadMs = 260, EveryTicks = 5 },
            new() { Name = "→ Social Club",   Host = "socialclub.rockstargames.com",  Port = 443, Mode = "tcp", WarnMs = 150, BadMs = 260, EveryTicks = 5 },
        }
    };

    public static AppConfig LoadOrCreate(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (cfg != null)
                {
                    cfg.Normalize();
                    cfg.SavePath = path;
                    return cfg;
                }
            }
        }
        catch
        {
            // 配置损坏时回落到默认值（原文件会被备份）
            try { File.Copy(path, path + ".bad", true); } catch { }
        }

        var def = Default();
        def.Normalize();
        def.SavePath = path;
        def.Save();
        return def;
    }

    public void Normalize()
    {
        if (Targets == null || Targets.Count == 0) Targets = Default().Targets;
        if (IntervalMs < 200) IntervalMs = 200;
        if (ProbeTimeoutMs < 200) ProbeTimeoutMs = 200;
        if (SampleWindow < 5) SampleWindow = 5;
        if (TraceIntervalSeconds < 10) TraceIntervalSeconds = 10;
        if (Scale < 0.5f) Scale = 0.5f;
        if (Scale > 2.5f) Scale = 2.5f;
        if (ChartSamples < 20) ChartSamples = 20;
        if (ChartSamples > 600) ChartSamples = 600;
        if (SessionGapSeconds < 3) SessionGapSeconds = 3;
        if (SessionGapSeconds > 120) SessionGapSeconds = 120;
        if (SampleHistory < 60) SampleHistory = 60;
        if (SampleHistory > 21600) SampleHistory = 21600;
        if (string.IsNullOrWhiteSpace(PreferredRegion)) PreferredRegion = "自动";
        if (UuOcrIntervalSeconds < 5) UuOcrIntervalSeconds = 5;
        if (StuckCloudWarningSeconds < 30) StuckCloudWarningSeconds = 30;
        if (StuckCloudWarningSeconds > 1800) StuckCloudWarningSeconds = 1800;
        if (SyncStuckSeconds < 20) SyncStuckSeconds = 20;
        if (SyncStuckSeconds > 600) SyncStuckSeconds = 600;
        if (SessionTargetMinutes < 5) SessionTargetMinutes = 5;
        if (SessionTargetMinutes > 240) SessionTargetMinutes = 240;
        if (BackgroundOpacity < 40) BackgroundOpacity = 40;
        if (BackgroundOpacity > 255) BackgroundOpacity = 255;
        if (string.IsNullOrWhiteSpace(UpdateChannel)) UpdateChannel = "stable";
        UpdateChannel = UpdateChannel.Trim().ToLowerInvariant();
        if (UpdateChannel != "stable" && UpdateChannel != "beta") UpdateChannel = "stable";
        if (WindowOpacity < 40) WindowOpacity = 40;
        if (WindowOpacity > 255) WindowOpacity = 255;
        if (GameProcesses == null || GameProcesses.Length == 0) GameProcesses = new[] { "GTA5_Enhanced", "GTA5" };

        // 旧版本可能残留 EVE 目标/进程，升级时自动清理
        if (Targets != null)
            Targets.RemoveAll(x => x.Name != null && x.Name.Contains("EVE", StringComparison.OrdinalIgnoreCase));
        if (GameProcesses != null)
            GameProcesses = GameProcesses.Where(p => !string.Equals(p, "eve-online", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(p, "exefile", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(p, "evelauncher", StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (var t in Targets)
        {
            if (string.IsNullOrWhiteSpace(t.Mode)) t.Mode = "icmp";
            t.Mode = t.Mode.Trim().ToLowerInvariant();
            if (t.EveryTicks < 1) t.EveryTicks = 1;
            if (t.Port <= 0 || t.Port > 65535) t.Port = 443;
            if (t.FallbackTcpPort < 0 || t.FallbackTcpPort > 65535) t.FallbackTcpPort = 0;
        }
    }

    public void Save()
    {
        if (string.IsNullOrEmpty(SavePath)) return;
        try
        {
            File.WriteAllText(SavePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch { }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}
