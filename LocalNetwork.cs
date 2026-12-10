// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace GtaLatencyOsd;

/// <summary>
/// 本地网络信息：挑选主用物理网卡 IPv4，并识别是否存在 VPN/TUN 虚拟网卡。
/// 探测时绑定该 IPv4，尽量走本地网络而不是代理隧道。
/// </summary>
public static class LocalNetwork
{
    public static string PrimaryIPv4 { get; private set; } = "";
    public static bool TunnelDetected { get; private set; }
    public static string TunnelName { get; private set; } = "";

    public static void Refresh()
    {
        string best = "";
        int bestScore = -1;
        bool tunnel = false;

        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;

                bool isTunnel = nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel
                                || nic.Name.Contains("TUN", StringComparison.OrdinalIgnoreCase)
                                || nic.Description.Contains("TAP", StringComparison.OrdinalIgnoreCase)
                                || nic.Description.Contains("TUN", StringComparison.OrdinalIgnoreCase)
                                || nic.Description.Contains("WireGuard", StringComparison.OrdinalIgnoreCase)
                                || nic.Description.Contains("Wintun", StringComparison.OrdinalIgnoreCase)
                                || nic.Description.Contains("Clash", StringComparison.OrdinalIgnoreCase)
                                || nic.Description.Contains("Mihomo", StringComparison.OrdinalIgnoreCase);

                if (isTunnel)
                {
                    tunnel = true;
                    if (string.IsNullOrEmpty(TunnelName)) TunnelName = nic.Name + "|" + nic.Description;
                    continue;
                }

                foreach (var ua in nic.GetIPProperties().UnicastAddresses)
                {
                    var a = ua.Address;
                    if (a.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(a)) continue;
                    var b = a.GetAddressBytes();
                    if (b[0] == 169 && b[1] == 254) continue;

                    bool hasGateway = nic.GetIPProperties().GatewayAddresses.Any(g =>
                        g.Address != null && g.Address.AddressFamily == AddressFamily.InterNetwork
                        && !g.Address.Equals(IPAddress.Any));

                    int score = (hasGateway ? 10 : 0);
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Ethernet) score += 2;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) score += 1;

                    if (score > bestScore) { bestScore = score; best = a.ToString(); }
                }
            }
        }
        catch { }

        PrimaryIPv4 = best;
        TunnelDetected = tunnel;
    }
}
