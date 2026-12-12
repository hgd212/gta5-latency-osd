// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
namespace GtaLatencyOsd;

public enum SessionPhase
{
    NoGame,
    Connecting,   // 有游戏、没对端：连接 / 匹配 / 卡云
    Syncing,      // 已有对端但流量不稳：进局同步
    InSession,    // 稳定战局
    Ending,       // 对端消失，结算 / 退出
}

/// <summary>
/// 战局进度状态机：
///   NoGame → Connecting → Syncing → InSession → Ending → Connecting
///
/// 判定依据（每秒）：
///   - gameRunning：游戏进程是否在跑
///   - peers：抓到的战局对端数量
///   - kbps：游戏 UDP 流量（KB/s）
///
/// 卡云判定：
///   - Connecting 持续超过 StuckCloudWarningSeconds（默认 120s）→ 疑似卡云
///   - Syncing 持续超过 syncStuckSeconds（默认 60s）且流量仍很低 → 同步卡住
/// 进入战局判定：
///   - peers ≥ 1 且（kbps ≥ 8 或 peers ≥ 3）连续 3 秒 → InSession
/// </summary>
public sealed class SessionMonitor
{
    private const double MinSessionKbps = 8.0;
    private const int EnterSessionSeconds = 3;

    private readonly int _stuckSeconds;
    private readonly int _targetMinutes;
    private readonly int _syncStuckSeconds;

    private SessionPhase _phase = SessionPhase.NoGame;
    private DateTime _phaseStart = DateTime.Now;
    private DateTime _sessionStart = DateTime.Now;
    private DateTime _loadStart = DateTime.Now;
    private DateTime _lastSessionEnd = DateTime.MinValue;
    private bool _hadSession;
    private bool _stuckNotified;
    private DateTime _enterCandidateSince = DateTime.MinValue;
    private double _loadSeconds = -1;
    private DateTime _enteredAt = DateTime.MinValue;

    public SessionPhase Phase => _phase;
    public TimeSpan PhaseElapsed => DateTime.Now - _phaseStart;
    public TimeSpan SessionDuration => _phase == SessionPhase.InSession ? DateTime.Now - _sessionStart : TimeSpan.Zero;
    public bool Stuck { get; private set; }
    public int Peers { get; private set; }
    public double Kbps { get; private set; }
    public bool CaptureAvailable { get; private set; }

    /// <summary>本次进局耗时（秒）；未知为 -1。</summary>
    public double LoadSeconds => _loadSeconds;

    public SessionMonitor(int stuckSeconds, int targetMinutes, int syncStuckSeconds = 60)
    {
        _stuckSeconds = Math.Clamp(stuckSeconds, 30, 1800);
        _targetMinutes = Math.Clamp(targetMinutes, 5, 240);
        _syncStuckSeconds = Math.Clamp(syncStuckSeconds, 20, 600);
    }

    /// <summary>每秒调用一次；返回本次是否刚触发“卡云 / 同步卡住”提醒。</summary>
    public bool Update(bool gameRunning, int peers, double kbps, bool captureAvailable)
    {
        Peers = peers;
        Kbps = kbps;
        CaptureAvailable = captureAvailable;

        var now = DateTime.Now;

        if (!gameRunning)
        {
            if (_phase != SessionPhase.NoGame)
            {
                SetPhase(SessionPhase.NoGame, now);
                _loadSeconds = -1;
            }
            Stuck = false;
            return false;
        }

        if (_phase == SessionPhase.NoGame)
        {
            _loadStart = now;
            SetPhase(SessionPhase.Connecting, now);
        }

        // 对端消失
        if (peers <= 0)
        {
            _enterCandidateSince = DateTime.MinValue;

            switch (_phase)
            {
                case SessionPhase.InSession:
                    SetPhase(SessionPhase.Ending, now);
                    break;
                case SessionPhase.Ending when (now - _phaseStart).TotalSeconds > 6:
                    _lastSessionEnd = now;
                    SetPhase(SessionPhase.Connecting, now);
                    break;
                case SessionPhase.Ending:
                    break;
                case SessionPhase.Syncing:
                    // 同步阶段掉回 0 对端，回到连接中（保留本次加载起点）
                    SetPhase(SessionPhase.Connecting, now);
                    break;
            }

            bool connectingStuck = _phase == SessionPhase.Connecting
                && captureAvailable
                && (now - _phaseStart).TotalSeconds >= _stuckSeconds;

            bool justStuck = false;
            if (connectingStuck && !_stuckNotified)
            {
                _stuckNotified = true;
                justStuck = true;
            }
            if (!connectingStuck) _stuckNotified = false;

            Stuck = connectingStuck;
            return justStuck;
        }

        // 有对端
        if (_phase == SessionPhase.Connecting || _phase == SessionPhase.Ending)
        {
            SetPhase(SessionPhase.Syncing, now);
            _enterCandidateSince = DateTime.Now;
        }

        if (_phase == SessionPhase.Syncing)
        {
            bool stable = peers >= 1 && (kbps >= MinSessionKbps || peers >= 3);

            if (stable)
            {
                if (_enterCandidateSince == DateTime.MinValue) _enterCandidateSince = now;
                if ((now - _enterCandidateSince).TotalSeconds >= EnterSessionSeconds)
                {
                    _sessionStart = now;
                    _enteredAt = now;
                    _hadSession = true;
                    _loadSeconds = Math.Max(0, (now - _loadStart).TotalSeconds);
                    SetPhase(SessionPhase.InSession, now);
                    Stuck = false;
                    return false;
                }
            }
            else
            {
                _enterCandidateSince = DateTime.MinValue;
            }

            bool syncStuck = (now - _phaseStart).TotalSeconds >= _syncStuckSeconds
                             && kbps < MinSessionKbps
                             && captureAvailable;

            bool justStuck = false;
            if (syncStuck && !_stuckNotified)
            {
                _stuckNotified = true;
                justStuck = true;
            }
            if (!syncStuck) _stuckNotified = false;
            Stuck = syncStuck;
            return justStuck;
        }

        // InSession
        Stuck = false;
        return false;
    }

