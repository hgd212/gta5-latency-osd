// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
namespace GtaLatencyOsd;

/// <summary>
/// 按对端 IP 的 ISO 国家码粗略划分“亚服 / 欧服 / 美服 / 其他”。
/// 注意：GTA Online 是 P2P，没有真正可选区服，“区服”由战局主机/中继和你所在区域的对端决定。
/// </summary>
public static class Regions
{
    public const string Auto = "自动";
    public const string Asia = "亚服";
    public const string Europe = "欧服";
    public const string America = "美服";
    public const string Other = "其他";

    public static readonly string[] All = { Asia, Europe, America, Other };
    public static readonly string[] Selectable = { Auto, Asia, Europe, America };

    private static readonly HashSet<string> AsiaIso = new(StringComparer.OrdinalIgnoreCase)
    {
        "CN", "HK", "TW", "MO", "JP", "KR", "SG", "MY", "TH", "VN", "PH", "ID", "IN", "PK", "BD", "LK", "NP", "KH", "LA", "MM", "MN", "BN",
    };

    private static readonly HashSet<string> EuropeIso = new(StringComparer.OrdinalIgnoreCase)
    {
        "GB", "DE", "FR", "NL", "IT", "ES", "PT", "PL", "CZ", "SK", "AT", "CH", "SE", "NO", "DK", "FI", "IE", "BE", "LU",
        "HU", "RO", "BG", "GR", "HR", "SI", "RS", "UA", "LT", "LV", "EE", "IS", "MT", "CY", "AL", "BA", "MK", "ME", "MD", "BY",
    };

    private static readonly HashSet<string> AmericaIso = new(StringComparer.OrdinalIgnoreCase)
    {
        "US", "CA", "MX", "BR", "AR", "CL", "CO", "PE", "VE", "EC", "UY", "PY", "BO", "CR", "PA", "DO", "GT", "SV", "HN", "NI", "CU", "JM", "TT",
    };

    public static string Of(string iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return Other;
        if (AsiaIso.Contains(iso)) return Asia;
        if (EuropeIso.Contains(iso)) return Europe;
        if (AmericaIso.Contains(iso)) return America;
        return Other;
    }

    private static readonly string[] AsiaNodeKeys = { "日本", "新加坡", "香港", "台湾", "韩国", "印度", "越南", "泰国", "JP", "SG", "HK", "TW", "KR", "IN", "VN", "TH" };
    private static readonly string[] EuropeNodeKeys = { "法国", "德国", "英国", "荷兰", "俄罗斯", "土耳其", "波兰", "瑞士", "瑞典", "芬兰", "挪威", "意大利", "西班牙", "FR", "DE", "UK", "GB", "NL", "RU", "TR", "PL", "CH", "SE", "FI", "NO", "IT", "ES" };
    private static readonly string[] AmericaNodeKeys = { "美国", "加拿大", "墨西哥", "巴西", "US", "LA", "CA", "MX", "BR" };

    /// <summary>按代理节点名（如“日本JP-HY2”“美国USLA-A”）粗略判断区域。</summary>
    public static string OfNode(string node)
    {
        if (string.IsNullOrWhiteSpace(node)) return Other;
        foreach (var k in AsiaNodeKeys)
            if (node.Contains(k, StringComparison.OrdinalIgnoreCase)) return Asia;
        foreach (var k in AmericaNodeKeys)
            if (node.Contains(k, StringComparison.OrdinalIgnoreCase)) return America;
        foreach (var k in EuropeNodeKeys)
            if (node.Contains(k, StringComparison.OrdinalIgnoreCase)) return Europe;
        return Other;
    }

    private static readonly string[] CloudIspKeys =
    {
        "微软", "Microsoft", "Azure", "亚马逊", "Amazon", "AWS", "谷歌", "Google",
        "Akamai", "Cloudflare", "阿里云", "Alibaba", "腾讯云", "Tencent", "华为云", "Huawei",
        "Oracle", "DigitalOcean", "Vultr", "Linode", "OVH", "Hetzner", "Leaseweb",
        "Cogent", "Zenlayer", "UCloud", "金山云", "百度云", "Baidu", "数据中心", "Data Center", "IDC",
    };

    /// <summary>判断归属地是否云厂商/机房（多半是游戏中继，而不是玩家）。</summary>
    public static bool IsCloudIsp(string geo)
    {
        if (string.IsNullOrWhiteSpace(geo)) return false;
        foreach (var k in CloudIspKeys)
            if (geo.Contains(k, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    public static string Tag(string region) => region switch
    {
        Asia => "亚",
        Europe => "欧",
        America => "美",
        _ => "他",
    };
}
