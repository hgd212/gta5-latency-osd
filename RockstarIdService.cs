using System.Text.RegularExpressions;

namespace GtaLatencyOsd;

/// <summary>
/// 从本地 Rockstar / Social Club 日志里读出当前登录的 R* ID（Social Club 昵称）。
/// 只读日志文本，不注入游戏、不读游戏内存。
///
/// 数据来源（按修改时间取最新）：
///   %USERPROFILE%\Documents\Rockstar Games\Social Club\socialclub_launcher.log
///   %USERPROFILE%\Documents\Rockstar Games\Social Club\socialclub.log
///   %USERPROFILE%\Documents\Rockstar Games\Launcher\launcher*.log
/// </summary>
public sealed class RockstarIdService
{
    private static readonly Regex[] Patterns =
    {
        new(@"Signed in online to profile:\s*([A-Za-z0-9_.\-]{2,40})", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"Signed in as[:\s]+([A-Za-z0-9_.\-]{2,40})", RegexOptions.IgnoreCase | RegexOptions.Compiled),
        new(@"\bprofile\s*[:=]\s*([A-Za-z0-9_.\-]{2,40})", RegexOptions.IgnoreCase | RegexOptions.Compiled),
    };

    private readonly List<string> _files = new();
    private DateTime _nextScan = DateTime.MinValue;
    private DateTime _lastWrite = DateTime.MinValue;

    public string Id { get; private set; } = "";
    public string Source { get; private set; } = "";

    public RockstarIdService()
    {
        try
        {
            string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            AddIfExists(Path.Combine(docs, "Rockstar Games", "Social Club", "socialclub_launcher.log"));
            AddIfExists(Path.Combine(docs, "Rockstar Games", "Social Club", "socialclub.log"));

            string launcher = Path.Combine(docs, "Rockstar Games", "Launcher");
            if (Directory.Exists(launcher))
            {
                foreach (var f in Directory.GetFiles(launcher, "launcher*.log")
                             .OrderByDescending(File.GetLastWriteTime)
                             .Take(4))
                    _files.Add(f);
            }
        }
        catch { }
    }

    private void AddIfExists(string path)
    {
        try { if (File.Exists(path)) _files.Add(path); } catch { }
    }

    /// <summary>每秒可调用；内部限频 30 秒或文件变化时才真正读盘。</summary>
    public void Refresh()
    {
        var now = DateTime.Now;
        if (now < _nextScan) return;
        _nextScan = now.AddSeconds(30);

        try
        {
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

            // 文件没变且已有 ID：不重复读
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
                    Program.Log($"rockstar id: {found} (from {Path.GetFileName(bestFile)})");

                Id = found;
                Source = bestFile;
                _lastWrite = bestTime;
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
            using var sr = new StreamReader(fs);
            return sr.ReadToEnd();
        }
        catch { return ""; }
    }
}
