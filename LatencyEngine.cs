using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace GtaLatencyOsd;

public sealed record HopInfo(int Ttl, string Address, double? Ms);

public sealed class TargetState
{
    public TargetConfig Config { get; }
    public string ResolvedIp { get; set; } = "";
    public DateTime LastResolveUtc { get; set; } = DateTime.MinValue;

    private readonly object _sync = new();
    private readonly Queue<double> _samples = new();
    private readonly Queue<bool> _results = new();
    private int _busy;

    public double? LastMs { get; private set; }
    public double AverageMs { get; private set; }
    public double JitterMs { get; private set; }
    public double LossPct { get; private set; }
    public bool LastOk { get; private set; }

    /// <summary>当前实际使用的探测方式：icmp / tcp / udp / tls。</summary>
    public volatile string ModeText = "icmp";

    private (double? icmp, double? tcp, double? udp, double? tls) _all;
    public (double? icmp, double? tcp, double? udp, double? tls) AllProtocols()
    {
        lock (_sync) return _all;
    }

    public void SetAllProtocols(double? icmp, double? tcp, double? udp, double? tls)
    {
        lock (_sync) _all = (icmp, tcp, udp, tls);
    }

    private readonly Dictionary<string, Queue<bool>> _protoHistory = new();
    private readonly Dictionary<string, double?> _protoLast = new();

    public void NoteProtocol(string proto, bool ok, double? ms)
    {
        lock (_sync)
        {
            if (!_protoHistory.TryGetValue(proto, out var q))
            {
                q = new Queue<bool>();
                _protoHistory[proto] = q;
            }
            q.Enqueue(ok);
            while (q.Count > 12) q.Dequeue();
            if (ok && ms.HasValue) _protoLast[proto] = ms;
        }
    }

    public string LastProto { get; set; } = "";

    public void ResetStats()
    {
        lock (_sync)
        {
            _samples.Clear();
            _results.Clear();
            LastMs = null;
            LastOk = false;
        }
    }

    /// <summary>挑最准的一路：ICMP > UDP > TLS > TCP，要求最近成功率 ≥ 60%。</summary>
    public (string proto, double? ms) SelectBest()
    {
        lock (_sync)
        {
            // 粘住当前协议：只要最近成功率 ≥ 40% 就继续用，避免 icmp/tls/tcp 来回跳把统计搅乱
            if (!string.IsNullOrEmpty(LastProto) &&
                _protoHistory.TryGetValue(LastProto, out var cur) && cur.Count > 0)
            {
                double curRate = cur.Count(x => x) / (double)cur.Count;
                if (curRate >= 0.4 && _protoLast.TryGetValue(LastProto, out var curVal))
                    return (LastProto, curVal);
            }

            var order = new[] { "icmp", "udp", "tls", "tcp" };
            foreach (var p in order)
            {
                if (!_protoHistory.TryGetValue(p, out var q) || q.Count == 0) continue;
                double rate = q.Count(x => x) / (double)q.Count;
                if (rate >= 0.6 && _protoLast.TryGetValue(p, out var v)) return (p, v);
            }
            foreach (var p in order)
                if (_protoLast.TryGetValue(p, out var v) && v.HasValue) return (p, v);
            return ("none", null);
        }
    }

    public TargetState(TargetConfig cfg) => Config = cfg;

    public bool TryEnter() => Interlocked.CompareExchange(ref _busy, 1, 0) == 0;
    public void Exit() => Interlocked.Exchange(ref _busy, 0);

    public void Record(bool ok, double ms, int window)
    {
        lock (_sync)
        {
            _results.Enqueue(ok);
            while (_results.Count > window) _results.Dequeue();

            if (ok)
            {
                _samples.Enqueue(ms);
                while (_samples.Count > window) _samples.Dequeue();
                LastMs = ms;
            }
            else
            {
                LastMs = null;
            }

            LastOk = ok;

            if (_samples.Count > 0)
            {
                double mean = 0;
                foreach (var v in _samples) mean += v;
                mean /= _samples.Count;
                double sq = 0;
                foreach (var v in _samples) sq += (v - mean) * (v - mean);
                AverageMs = mean;
                JitterMs = Math.Sqrt(sq / _samples.Count);
            }
            else
            {
                AverageMs = 0;
                JitterMs = 0;
            }

            int fails = 0;
            foreach (var b in _results) if (!b) fails++;
            LossPct = _results.Count == 0 ? 0 : 100.0 * fails / _results.Count;
        }
    }

