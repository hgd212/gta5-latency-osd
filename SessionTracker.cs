// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Text;

namespace GtaLatencyOsd;

public sealed class SampleRow
{
    public DateTime Time;
    public double? Ros;
    public double? Peer;
    public string PeerIp = "";
    public bool Spike;
}

public sealed class SessionRecord
{
    public DateTime Start;
    public DateTime End;
    public double AvgRos;
    public double AvgPeer;
    public double MinRos;
    public double MaxRos;
    public int Samples;
    public string Peers = "";
    public TimeSpan Duration => End - Start;
}

/// <summary>
/// 采样历史、卡顿标记、战局（会话）识别与 CSV 导出。
/// </summary>
public sealed class SessionTracker
{
    private readonly object _sync = new();
    private readonly List<SampleRow> _samples = new();
    private readonly List<SessionRecord> _sessions = new();

    private bool _inSession;
    private DateTime _sessionStart;
    private DateTime _lastPeerSeen = DateTime.MinValue;
    private readonly List<double> _rosVals = new();
    private readonly List<double> _peerVals = new();
    private readonly HashSet<string> _peerIps = new(StringComparer.OrdinalIgnoreCase);
    private string _lastPeerIp = "";

    private readonly int _maxSamples;
    private readonly int _sessionGapSeconds;
    private readonly string _exportDir;

    public SessionTracker(int maxSamples, int sessionGapSeconds, string exportDir)
    {
        _maxSamples = Math.Clamp(maxSamples, 60, 21600);
        _sessionGapSeconds = Math.Clamp(sessionGapSeconds, 3, 120);
        _exportDir = exportDir;
    }

    public void Tick(double? ros, double? peer, string peerIp)
    {
        lock (_sync)
        {
            // 卡顿判定：与最近 20 个 ROS 样本均值比较
            bool spike = false;
            if (ros.HasValue)
            {
                double sum = 0;
                int n = 0;
                for (int i = _samples.Count - 1; i >= 0 && n < 20; i--)
                {
                    if (_samples[i].Ros.HasValue) { sum += _samples[i].Ros.Value; n++; }
                }
                if (n >= 5)
                {
                    double avg = sum / n;
                    spike = ros.Value > avg * 1.5 + 30;
                }
            }

            var row = new SampleRow
            {
                Time = DateTime.Now,
                Ros = ros,
                Peer = peer,
                PeerIp = peerIp ?? "",
                Spike = spike,
            };
            _samples.Add(row);
            if (_samples.Count > _maxSamples) _samples.RemoveAt(0);

            // 战局识别：出现对端即开局；对端消失超过阈值即结束
            if (!string.IsNullOrEmpty(peerIp))
            {
                _lastPeerSeen = row.Time;
                if (!_inSession)
                {
                    _inSession = true;
                    _sessionStart = row.Time;
                    _rosVals.Clear();
                    _peerVals.Clear();
                    _peerIps.Clear();
                }
                _lastPeerIp = peerIp;
                _peerIps.Add(peerIp);
                if (peer.HasValue) _peerVals.Add(peer.Value);
            }

            if (_inSession && ros.HasValue) _rosVals.Add(ros.Value);

            if (_inSession && (DateTime.Now - _lastPeerSeen).TotalSeconds > _sessionGapSeconds)
                EndSessionLocked(DateTime.Now);
        }
    }

    private void EndSessionLocked(DateTime end)
    {
        _inSession = false;
        if (_rosVals.Count == 0 && _peerVals.Count == 0) return;

        var rec = new SessionRecord
        {
            Start = _sessionStart,
            End = end,
            AvgRos = _rosVals.Count > 0 ? _rosVals.Average() : 0,
            MinRos = _rosVals.Count > 0 ? _rosVals.Min() : 0,
            MaxRos = _rosVals.Count > 0 ? _rosVals.Max() : 0,
            AvgPeer = _peerVals.Count > 0 ? _peerVals.Average() : 0,
            Samples = _rosVals.Count,
            Peers = string.Join(" / ", _peerIps.Take(4)),
        };

        _sessions.Add(rec);
        if (_sessions.Count > 50) _sessions.RemoveAt(0);
        AppendSessionCsv(rec);
    }

    public (TimeSpan duration, double? avgRos, double? avgPeer, int samples)? CurrentSession
    {
        get
        {
            lock (_sync)
            {
                if (!_inSession) return null;
                var dur = DateTime.Now - _sessionStart;
                return (dur,
                        _rosVals.Count > 0 ? _rosVals.Average() : (double?)null,
                        _peerVals.Count > 0 ? _peerVals.Average() : (double?)null,
                        _rosVals.Count);
            }
        }
    }

    public SessionRecord LastSession
    {
        get { lock (_sync) return _sessions.Count > 0 ? _sessions[^1] : null; }
    }

    public List<SampleRow> GetSamples(int count)
    {
        lock (_sync)
        {
            int take = Math.Min(count, _samples.Count);
            return _samples.Skip(_samples.Count - take).ToList();
        }
    }

    public List<SessionRecord> GetSessions(int count = 5)
    {
        lock (_sync) return _sessions.Skip(Math.Max(0, _sessions.Count - count)).ToList();
    }

    public string ExportCsv()
    {
        List<SampleRow> rows;
        lock (_sync) rows = _samples.ToList();

        Directory.CreateDirectory(_exportDir);
        string path = Path.Combine(_exportDir, $"latency_{DateTime.Now:yyyyMMdd_HHmmss}.csv");

        var sb = new StringBuilder();
        sb.AppendLine("time,ros_ms,peer_ip,peer_ms,spike");
        foreach (var r in rows)
        {
            sb.AppendLine(string.Join(",",
                r.Time.ToString("yyyy-MM-dd HH:mm:ss"),
                r.Ros.HasValue ? r.Ros.Value.ToString("F0") : "",
                r.PeerIp,
                r.Peer.HasValue ? r.Peer.Value.ToString("F0") : "",
                r.Spike ? "1" : "0"));
        }

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        return path;
    }

    private void AppendSessionCsv(SessionRecord r)
    {
        try
        {
            Directory.CreateDirectory(_exportDir);
            string path = Path.Combine(_exportDir, "sessions.csv");
            bool exists = File.Exists(path);
            var sb = new StringBuilder();
            if (!exists)
                sb.AppendLine("start,end,duration_s,samples,avg_ros_ms,min_ros_ms,max_ros_ms,avg_peer_ms,peers");
            sb.AppendLine(string.Join(",",
                r.Start.ToString("yyyy-MM-dd HH:mm:ss"),
                r.End.ToString("yyyy-MM-dd HH:mm:ss"),
                r.Duration.TotalSeconds.ToString("F0"),
                r.Samples,
                r.AvgRos.ToString("F0"),
                r.MinRos.ToString("F0"),
                r.MaxRos.ToString("F0"),
                r.AvgPeer.ToString("F0"),
                "\"" + r.Peers.Replace("\"", "'") + "\""));
            File.AppendAllText(path, sb.ToString(), new UTF8Encoding(true));
        }
        catch { }
    }
}