    private void SetPhase(SessionPhase phase, DateTime now)
    {
        _phase = phase;
        _phaseStart = now;
        _stuckNotified = false;
        if (phase == SessionPhase.Connecting) _enterCandidateSince = DateTime.MinValue;
    }

    /// <summary>进局进度 0~1（不是战局时长）。</summary>
    public float Progress01()
    {
        switch (_phase)
        {
            case SessionPhase.Connecting:
            {
                double t = Math.Min(1.0, (DateTime.Now - _phaseStart).TotalSeconds / _stuckSeconds);
                return (float)(0.05 + 0.25 * t);
            }
            case SessionPhase.Syncing:
            {
                double peersScore = Math.Min(1.0, Peers / 4.0);
                double kbpsScore = Math.Min(1.0, Kbps / 80.0);
                double timeScore = Math.Min(1.0, (DateTime.Now - _phaseStart).TotalSeconds / 120.0);
                double score = peersScore * 0.5 + kbpsScore * 0.3 + timeScore * 0.2;
                return (float)(0.30 + 0.60 * score);
            }
            case SessionPhase.InSession:
                return 1f;
            case SessionPhase.Ending:
                return 1f;
            default:
                return 0f;
        }
    }

    public string Describe()
    {
        switch (_phase)
        {
            case SessionPhase.NoGame:
                return "未启动游戏";

            case SessionPhase.InSession:
            {
                string s = $"战局中 · {Fmt(SessionDuration)} · 对端 {Peers} · {Kbps:F1} KB/s";
                if (_loadSeconds >= 0 && (DateTime.Now - _enteredAt).TotalSeconds < 120)
                    s += $" · 进局 {_loadSeconds:F0}s";
                return s;
            }

            case SessionPhase.Ending:
                return $"结算 / 退出中 · {Fmt(PhaseElapsed)}";

            case SessionPhase.Syncing:
                if (Stuck)
                    return $"同步卡住 · {Fmt(PhaseElapsed)}（对端 {Peers} 但流量只有 {Kbps:F1} KB/s）";
                if (!CaptureAvailable)
                    return "需要管理员权限（无法判断战局进度）";
                return $"同步战局中 · {Fmt(PhaseElapsed)} · 对端 {Peers} · {Kbps:F1} KB/s";

            default: // Connecting
                if (Stuck)
                    return $"疑似卡云 · {Fmt(PhaseElapsed)}（超过 {_stuckSeconds}s 无战局连接）";
                if (!CaptureAvailable)
                    return "需要管理员权限（无法判断战局进度）";
                return _hadSession
                    ? $"重新连接中 · {Fmt(PhaseElapsed)}"
                    : $"等待进入战局 · {Fmt(PhaseElapsed)}";
        }
    }

    private static string Fmt(TimeSpan t) => $"{(int)t.TotalMinutes:00}:{t.Seconds:00}";
}
