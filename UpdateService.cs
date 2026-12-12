using System.Net.Http;
using System.Text.Json;

namespace GtaLatencyOsd;

/// <summary>GitHub Release 信息。</summary>
public sealed class ReleaseInfo
{
    public string Tag = "";
    public string Name = "";
    public string Body = "";
    public string HtmlUrl = "";
    public string ExeUrl = "";
    public bool Prerelease;
    public Version Version;
}

/// <summary>
/// 更新通道：从 GitHub Releases 读取版本，比较当前程序版本。
/// - stable：只提示正式版
/// - beta：正式版 + 预发布版
/// 只做“提示 + 跳转下载页”，不静默替换 exe。
/// </summary>
public static class UpdateService
{
    private const string Repo = "hgd212/gta5-latency-osd";
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("GtaLatencyOsd/" + CurrentVersion());
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    public static Version CurrentVersion()
    {
        var v = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        return v ?? new Version(1, 0, 0);
    }

    public static async Task<(ReleaseInfo release, bool newer)> CheckAsync(string channel)
    {
        string url = $"https://api.github.com/repos/{Repo}/releases?per_page=30";
        using var resp = await Http.GetAsync(url).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"GitHub API HTTP {(int)resp.StatusCode}");

        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("GitHub 返回格式异常");

        bool beta = string.Equals(channel, "beta", StringComparison.OrdinalIgnoreCase);
        Version current = CurrentVersion();
        ReleaseInfo best = null;

        foreach (var r in doc.RootElement.EnumerateArray())
        {
            if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
            bool pre = r.TryGetProperty("prerelease", out var p) && p.GetBoolean();
            if (pre && !beta) continue;

            string tag = r.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            if (!TryParseVersion(tag, out var ver)) continue;

            if (best == null || ver > best.Version)
            {
                best = new ReleaseInfo
                {
                    Tag = tag,
                    Name = r.TryGetProperty("name", out var n) ? n.GetString() ?? tag : tag,
                    Body = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "",
                    HtmlUrl = r.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "",
                    Prerelease = pre,
                    Version = ver,
                };

                if (r.TryGetProperty("assets", out var assets))
                {
                    foreach (var a in assets.EnumerateArray())
                    {
                        string an = a.TryGetProperty("name", out var nm) ? nm.GetString() ?? "" : "";
                        if (an.Equals("GtaLatencyOsd.exe", StringComparison.OrdinalIgnoreCase))
                        {
                            best.ExeUrl = a.TryGetProperty("browser_download_url", out var du) ? du.GetString() ?? "" : "";
                            break;
                        }
                    }
                }
            }
        }

        if (best == null) return (null, false);
        return (best, best.Version > current);
    }

    public static bool TryParseVersion(string tag, out Version version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(tag)) return false;
        string s = tag.Trim().TrimStart('v', 'V');
        int cut = s.IndexOfAny(new[] { '-', '+', ' ' });
        if (cut > 0) s = s.Substring(0, cut);

        var parts = s.Split('.');
        if (parts.Length < 2) return false;
        if (!int.TryParse(parts[0], out int major)) return false;
        if (!int.TryParse(parts[1], out int minor)) return false;
        int build = 0, rev = 0;
        if (parts.Length > 2 && !int.TryParse(parts[2], out build)) build = 0;
        if (parts.Length > 3 && !int.TryParse(parts[3], out rev)) rev = 0;

        version = new Version(major, minor, build, rev);
        return true;
    }
}
