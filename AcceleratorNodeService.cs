using System.Text;
using System.Text.RegularExpressions;

namespace GtaLatencyOsd;

/// <summary>
/// 从加速器本地配置/日志里推断当前节点地区（香港 / 日本 / 美国 …）。
/// 只读文本，不碰网络、不读游戏内存。
///
/// 说明：进程级加速时本机 HTTP 不走隧道，无法直接观测出口 IP；
/// 节点地区只能靠加速器自己保存的配置/日志推断，面板会标注“识别”。
/// </summary>
public sealed class AcceleratorNodeService
{
    private sealed record RegionRule(string Name, Regex Pattern, int Weight);

    private static readonly RegionRule[] Rules =
    {
        new("香港", new Regex(@"香港|Hong\s*Kong|\bHK\b|HK[-_ ]?(?:HY|HKT|Node|\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled), 3),
        new("日本", new Regex(@"日本|Japan|东京|Tokyo|大阪|Osaka|\bJP\b|JP[-_ ]?(?:HY|Node|\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled), 3),
        new("美国", new Regex(@"美国|United\s*States|洛杉矶|Los\s*Angeles|纽约|New\s*York|西雅图|Seattle|\bUS\b|US[-_ ]?(?:LA|NY|Node|\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled), 3),
        new("新加坡", new Regex(@"新加坡|Singapore|\bSG\b|SG[-_ ]?(?:HY|Node|\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled), 3),
        new("韩国", new Regex(@"韩国|Korea|首尔|Seoul|\bKR\b|KR[-_ ]?(?:HY|Node|\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled), 3),
        new("台湾", new Regex(@"台湾|臺灣|Taiwan|台北|Taipei|\bTW\b|TW[-_ ]?(?:HY|Node|\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled), 3),
        new("欧洲", new Regex(@"欧洲|Germany|Frankfurt|London|Netherlands|Amsterdam|\bEU\b|EU[-_ ]?(?:Node|\d)", RegexOptions.IgnoreCase | RegexOptions.Compiled), 3),
        new("俄罗斯", new Regex(@"俄罗斯|Russia|Moscow|莫斯科|\bRU\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), 3),
        new("澳大利亚", new Regex(@"澳大利亚|Australia|Sydney|悉尼|\bAU\b", RegexOptions.IgnoreCase | RegexOptions.Compiled), 3),
    };

    private static readonly string[] VendorDirs =
    {
        "netease", "uu", "xunyou", "xy", "qiyou", "leigod", "leishen",
        "tencent", "qqacc", "dolphin", "haitun", "8lag", "zoogame", "heybox", "biubiu",
    };

    private DateTime _nextScan = DateTime.MinValue;
    private string _lastSource = "";

    public string Node { get; private set; } = "";
    public string Source { get; private set; } = "";

    /// <summary>每 30 秒或加速器激活时刷新。</summary>
    public void Refresh(bool acceleratorActive)
    {
        var now = DateTime.Now;
        if (now < _nextScan) return;
        _nextScan = now.AddSeconds(30);
        if (!acceleratorActive) return;

        try
        {
            var files = new List<(string path, DateTime time)>();
            foreach (var root in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                         Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                         Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                     })
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;

                foreach (var dir in Directory.GetDirectories(root))
                {
                    string name = Path.GetFileName(dir).ToLowerInvariant();
                    if (!VendorDirs.Any(v => name.Contains(v))) continue;

                    CollectFiles(dir, files, 0, 3);
                    if (files.Count > 400) break;
                }
            }

            if (files.Count == 0)
            {
                if (now - _nextScan > TimeSpan.FromMinutes(5)) { Node = ""; Source = ""; }
                return;
            }

            // 最近修改的优先
            var best = files.OrderByDescending(f => f.time).Take(30);
            var scores = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string bestSource = "";

            foreach (var (path, _) in best)
            {
                string text = ReadHead(path, 512 * 1024);
                if (string.IsNullOrEmpty(text)) continue;

                foreach (var rule in Rules)
                {
                    int n = rule.Pattern.Matches(text).Count;
                    if (n == 0) continue;

                    scores.TryGetValue(rule.Name, out int cur);
                    scores[rule.Name] = cur + Math.Min(n, 20) * rule.Weight;
                    if (string.IsNullOrEmpty(bestSource)) bestSource = path;
                }
            }

            if (scores.Count == 0)
            {
                if (now - _nextScan > TimeSpan.FromMinutes(5)) { Node = ""; Source = ""; }
                return;
            }

            var top = scores.OrderByDescending(kv => kv.Value).First();
            // 需要有一定置信度，避免单次误匹配
            if (top.Value < 3)
            {
                if (now - _nextScan > TimeSpan.FromMinutes(5)) { Node = ""; Source = ""; }
                return;
            }

            if (!string.Equals(Node, top.Key, StringComparison.Ordinal) ||
                !string.Equals(_lastSource, bestSource, StringComparison.OrdinalIgnoreCase))
            {
                Program.Log($"accelerator node ~ {top.Key} (score={top.Value}, from {bestSource})");
                _lastSource = bestSource;
            }

            Node = top.Key;
            Source = bestSource;
        }
        catch { }
    }

    private static void CollectFiles(string dir, List<(string, DateTime)> files, int depth, int maxDepth)
    {
        if (depth > maxDepth) return;
        try
        {
            foreach (var f in Directory.GetFiles(dir))
            {
                try
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext is not (".json" or ".ini" or ".log" or ".xml" or ".cfg" or ".conf" or ".txt" or ".dat"))
                        continue;

                    var info = new FileInfo(f);
                    if (info.Length <= 0 || info.Length > 4 * 1024 * 1024) continue;
                    if (DateTime.Now - info.LastWriteTime > TimeSpan.FromDays(3)) continue;

                    files.Add((f, info.LastWriteTime));
                }
                catch { }
            }

            foreach (var sub in Directory.GetDirectories(dir))
                CollectFiles(sub, files, depth + 1, maxDepth);
        }
        catch { }
    }

    private static string ReadHead(string path, int maxBytes)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            int len = (int)Math.Min(fs.Length, maxBytes);
            var buf = new byte[len];
            int read = fs.Read(buf, 0, len);
            if (read <= 0) return "";

            if (read >= 3 && buf[0] == 0xEF && buf[1] == 0xBB && buf[2] == 0xBF)
                return Encoding.UTF8.GetString(buf, 3, read - 3);
            if (read >= 2 && buf[0] == 0xFF && buf[1] == 0xFE)
                return Encoding.Unicode.GetString(buf, 2, read - 2);

            try { return new UTF8Encoding(false, true).GetString(buf, 0, read); }
            catch { return Encoding.Default.GetString(buf, 0, read); }
        }
        catch { return ""; }
    }
}
