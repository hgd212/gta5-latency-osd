// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using IP2Region.Net.Abstractions;
using IP2Region.Net.XDB;

namespace GtaLatencyOsd;

/// <summary>
/// 离线 IP 归属地：基于 ip2region xdb（Country|Province|City|ISP|iso）。
/// 数据文件默认在 app\data\ip2region_v4.xdb，缺失时自动降级为空结果。
/// </summary>
public sealed class GeoIpService : IDisposable
{
    private readonly ISearcher _searcher;
    private readonly Dictionary<string, (string text, string iso)> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();

    public bool Available { get; }
    public string SourcePath { get; }

    public GeoIpService(string path)
    {
        SourcePath = path;
        try
        {
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                _searcher = new Searcher(CachePolicy.Content, path);
                Available = true;
            }
        }
        catch
        {
            Available = false;
        }
    }

    /// <summary>返回 “国家 省 市 运营商” 形式的描述，查不到返回空串。</summary>
    public string Lookup(string ip) => Lookup2(ip).text;

    /// <summary>返回 (描述, ISO 国家码)。</summary>
    public (string text, string iso) Lookup2(string ip)
    {
        if (!Available || string.IsNullOrWhiteSpace(ip)) return ("", "");

        lock (_sync)
        {
            if (_cache.TryGetValue(ip, out var cached)) return cached;
        }

        string result = "";
        string iso = "";
        try
        {
            var raw = _searcher.Search(ip); // 例：中国|浙江省|杭州市|阿里云|CN
            if (!string.IsNullOrEmpty(raw))
            {
                var parts = raw.Split('|')
                    .Select(p => p.Trim())
                    .Where(p => p.Length > 0 && p != "0")
                    .ToList();

                if (parts.Count > 0 && parts[^1].Length == 2 && parts[^1].All(char.IsUpper))
                {
                    iso = parts[^1];
                    parts.RemoveAt(parts.Count - 1);
                }

                result = string.Join(" ", parts.Distinct());
            }
        }
        catch
        {
            result = "";
            iso = "";
        }

        var value = (result, iso);
        lock (_sync) _cache[ip] = value;
        return value;
    }

    public void Dispose()
    {
        try { (_searcher as IDisposable)?.Dispose(); } catch { }
    }
}
