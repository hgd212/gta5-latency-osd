using System.Text;
using System.Text.RegularExpressions;

namespace GtaLatencyOsd;

/// <summary>
/// 从本地 Rockstar / Social Club / Launcher 日志里读出当前登录的 R* ID（Social Club 昵称）。
/// 只读日志文本，不注入游戏、不读游戏内存。
///
/// 兼容性：
///   - 固定路径：Documents\Rockstar Games\Social Club\*.log、Launcher\launcher*.log
///   - 动态扫描：Documents / %LOCALAPPDATA% / %PROGRAMDATA% 下的 Rockstar Games 目录（限深度）
///   - 编码：自动识别 BOM（UTF-8/UTF-16），否则按 UTF-8 → 系统 ANSI 依次尝试
///   - 每 30 秒或日志变化时刷新；找不到文件时每 120 秒重新扫描
///   - 可在设置里手动填写 R* ID 覆盖（RockstarIdOverride）
/// </summary>
public sealed class RockstarIdService
{
    private static readonly Regex[] Patterns =
    {
        new(@"Signed in online to profile:\s*([A-Za-z0-9_.\-]{2,40})", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"Signed in as[:\s]+([A-Za-z0-9_.\-]{2,40})", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"profile\s*name\s*[:=]\s*([A-Za-z0-9_.\-]{2,40})", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bprofile\s*[:=]\s*([A-Za-z0-9_.\-]{2,40})", RegexOptions.IgnoreCase | RegexOptions.Compiled),
    };

    private readonly List<string> _files = new();
    private DateTime _nextScan = DateTime.MinValue;
    private DateTime _nextRescan = DateTime.MinValue;
    private DateTime _lastWrite = DateTime.MinValue;

    public string Id { get; private set; } = "";
    public string Source { get; private set; } = "";

    public RockstarIdService()
    {
        Rescan();
    }

    /// <summary>每秒可调用；内部限频。</summary>
    public void Refresh()
    {
        var now = DateTime.Now;
        if (now < _nextScan) return;
        _nextScan = now.AddSeconds(30);

        try
        {
            // 没找到过有效 ID 且文件列表为空/过期 → 重新扫描
            if (Id.Length == 0 && (now >= _nextRescan || _files.Count == 0))
                Rescan();

            string bestFile = null;
            DateTime bestTime = DateTime.MinValue;
            foreach (var f in _files)
            {
                try
                {
                    var t = File.GetLastWriteTime(f);
                    if (t > bestTime) { bestTime = t; bestFile = f; }
                }
                catch { }
            }

            if (bestFile == null) return;
            if (Id.Length > 0 && bestTime == _lastWrite) return;

            string text = ReadTail(bestFile, 256 * 1024);
            if (string.IsNullOrEmpty(text)) return;

            string found = "";
            foreach (var re in Patterns)
            {
                var ms = re.Matches(text);
                if (ms.Count > 0) found = ms[ms.Count - 1].Groups[1].Value.Trim();
                if (found.Length > 0) break;
            }

            if (found.Length > 0)
            {
                if (!string.Equals(found, Id, StringComparison.Ordinal))
                    Program.Log($"rockstar id: {found} (from {bestFile})");

                Id = found;
                Source = bestFile;
                _lastWrite = bestTime;
            }
        }
        catch { }
    }

    private void Rescan()
    {
        _nextRescan = DateTime.Now.AddSeconds(120);
        _files.Clear();

        try
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            AddDir(Path.Combine(docs, "Rockstar Games"), 3);
        }
        catch { }

        try { AddDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rockstar Games"), 4); } catch { }
        try { AddDir(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Rockstar Games"), 4); } catch { }

        // Social Club 日志优先
        _files.Sort((a, b) =>
        {
            int Score(string p) => p.IndexOf("socialclub", StringComparison.OrdinalIgnoreCase) >= 0 ? 0 : 1;
            int c = Score(a).CompareTo(Score(b));
            if (c != 0) return c;
            try { return File.GetLastWriteTime(b).CompareTo(File.GetLastWriteTime(a)); } catch { return 0; }
        });
    }

    private void AddDir(string root, int maxDepth)
    {
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
        try
        {
            var stack = new Stack<(string dir, int depth)>();
            stack.Push((root, 0));

            while (stack.Count > 0)
            {
                var (dir, depth) = stack.Pop();
                if (depth > maxDepth) continue;

                try
                {
                    foreach (var f in Directory.GetFiles(dir, "*.log"))
                    {
                        try
                        {
                            if (new FileInfo(f).Length > 0)
                                _files.Add(f);
                        }
                        catch { }
                    }

                    foreach (var sub in Directory.GetDirectories(dir))
                        stack.Push((sub, depth + 1));
                }
                catch { }
            }
        }
        catch { }
    }

    private static string ReadTail(string path, int maxBytes)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            long len = fs.Length;
            long start = Math.Max(0, len - maxBytes);
            fs.Seek(start, SeekOrigin.Begin);

            var buffer = new byte[len - start];
            int read = fs.Read(buffer, 0, buffer.Length);
            if (read <= 0) return "";

            // BOM 检测
            if (read >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF)
                return Encoding.UTF8.GetString(buffer, 3, read - 3);
            if (read >= 2 && buffer[0] == 0xFF && buffer[1] == 0xFE)
                return Encoding.Unicode.GetString(buffer, 2, read - 2);
            if (read >= 2 && buffer[0] == 0xFE && buffer[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(buffer, 2, read - 2);

            // UTF-8 严格解码失败则回退系统 ANSI
            try
            {
                var strict = new UTF8Encoding(false, true);
                return strict.GetString(buffer, 0, read);
            }
            catch
            {
                return Encoding.Default.GetString(buffer, 0, read);
            }
        }
        catch { return ""; }
    }
}
