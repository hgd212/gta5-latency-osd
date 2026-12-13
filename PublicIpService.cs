// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace GtaLatencyOsd;

/// <summary>
/// 查询本机当前的公网出口 IP。
/// - 加速器（迅游 TUN / UU 全局）接管流量时，这里拿到的就是加速器出口 IP
/// - 直连时就是本机宽带的公网 IP
/// </summary>
public sealed class PublicIpService : IDisposable
{
    private readonly HttpClient _http;
    private readonly int _intervalSeconds;
    private Thread _thread;
    private volatile bool _running;

    public string PublicIp { get; private set; } = "";
    public DateTime LastUpdate { get; private set; } = DateTime.MinValue;
    public string Status { get; private set; } = "未查询";

    public PublicIpService(int intervalSeconds = 60)
    {
        _intervalSeconds = Math.Clamp(intervalSeconds, 20, 600);
        var handler = new HttpClientHandler { UseProxy = false };
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
        _http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "GtaLatencyOsd/1.0");
    }

    public void Start()
    {
        if (_running) return;
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "public-ip" };
        _thread.Start();
    }

    public void Stop() => _running = false;

    private void Loop()
    {
        while (_running)
        {
            Fetch();
            for (int i = 0; i < _intervalSeconds && _running; i++) Thread.Sleep(1000);
        }
    }

    /// <summary>
    /// 立即查询一次（后台线程调用）。并发问 3 家 IP 服务：
    /// - 结果一致 → 可信
    /// - 不一致 → 取多数，Status 标记“多源不一致”，避免单一服务缓存/CDN 返回错值
    /// </summary>
    public void Fetch()
    {
        var urls = new[]
        {
            "https://api.ipify.org?format=json",
            "https://ifconfig.me/ip",
            "https://ipinfo.io/ip",
            "https://api.myip.com",
        };

        var tasks = new List<Task<string>>();
        foreach (var url in urls)
        {
            tasks.Add(Task.Run(() =>
            {
                try { return _http.GetStringAsync(url).GetAwaiter().GetResult(); }
                catch { return ""; }
            }));
        }

        try { Task.WaitAll(tasks.ToArray(), 12000); } catch { }

        var ips = new List<string>();
        foreach (var t in tasks)
        {
            if (t.Status != TaskStatus.RanToCompletion) continue;
            string ip = ExtractIp(t.Result);
            if (!string.IsNullOrEmpty(ip) && IPAddress.TryParse(ip, out var addr) && !addr.IsIPv6LinkLocal)
                ips.Add(ip);
        }

        if (ips.Count == 0)
        {
            Status = "查询失败";
            return;
        }

        var grouped = ips.GroupBy(x => x).OrderByDescending(g => g.Count()).ToList();
        PublicIp = grouped[0].Key;
        LastUpdate = DateTime.Now;

        if (grouped.Count == 1)
            Status = "已获取";
        else
            Status = "多源不一致：" + string.Join(" / ", grouped.Select(g => g.Key));
    }

    private static string ExtractIp(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.Trim();

        if (text.StartsWith("{"))
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("ip", out var ipEl)) return ipEl.GetString();
            }
            catch { }
        }

        var m = System.Text.RegularExpressions.Regex.Match(text, @"\b\d{1,3}(?:\.\d{1,3}){3}\b");
        return m.Success ? m.Value : null;
    }

    public void Dispose()
    {
        Stop();
        _http.Dispose();
    }
}
