using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace GtaLatencyOsd;

/// <summary>
/// 对单个 IP 做「真实 RTT」快速探测：
/// 1) ICMP（最准，但常被防火墙拦截）
/// 2) UDP 到该端口，等 ICMP port unreachable（绕过 TCP 代理，测的是真实路径）
/// 3) TCP 握手（最小兜底，注意可能被加速器本地终结，数值会偏低）
/// 返回 (协议, 毫秒)；全部失败返回 ("none", null)。
/// </summary>
public static class DirectProbe
{
    public static (string proto, double? ms) Probe(string host, int port, int timeoutMs = 1200)
    {
        if (string.IsNullOrWhiteSpace(host)) return ("none", null);

        IPAddress ip = null;
        try
        {
            if (!IPAddress.TryParse(host, out ip))
            {
                var addrs = Dns.GetHostAddresses(host);
                ip = addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
            }
        }
        catch { }

        // 1) ICMP
        try
        {
            using var ping = new Ping();
            double best = double.MaxValue;
            bool ok = false;
            for (int i = 0; i < 2; i++)
            {
                var reply = ping.Send(host, timeoutMs);
                if (reply.Status == IPStatus.Success)
                {
                    ok = true;
                    if (reply.RoundtripTime < best) best = reply.RoundtripTime;
                }
            }
            if (ok) return ("ICMP", best);
        }
        catch { }

        if (ip == null) return ("none", null);

        // 2) UDP → ICMP unreachable
        try
        {
            using var udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            udp.ReceiveTimeout = timeoutMs;
            udp.Connect(new IPEndPoint(ip, Math.Clamp(port, 1, 65535)));

            var payload = new byte[16];
            Random.Shared.NextBytes(payload);

            var sw = Stopwatch.StartNew();
            udp.Send(payload);
            var buf = new byte[64];
            try
            {
                udp.Receive(buf);
                sw.Stop();
                return ("UDP", sw.Elapsed.TotalMilliseconds);
            }
            catch (SocketException se) when (se.SocketErrorCode == SocketError.ConnectionReset)
            {
                // Windows 把 ICMP port unreachable 映射为 ConnectionReset
                sw.Stop();
                return ("UDP", sw.Elapsed.TotalMilliseconds);
            }
        }
        catch { }

        // 3) TCP
        try
        {
            var sw = Stopwatch.StartNew();
            using var tcp = new TcpClient();
            var task = tcp.ConnectAsync(ip, Math.Clamp(port, 1, 65535));
            if (task.Wait(timeoutMs))
            {
                sw.Stop();
                double ms = sw.Elapsed.TotalMilliseconds;

                // 明显是本地代理/环回终结的握手（加速器 LSP、TUN），不能当真实 RTT
                if (ms < 5.0) return ("none", null);

                return ("TCP", ms);
            }
        }
        catch { }

        return ("none", null);
    }

    /// <summary>常见“服务器/中继”端口，用于区分玩家 P2P 端口。</summary>
    public static bool IsServicePort(int port)
    {
        if (port <= 0) return false;
        if (port == 80 || port == 443 || port == 3074 || port == 6672) return true;
        if (port >= 3478 && port <= 3479) return true;       // STUN/TURN
        if (port >= 27015 && port <= 27050) return true;     // Source 引擎系
        if (port >= 50000 && port <= 50100) return true;     // Rockstar 常用
        return false;
    }
}