    public (bool ok, double? last, double avg, double jitter, double loss) Snapshot()
    {
        lock (_sync) return (LastOk, LastMs, AverageMs, JitterMs, LossPct);
    }
}

public sealed class LatencyEngine : IDisposable
{
    private readonly AppConfig _cfg;
    private readonly CancellationTokenSource _cts = new();
    private readonly List<TargetState> _targets;
    private readonly object _hopLock = new();

    private Task _loop;
    private Task _traceLoop;
    private long _tick;
    private volatile bool _paused;
    private List<HopInfo> _hops = new();
    private string _traceIp = "";
    private DateTime _traceTime = DateTime.MinValue;

    /// <summary>加速器隧道接管时，TCP 握手可能被本地代理终结，改用 TLS 握手测端到端。</summary>
    public bool TlsMode { get; private set; }

    public LatencyEngine(AppConfig cfg)
    {
        _cfg = cfg;
        LocalNetwork.Refresh();
        TlsMode = LocalNetwork.TunnelDetected;
        _targets = cfg.Targets.Select(t => new TargetState(t)).ToList();
    }

    public IReadOnlyList<TargetState> Targets => _targets;
    public bool Paused { get => _paused; set => _paused = value; }

    public (List<HopInfo> hops, string ip, DateTime time) TraceSnapshot()
    {
        lock (_hopLock) return (_hops, _traceIp, _traceTime);
    }

    public void Start()
    {
        _loop = Task.Run(LoopAsync);
        _traceLoop = Task.Run(TraceLoopAsync);
    }

    public void Stop()
    {
        try { _cts.Cancel(); } catch { }
        try { _loop?.Wait(800); } catch { }
        try { _traceLoop?.Wait(800); } catch { }
    }

    public void Dispose()
    {
        Stop();
        _cts.Dispose();
    }

