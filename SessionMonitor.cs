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
    Loading,
    InSession,
    Ending,
}

/// <summary>
/// 根据“游戏进程 + 是否检测到战局对端 + 抓包可用性”实时推断战局进度，
/// 并在长时间没进入战局时给出“疑似卡云”提醒。
/// </summary>
public sealed class SessionMonitor
{
    private readonly int _stuckSeconds;
    private readonly int _targetMinutes;

    private SessionPhase _phase = SessionPhase.NoGame;
    private DateTime _phaseStart = DateTime.Now;
    private DateTime _sessionStart = DateTime.Now;
    private DateTime _lastSessionEnd = DateTime.MinValue;
    private bool _hadSession;
    private bool _stuckNotified;

    public SessionPhase Phase => _phase;
    public TimeSpan PhaseElapsed => DateTime.Now - _phaseStart;
    public TimeSpan SessionDuration => _phase == SessionPhase.InSession ? DateTime.Now - _sessionStart : TimeSpan.Zero;
    public bool Stuck { get; private set; }
    public int Peers { get; private set; }
    public double Kbps { get; private set; }
    public bool CaptureAvailable { get; private set; }

    public SessionMonitor(int stuckSeconds, int targetMinutes)
    {
        _stuckSeconds = Math.Clamp(stuckSeconds, 30, 1800);
        _targetMinutes = Math.Clamp(targetMinutes, 5, 240);
    }

    /// <summary>每秒调用一次；返回本次是否刚触发“卡云”提醒。</summary>
    public bool Update(bool gameRunning, int peers, double kbps, bool captureAvailable)
    {
        Peers = peers;
        Kbps = kbps;
        CaptureAvailable = captureAvailable;

        bool justStuck = false;
        var now = DateTime.Now;

        if (!gameRunning)
        {
            if (_phase != SessionPhase.NoGame) SetPhase(SessionPhase.NoGame, now);
            Stuck = false;
            return false;
        }

        if (peers > 0)
        {
            if (_phase != SessionPhase.InSession)
            {
                _sessionStart = now;
                _hadSession = true;
                SetPhase(SessionPhase.InSession, now);
            }
            Stuck = false;
            return false;
        }

        // 没有对端
        switch (_phase)
        {
            case SessionPhase.InSession:
                SetPhase(SessionPhase.Ending, now);
                break;
            case SessionPhase.Ending when (now - _phaseStart).TotalSeconds > 6:
                _lastSessionEnd = now;
                SetPhase(SessionPhase.Loading, now);
                break;
            case SessionPhase.NoGame:
            case SessionPhase.Ending:
                SetPhase(SessionPhase.Loading, now);
                break;
        }

        bool isStuck = captureAvailable && (now - _phaseStart).TotalSeconds >= _stuckSeconds;
        if (isStuck && !_stuckNotified)
        {
            _stuckNotified = true;
            justStuck = true;
        }
        if (!isStuck) _stuckNotified = false;
        Stuck = isStuck;
        return justStuck;
    }

    private void SetPhase(SessionPhase phase, DateTime now)
    {
        _phase = phase;
        _phaseStart = now;
        _stuckNotified = false;
    }

    /// <summary>进度条 0~1：加载中按“卡云阈值”充能，战局中按“预期时长”。</summary>
    public float Progress01()
    {
        return _phase switch
        {
            SessionPhase.Loading => Math.Min(1f, (float)((DateTime.Now - _phaseStart).TotalSeconds / _stuckSeconds)),
            SessionPhase.InSession => Math.Min(1f, (float)((DateTime.Now - _sessionStart).TotalMinutes / _targetMinutes)),
            SessionPhase.Ending => 1f,
            _ => 0f,
        };
    }

    public string Describe()
    {
        switch (_phase)
        {
            case SessionPhase.NoGame:
                return "未启动游戏";
            case SessionPhase.InSession:
                return $"战局中 · {Fmt(SessionDuration)} · 对端 {Peers} · {Kbps:F1} KB/s";
            case SessionPhase.Ending:
                return $"结算 / 退出中 · {Fmt(PhaseElapsed)}";
            default:
                if (Stuck)
                    return $"疑似卡云 · {Fmt(PhaseElapsed)}（超过 {_stuckSeconds}s 无战局连接）";
                if (!CaptureAvailable)
                    return "需要管理员权限（无法判断战局进度）";
                return _hadSession
                    ? $"重新加载中 · {Fmt(PhaseElapsed)}"
                    : $"等待进入战局 · {Fmt(PhaseElapsed)}";
        }
    }

    private static string Fmt(TimeSpan t) => $"{(int)t.TotalMinutes:00}:{t.Seconds:00}";
}
