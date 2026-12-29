// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace GtaLatencyOsd;

public sealed class PeerStat
{
    public string Ip = "";
    public int Port;
    public long Packets;
    public long Bytes;
    public DateTime LastSeen;
    public double? RttMs;
}

/// <summary>
/// 通过原始套接字抓取 GTA5 进程的 UDP 会话，识别战局对端 / 中继地址，并做 ICMP RTT 探测。
/// - 需要管理员权限（原始套接字）
/// - 同时监听所有可用 IPv4 网卡，切换网络后自动补齐新网卡
/// - 支持随游戏启停（Start/Stop 可重复调用）
/// </summary>
public sealed class UdpPeerCapture : IDisposable
{
    private const int SIO_RCVALL = unchecked((int)0x98000001);

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_UDPROW_OWNER_PID
    {
        public uint LocalAddr;
        public uint LocalPort;
        public uint OwningPid;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);

    private readonly object _peerLock = new();
    private readonly Dictionary<string, PeerStat> _peers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, DateTime> _ports = new();
    private readonly object _portLock = new();

    private readonly Dictionary<int, DateTime> _accelPorts = new();
    private readonly Dictionary<string, (long bytes, long pkts, DateTime last)> _accelRemotes = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _accelLock = new();
    public string AcceleratorVendor { get; private set; } = "";

    private readonly object _sockLock = new();
    private readonly Dictionary<string, Socket> _sockets = new(StringComparer.OrdinalIgnoreCase);

    private readonly object _lifecycle = new();
    private CancellationTokenSource _cts;
    private Thread _probeThread;
    private Thread _watchThread;
    private volatile string _status = "未启动";
    private volatile bool _running;

    private long _totalBytes;
    private long _totalPkts;
    private long _lastBytes;
    private long _lastPkts;
    private DateTime _lastRate = DateTime.UtcNow;

    public DateTime LastPeerSeen { get; private set; } = DateTime.MinValue;
    public bool Available { get; private set; }
    public bool Running => _running;
    public string Status => _status;

    public static bool IsElevated
    {
        get
        {
            try
            {
                using var id = WindowsIdentity.GetCurrent();
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }
    }

    public void Start()
    {
        lock (_lifecycle)
        {
            if (_running) return;

            if (!IsElevated)
            {
                _status = "需管理员权限";
                Available = false;
                return;
            }

            try
            {
                _cts = new CancellationTokenSource();
                var ct = _cts.Token;

                lock (_peers) _peers.Clear();
                lock (_ports) _ports.Clear();
                lock (_accelLock) { _accelRemotes.Clear(); _accelPorts.Clear(); }

                _running = true;
                EnsureAdapters();

                if (_sockets.Count == 0)
                {
                    _status = "无法打开抓包句柄";
                    Available = false;
                    _running = false;
                    return;
                }

                Available = true;
                _status = $"抓包中（{_sockets.Count} 网卡）";

                _probeThread = new Thread(() => ProbeLoop(ct)) { IsBackground = true, Name = "peer-rtt" };
                _probeThread.Start();

                _watchThread = new Thread(() => WatchLoop(ct)) { IsBackground = true, Name = "adapter-watch" };
                _watchThread.Start();
            }
            catch
            {
                _status = "不可用";
                Available = false;
                _running = false;
            }
        }
    }

    public void Stop()
    {
        lock (_lifecycle)
        {
            if (!_running) return;
            _running = false;
            Available = false;
            _status = "已停止";

            try { _cts?.Cancel(); } catch { }

            lock (_sockLock)
            {
                foreach (var s in _sockets.Values) { try { s.Close(); } catch { } }
                _sockets.Clear();
            }

            lock (_peers) _peers.Clear();
            lock (_accelLock) { _accelRemotes.Clear(); _accelPorts.Clear(); }
        }
    }

    public void Dispose()
    {
        Stop();
        try { _cts?.Dispose(); } catch { }
    }

    public List<PeerStat> Snapshot(int max = 4)
    {
        lock (_peerLock)
        {
            return _peers.Values
                .OrderByDescending(p => p.Packets)
                .Take(max)
                .Select(p => new PeerStat
                {
                    Ip = p.Ip, Port = p.Port, Packets = p.Packets, Bytes = p.Bytes,
                    LastSeen = p.LastSeen, RttMs = p.RttMs,
                })
                .ToList();
        }
    }

    /// <summary>每秒调用一次，返回（当前对端数, KB/s, 包/秒）。</summary>
    public (int peers, double kbps, double pps) TrafficSample()
    {
        var now = DateTime.UtcNow;
        double sec = Math.Max(0.2, (now - _lastRate).TotalSeconds);
        long b = Interlocked.Read(ref _totalBytes);
        long p = Interlocked.Read(ref _totalPkts);
        double kbps = (b - _lastBytes) / 1024.0 / sec;
        double pps = (p - _lastPkts) / sec;
        _lastBytes = b;
        _lastPkts = p;
        _lastRate = now;

        int count;
        lock (_peerLock) count = _peers.Count;
        return (count, kbps, pps);
    }

    private static List<IPAddress> GetCaptureAddresses()
    {
        var list = new List<IPAddress>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            if (nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

            foreach (var ua in nic.GetIPProperties().UnicastAddresses)
            {
                var a = ua.Address;
                if (a.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a)) continue;
                var b = a.GetAddressBytes();
                if (b[0] == 169 && b[1] == 254) continue;
                if (!list.Contains(a)) list.Add(a);
            }
        }
        return list;
    }