    private async Task LoopAsync()
    {
        var ct = _cts.Token;
        while (!ct.IsCancellationRequested)
        {
            var started = Stopwatch.StartNew();
            long tick = Interlocked.Increment(ref _tick);

            if (!_paused)
            {
                foreach (var t in _targets)
                {
                    if (tick % t.Config.EveryTicks != 0) continue;
                    if (!t.TryEnter()) continue;
                    var state = t;
                    _ = Task.Run(() => ProbeAsync(state, ct), ct);
                }
            }

            int delay = _cfg.IntervalMs - (int)started.ElapsedMilliseconds;
            if (delay < 50) delay = 50;
            try { await Task.Delay(delay, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task ProbeAsync(TargetState t, CancellationToken ct)
    {
        bool ok = false;
        double ms = 0;

        try
        {
            var ip = await ResolveAsync(t, ct).ConfigureAwait(false);
            if (ip != null)
            {
                int port = t.Config.Port > 0 ? t.Config.Port : 443;

                // 四种探测一起跑：ICMP / TCP / UDP / TLS
                var icmpTask = Task.Run(() => PingOnce(ip, _cfg.ProbeTimeoutMs, 128), ct);
                var tcpTask = TcpRttAsync(ip, port, _cfg.ProbeTimeoutMs);
                var udpTask = UdpRttAsync(ip, port, _cfg.ProbeTimeoutMs);
                // 网关没有 TLS；隧道下 TLS 握手可能 2 个 RTT，超时给宽一点
                var tlsTask = port == 443 && t.Config.Host != "auto"
                    ? TlsRttAsync(ip, port, Math.Max(_cfg.ProbeTimeoutMs, 2500), t.Config.Host)
                    : Task.FromResult<double?>(null);

                await Task.WhenAll(icmpTask, tcpTask, udpTask, tlsTask).ConfigureAwait(false);

                var icmpHit = icmpTask.Result;
                double? icmp = icmpHit.status == IPStatus.Success ? icmpHit.rtt : null;
                double? tcp = tcpTask.Result;
                double? udp = udpTask.Result;
                double? tls = tlsTask.Result;

                // TLS 是完整握手（≈2 个 RTT），换算成单程 RTT 估计；>1.5s 视为握手超时/拥塞，丢弃
                if (tls.HasValue && tls.Value > 1500) tls = null;
                double? tlsAdj = tls.HasValue ? Math.Round(tls.Value / 2.0, 1) : (double?)null;

                t.SetAllProtocols(icmp, tcp, udp, tlsAdj);
                t.NoteProtocol("icmp", icmp.HasValue, icmp);
                t.NoteProtocol("udp", udp.HasValue, udp);
                t.NoteProtocol("tls", tlsAdj.HasValue, tlsAdj);
                t.NoteProtocol("tcp", tcp.HasValue, tcp);

                if (Environment.GetEnvironmentVariable("GTAOSD_DEBUG_PROBES") == "1")
                    Program.Log($"probe {t.Config.Name}: icmp={icmp?.ToString("F0") ?? "—"} udp={udp?.ToString("F0") ?? "—"} tls={tls?.ToString("F0") ?? "—"} tcp={tcp?.ToString("F0") ?? "—"}");

                // 每个目标自动挑最准的一路（ICMP > UDP > TLS > TCP）
                var (proto, best) = t.SelectBest();
                if (!string.Equals(proto, t.LastProto, StringComparison.Ordinal))
                {
                    // 换协议必须清空统计窗口，否则 2ms 的 TCP 和 500ms 的 TLS 混在一起 → 假抖动
                    if (!string.IsNullOrEmpty(t.LastProto)) t.ResetStats();
                    t.LastProto = proto;
                }


                ok = best.HasValue;
                ms = best ?? 0;
                t.ModeText = proto;
            }
        }
        catch { ok = false; }
        finally
        {
            t.Record(ok, ms, _cfg.SampleWindow);
            t.Exit();
        }
    }
    private async Task<string> ResolveAsync(TargetState t, CancellationToken ct)
    {
        var host = t.Config.Host?.Trim() ?? "";
        if (host.Length == 0) return null;

        if (host.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            t.ResolvedIp = GetDefaultGateway() ?? "";
            return string.IsNullOrEmpty(t.ResolvedIp) ? null : t.ResolvedIp;
        }

        if (IPAddress.TryParse(host, out _))
        {
            t.ResolvedIp = host;
            return host;
        }

        if (!string.IsNullOrEmpty(t.ResolvedIp) && DateTime.UtcNow - t.LastResolveUtc < TimeSpan.FromSeconds(60))
            return t.ResolvedIp;

        try
        {
            var ips = await Dns.GetHostAddressesAsync(host, ct).ConfigureAwait(false);
            var pick = ips.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? ips.FirstOrDefault();
            if (pick == null) return null;
            t.ResolvedIp = pick.ToString();
            t.LastResolveUtc = DateTime.UtcNow;
            return t.ResolvedIp;
        }
        catch
        {
            return null;
        }
    }

    private static (double? rtt, IPStatus status, string from) PingOnce(string ip, int timeoutMs, int ttl)
    {
        try
        {
            using var ping = new Ping();
            var reply = ping.Send(ip, timeoutMs, new byte[32], new PingOptions(ttl, true));
            return (reply.Status == IPStatus.Success ? reply.RoundtripTime : (double?)null,
                    reply.Status,
                    reply.Address?.ToString());
        }
        catch
        {
            return (null, IPStatus.Unknown, null);
        }
    }

    private static byte[] BuildUdpPayload(int port)
    {
        if (port == 53)
        {
            // 最小 DNS 查询：www.baidu.com A IN
            return new byte[]
            {
                0x12, 0x34, 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
                0x03, (byte)'w', (byte)'w', (byte)'w',
                0x05, (byte)'b', (byte)'a', (byte)'i', (byte)'d', (byte)'u',
                0x03, (byte)'c', (byte)'o', (byte)'m', 0x00,
                0x00, 0x01, 0x00, 0x01,
            };
        }
        return new byte[] { 0x47, 0x54, 0x41, 0x4F, 0x53, 0x44, 0x01, 0x00 };
    }

    /// <summary>
    /// UDP ping：
    /// - DNS 端口(53) 发真实 DNS 查询，收到响应即 RTT
    /// - 其他端口发空探测，依靠 ICMP port unreachable（Windows 表现为 WSAECONNRESET）计时
    /// </summary>
    private static async Task<double?> UdpRttAsync(string ip, int port, int timeoutMs)
    {
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Client.ReceiveTimeout = timeoutMs;
            udp.Connect(ip, port);

            var payload = BuildUdpPayload(port);
            var sw = Stopwatch.StartNew();
            await udp.SendAsync(payload, payload.Length).ConfigureAwait(false);

            var receive = udp.ReceiveAsync();
            var done = await Task.WhenAny(receive, Task.Delay(timeoutMs)).ConfigureAwait(false);
            if (done != receive) return null;

            try
            {
                await receive.ConfigureAwait(false);
                sw.Stop();
                return sw.Elapsed.TotalMilliseconds;
            }
            catch (SocketException se) when (se.SocketErrorCode == SocketError.ConnectionReset)
            {
                // 收到 ICMP port unreachable，说明主机可达，耗时即 RTT
                sw.Stop();
                return sw.Elapsed.TotalMilliseconds;
            }
        }
        catch (SocketException se) when (se.SocketErrorCode == SocketError.ConnectionReset)
        {
            return null;
        }
        catch { return null; }
    }

    private async Task<double?> TcpRttAsync(string ip, int port, int timeoutMs)
    {
        try
        {
            using var client = new TcpClient();
            var sw = Stopwatch.StartNew();
            var connect = client.ConnectAsync(ip, port);
            var finished = await Task.WhenAny(connect, Task.Delay(timeoutMs)).ConfigureAwait(false);
            if (finished != connect) return null;
            await connect.ConfigureAwait(false);
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds;
        }
        catch { return null; }
    }

    private async Task<double?> TlsRttAsync(string ip, int port, int timeoutMs, string sniHost)
    {
        try
        {
            using var client = new TcpClient();
            var connect = client.ConnectAsync(ip, port);
            var finished = await Task.WhenAny(connect, Task.Delay(timeoutMs)).ConfigureAwait(false);
            if (finished != connect) return null;
            await connect.ConfigureAwait(false);

            var sw = Stopwatch.StartNew();
            using var ssl = new System.Net.Security.SslStream(client.GetStream(), false, (_, _, _, _) => true);
            var options = new System.Net.Security.SslClientAuthenticationOptions
            {
                TargetHost = string.IsNullOrWhiteSpace(sniHost) || System.Net.IPAddress.TryParse(sniHost, out _) ? ip : sniHost,
                EnabledSslProtocols = System.Security.Authentication.SslProtocols.None,
            };
            var auth = ssl.AuthenticateAsClientAsync(options, CancellationToken.None);
            var done = await Task.WhenAny(auth, Task.Delay(timeoutMs)).ConfigureAwait(false);
            if (done != auth) return null;
            await auth.ConfigureAwait(false);
            sw.Stop();
            return sw.Elapsed.TotalMilliseconds;
        }
        catch (Exception ex)
        {
            if (Environment.GetEnvironmentVariable("GTAOSD_DEBUG_PROBES") == "1")
                Program.Log("tls probe error: " + ex.GetType().Name + " " + ex.Message);
            return null;
        }
    }
    public static string GetDefaultGateway()
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                foreach (var gw in nic.GetIPProperties().GatewayAddresses)
                {
                    if (gw?.Address == null) continue;
                    if (gw.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    if (gw.Address.Equals(IPAddress.Any)) continue;
                    return gw.Address.ToString();
                }
            }
        }
        catch { }
        return null;
    }

    private async Task TraceLoopAsync()
    {
        var ct = _cts.Token;
        try { await Task.Delay(2500, ct).ConfigureAwait(false); } catch { return; }

        while (!ct.IsCancellationRequested)
        {
            try { await TraceOnceAsync(ct).ConfigureAwait(false); } catch { }

            try { await Task.Delay(TimeSpan.FromSeconds(_cfg.TraceIntervalSeconds), ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task TraceOnceAsync(CancellationToken ct)
    {
        string ip = null;
        var host = _cfg.TraceTarget;
        if (string.IsNullOrWhiteSpace(host)) return;

        if (IPAddress.TryParse(host, out _)) ip = host;
        else
        {
            try
            {
                var ips = await Dns.GetHostAddressesAsync(host, ct).ConfigureAwait(false);
                ip = ips.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)?.ToString();
            }
            catch { }
        }
        if (ip == null) return;

        var hops = new List<HopInfo>();
        for (int ttl = 1; ttl <= 18 && !ct.IsCancellationRequested; ttl++)
        {
            var hop = await Task.Run(() => PingOnce(ip, 800, ttl), ct).ConfigureAwait(false);

            if (hop.status == IPStatus.Success)
            {
                hops.Add(new HopInfo(ttl, string.IsNullOrEmpty(hop.from) ? ip : hop.from, hop.rtt));
                if (hop.from == ip) break;
            }
            else if (hop.status == IPStatus.TtlExpired)
            {
                hops.Add(new HopInfo(ttl, string.IsNullOrEmpty(hop.from) ? "*" : hop.from, hop.rtt));
            }
            else
            {
                hops.Add(new HopInfo(ttl, "*", null));
            }
        }

        lock (_hopLock)
        {
            _hops = hops;
            _traceIp = ip;
            _traceTime = DateTime.Now;
        }
    }
}
