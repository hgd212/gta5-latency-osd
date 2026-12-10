// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Drawing;
using System.Windows.Forms;

namespace GtaLatencyOsd;

/// <summary>
/// 战局对端列表：把抓到的所有对端 IP 列出来（IP、端口、区域、归属地/运营商、包数、RTT）。
/// </summary>
public sealed class PeerListForm : Form
{
    private readonly Func<List<PeerStat>> _provider;
    private readonly GeoIpService _geo;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly ListView _list;
    private readonly Label _header;

    public PeerListForm(Func<List<PeerStat>> provider, GeoIpService geo)
    {
        _provider = provider;
        _geo = geo;

        Text = "战局对端列表";
        Width = 760;
        Height = 420;
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = true;
        MinimizeBox = false;
        MaximizeBox = true;
        BackColor = Color.FromArgb(24, 26, 32);
        ForeColor = Color.Gainsboro;
        Font = new Font("Microsoft YaHei UI", 9f);

        _header = new Label
        {
            Dock = DockStyle.Top,
            Height = 28,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0),
            ForeColor = Color.Gainsboro,
            Text = "战局对端",
        };

        _list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            GridLines = false,
            BackColor = Color.FromArgb(18, 20, 26),
            ForeColor = Color.Gainsboro,
            BorderStyle = BorderStyle.None,
            HideSelection = false,
        };
        _list.Columns.Add("IP", 150);
        _list.Columns.Add("端口", 60);
        _list.Columns.Add("区域", 60);
        _list.Columns.Add("归属地 / 运营商", 300);
        _list.Columns.Add("包数", 70);
        _list.Columns.Add("RTT", 60);

        Controls.Add(_list);
        Controls.Add(_header);

        _timer = new System.Windows.Forms.Timer { Interval = 1000 };
        _timer.Tick += (_, __) => RefreshList();
        _timer.Start();

        Shown += (_, __) => RefreshList();
    }

    private void RefreshList()
    {
        try
        {
            var peers = _provider?.Invoke() ?? new List<PeerStat>();
            _header.Text = peers.Count == 0
                ? "战局对端：暂无（需要管理员权限抓包，且游戏需在战局中）"
                : $"战局对端：共 {peers.Count} 个（按流量排序）";

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (var p in peers)
            {
                var (geo, iso) = _geo?.Lookup2(p.Ip) ?? ("", "");
                string region = Regions.Of(iso);
                string tag = Regions.Tag(region) + (Regions.IsCloudIsp(geo) ? "·中继" : "");
                var item = new ListViewItem(p.Ip);
                item.SubItems.Add(p.Port.ToString());
                item.SubItems.Add(tag);
                item.SubItems.Add(geo);
                item.SubItems.Add(p.Packets.ToString());
                item.SubItems.Add(p.RttMs.HasValue ? $"{p.RttMs.Value:F0} ms" : "—");
                _list.Items.Add(item);
            }
            _list.EndUpdate();
        }
        catch { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        _timer?.Stop();
        base.OnFormClosing(e);
    }
}