    private void EnsureAdapters()
    {
        var current = GetCaptureAddresses();
        lock (_sockLock)
        {
            foreach (var ip in current)
            {
                var key = ip.ToString();
                if (_sockets.ContainsKey(key)) continue;
                try
                {
                    var socket = new Socket(AddressFamily.InterNetwork, SocketType.Raw, ProtocolType.IP);
                    socket.Bind(new IPEndPoint(ip, 0));
                    socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.HeaderIncluded, true);
                    socket.IOControl(SIO_RCVALL, new byte[] { 1, 0, 0, 0 }, null);
                    socket.ReceiveBufferSize = 4 * 1024 * 1024;
                    _sockets[key] = socket;

                    var s = socket;
                    var ct = _cts.Token;
                    var th = new Thread(() => CaptureLoop(s, ct)) { IsBackground = true, Name = "udp-capture-" + key };
                    th.Start();
                }
                catch { }
            }

            var stale = _sockets.Keys.Where(k => !current.Any(ip => ip.ToString() == k)).ToList();
            foreach (var k in stale)
            {
                try { _sockets[k].Close(); } catch { }
                _sockets.Remove(k);
            }
        }
    }

    private void CaptureLoop(Socket socket, CancellationToken ct)
    {
        var buffer = new byte[65535];
        var nextPortRefresh = DateTime.MinValue;
        var nextDecay = DateTime.MinValue;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (DateTime.UtcNow >= nextPortRefresh)
                {
                    RefreshGamePorts();
                    nextPortRefresh = DateTime.UtcNow.AddSeconds(3);
                }

                if (DateTime.UtcNow >= nextDecay)
                {
                    Decay();
                    nextDecay = DateTime.UtcNow.AddSeconds(10);
                }

                int read;
                try { read = socket.Receive(buffer); }
                catch (SocketException) { break; }
                catch (ObjectDisposedException) { break; }
                if (read < 28) continue;

                int ihl = (buffer[0] & 0x0F) * 4;
                if (ihl < 20 || read < ihl + 8) continue;
                if (buffer[9] != 17) continue; // UDP

                ushort srcPort = (ushort)((buffer[ihl] << 8) | buffer[ihl + 1]);
                ushort dstPort = (ushort)((buffer[ihl + 2] << 8) | buffer[ihl + 3]);
                if (srcPort == 0 || dstPort == 0) continue;

                var srcIp = new IPAddress(new[] { buffer[12], buffer[13], buffer[14], buffer[15] });
                var dstIp = new IPAddress(new[] { buffer[16], buffer[17], buffer[18], buffer[19] });

                bool srcIsGame, dstIsGame;
                lock (_portLock)
                {
                    srcIsGame = _ports.ContainsKey(srcPort);
                    dstIsGame = _ports.ContainsKey(dstPort);
                }

                if (!srcIsGame && !dstIsGame)
                {
                    // 加速器（UU / 迅游）的 UDP 流量：记录对端，用于识别“加速器出口 IP”
                    bool srcAcc, dstAcc;
                    lock (_accelLock)
                    {
                        srcAcc = _accelPorts.ContainsKey(srcPort);
                        dstAcc = _accelPorts.ContainsKey(dstPort);
                    }
                    if (srcAcc || dstAcc)
                    {
                        var remote = srcAcc ? dstIp : srcIp;
                        if (!IsIgnorable(remote))
                            AddAccelRemote(remote.ToString(), read - ihl);
                    }
                    continue;
                }

                var peerIp = srcIsGame ? dstIp : srcIp;
                int peerPort = srcIsGame ? dstPort : srcPort;

                if (IsIgnorable(peerIp)) continue;

                AddPeer(peerIp.ToString(), peerPort, read - ihl);
            }
        }
        catch { }
    }

    private void WatchLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { Task.Delay(15000, ct).Wait(ct); }
            catch { break; }

            try
            {
                if (!_running) break;
                EnsureAdapters();
                int count;
                lock (_sockLock) count = _sockets.Count;
                _status = count > 0 ? $"抓包中（{count} 网卡）" : "等待网卡";
            }
            catch { }
        }
    }

    private static bool IsIgnorable(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        if (b[0] == 127) return true;
        if (b[0] >= 224 && b[0] <= 239) return true;
        if (b[0] == 255 && b[1] == 255 && b[2] == 255) return true;
        if (b[0] == 169 && b[1] == 254) return true;
        if (b[0] == 198 && (b[1] == 18 || b[1] == 19)) return true;
        return false;
    }

    private static bool IsPrivate4(string ip)
    {
        if (!IPAddress.TryParse(ip, out var a)) return false;
        var b = a.GetAddressBytes();
        if (b.Length != 4) return false;
        if (b[0] == 10) return true;
        if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return true;
        if (b[0] == 192 && b[1] == 168) return true;
        if (b[0] == 100 && b[1] >= 64 && b[1] <= 127) return true;
        if (b[0] == 169 && b[1] == 254) return true;
        return false;
    }

    private void AddAccelRemote(string ip, int bytes)
    {
        if (IsPrivate4(ip)) return;
        lock (_accelLock)
        {
            if (!_accelRemotes.TryGetValue(ip, out var v)) v = (0, 0, DateTime.Now);
            _accelRemotes[ip] = (v.bytes + bytes, v.pkts + 1, DateTime.Now);
        }
    }

    /// <summary>加速器隧道对端（按流量排序），用于显示“加速器出口 IP”。</summary>
    public List<(string ip, long bytes, long pkts)> AcceleratorRemotes(int max = 3)
    {
        lock (_accelLock)
        {
            return _accelRemotes
                .OrderByDescending(kv => kv.Value.bytes)
                .Take(max)
                .Select(kv => (kv.Key, kv.Value.bytes, kv.Value.pkts))
                .ToList();
        }
    }

    private void AddPeer(string ip, int port, int bytes)
    {
        // 内网地址（含迅游 TUN 网关/本机虚拟网卡）不是战局对端，过滤掉避免污染战局区域与主机判断
        if (IsPrivate4(ip)) return;

        var key = ip + ":" + port;
        Interlocked.Add(ref _totalBytes, bytes);
        Interlocked.Increment(ref _totalPkts);
        LastPeerSeen = DateTime.Now;

        lock (_peerLock)
        {
            if (!_peers.TryGetValue(key, out var stat))
            {
                stat = new PeerStat { Ip = ip, Port = port, LastSeen = DateTime.Now };
                _peers[key] = stat;
            }
            stat.Packets++;
            stat.Bytes += bytes;
            stat.LastSeen = DateTime.Now;
        }
    }

    private void Decay()
    {
        lock (_peerLock)
        {
            var dead = new List<string>();
            foreach (var kv in _peers)
            {
                kv.Value.Packets /= 2;
                kv.Value.Bytes /= 2;
                if (kv.Value.Packets <= 0 && DateTime.Now - kv.Value.LastSeen > TimeSpan.FromSeconds(20))
                    dead.Add(kv.Key);
            }
            foreach (var k in dead) _peers.Remove(k);
        }
    }

    private void RefreshGamePorts()
    {
        int gamePid = 0;
        var accelPids = new HashSet<int>();
        var vendors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (var p in Process.GetProcesses())
            {
                string name;
                try { name = p.ProcessName; } catch { continue; }

                if (gamePid == 0 && (name == "GTA5_Enhanced" || name == "GTA5"))
                {
                    gamePid = p.Id;
                    continue;
                }

                var vendor = DetectVendor(name);
                if (vendor.Length > 0) { vendors.Add(vendor); accelPids.Add(p.Id); }
            }
        }
        catch { }

        // 进程存在 ≠ 正在加速：XYProtectService 这类服务开机就常驻，
        // 只有“隧道适配器已启用”或“加速器流量在最近 15 秒内活跃”才算加速中
        bool accelActive = LocalNetwork.TunnelDetected;
        if (!accelActive)
        {
            lock (_accelLock)
            {
                accelActive = _accelRemotes.Values.Any(v =>
                    v.bytes > 0 && DateTime.Now - v.last < TimeSpan.FromSeconds(15));
            }
        }

        AcceleratorVendor = !accelActive ? ""
            : vendors.Count > 0 ? string.Join(" / ", vendors)
            : "加速器";

        var gamePorts = new HashSet<int>();
        var accelPorts = new HashSet<int>();

        int size = 0;
        GetExtendedUdpTable(IntPtr.Zero, ref size, false, 2, 1, 0);
        if (size > 0)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (GetExtendedUdpTable(buffer, ref size, false, 2, 1, 0) == 0)
                {
                    int count = Marshal.ReadInt32(buffer);
                    int rowSize = Marshal.SizeOf<MIB_UDPROW_OWNER_PID>();
                    for (int i = 0; i < count; i++)
                    {
                        var row = Marshal.PtrToStructure<MIB_UDPROW_OWNER_PID>(buffer + 4 + i * rowSize);
                        int pid = (int)row.OwningPid;
                        int port = (int)((row.LocalPort & 0xFF) << 8) | (int)((row.LocalPort >> 8) & 0xFF);
                        if (port <= 0 || port > 65535) continue;
                        if (pid == gamePid) gamePorts.Add(port);
                        else if (accelPids.Contains(pid)) accelPorts.Add(port);
                    }
                }
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        lock (_portLock)
        {
            _ports.Clear();
            foreach (var port in gamePorts) _ports[port] = DateTime.Now;
        }

        lock (_accelLock)
        {
            _accelPorts.Clear();
            foreach (var port in accelPorts) _accelPorts[port] = DateTime.Now;
        }
    }

    /// <summary>是否为已知加速器进程（进程存在 ≠ 正在加速，最终由 TUN/流量确认）。</summary>
    public static bool IsAcceleratorProcess(string name) => DetectVendor(name).Length > 0;

    /// <summary>按进程名识别加速器厂商，未识别返回空串。</summary>
    private static string DetectVendor(string name)
    {
        var n = (name ?? "").ToLowerInvariant();
        if (n.Length == 0) return "";

        if (n == "uu" || n.StartsWith("uu_") || n.Contains("uugamebooster") || n.Contains("uubooster") || n.Contains("neteaseuu"))
            return "UU";
        if (n.Contains("xunyou") || n.StartsWith("xyprotect") || n.Contains("xyclient") || n.Contains("xyacc"))
            return "迅游";
        if (n.Contains("qiyou") || n == "qy" || n.Contains("qyclient") || n.Contains("qiyoubox"))
            return "奇游";
        if (n.Contains("leigod") || n.Contains("leishen") || n.Contains("lsacc"))
            return "雷神";
        if (n.Contains("tencentqos") || n.Contains("tencentacc") || n.Contains("qqacc"))
            return "腾讯";
        if (n.Contains("dolphin") || n.Contains("haitun"))
            return "海豚";
        if (n.Contains("8lag") || n.Contains("eightlag"))
            return "8Lag";
        if (n.Contains("zoogame"))
            return "ZooGame";
        if (n.Contains("heybox") || n.Contains("xiaoheihe"))
            return "小黑盒";
        if (n.Contains("biubiu"))
            return "biubiu";
        if (n.Contains("funiu"))
            return "斧牛";
        if (n.Contains("linglong"))
            return "玲珑";
        if (n.Contains("jixun"))
            return "极迅";
        if (n.Contains("paopao"))
            return "泡泡";

        return "";
    }
    private void ProbeLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                List<PeerStat> peers;
                lock (_peerLock) peers = _peers.Values.OrderByDescending(p => p.Packets).Take(4).ToList();

                foreach (var p in peers)
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        using var ping = new Ping();
                        var reply = ping.Send(p.Ip, 800, new byte[16]);
                        p.RttMs = reply.Status == IPStatus.Success ? reply.RoundtripTime : null;
                    }
                    catch { p.RttMs = null; }
                }
            }
            catch { }

            try { Task.Delay(2000, ct).Wait(ct); }
            catch { break; }
        }
    }
}
