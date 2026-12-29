// ============================================================
// GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）
// Copyright (c) 2026 hgd212 · https://github.com/hgd212/gta5-latency-osd
// 许可：PolyForm Noncommercial 1.0.0 —— 禁止任何商业用途
// 允许无需授权复制、修改、分发本代码，但必须保留本注释并注明来源与作者。
// 商业授权 / 联系：xgnxhjg38@gmail.com
// ============================================================
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace GtaLatencyOsd;

public sealed class OverlayForm : Form
{
    private const int HK_TOGGLE = 1;
    private const int HK_PAUSE = 2;
    private const int HK_LEFT = 3;
    private const int HK_RIGHT = 4;
    private const int HK_UP = 5;
    private const int HK_DOWN = 6;
    private const int HK_PERF = 7;

    private static readonly Color ColGreen = Color.FromArgb(255, 118, 219, 142);
    private static readonly Color ColYellow = Color.FromArgb(255, 246, 199, 92);
    private static readonly Color ColRed = Color.FromArgb(255, 244, 110, 110);
    private static readonly Color ColGray = Color.FromArgb(255, 150, 155, 162);
    private static readonly Color ColText = Color.FromArgb(240, 236, 238, 242);
    private static readonly Color ColDim = Color.FromArgb(175, 168, 173, 182);
    private static readonly Color ColRosLine = Color.FromArgb(235, 120, 190, 255);
    private static readonly Color ColPeerLine = Color.FromArgb(235, 255, 176, 90);

    private readonly LatencyEngine _engine;
    private readonly AppConfig _cfg;
    private readonly UdpPeerCapture _capture;
    private readonly GeoIpService _geo;
    private readonly SessionTracker _tracker;

    private readonly SessionMonitor _monitor;
    private readonly UuAccelerator _uu;
    private readonly PublicIpService _publicIp;
    private readonly PerfMonitor _perf;
    private PerfPanelForm _perfPanel;
    private ToolStripMenuItem _miToggle;
    private ToolStripMenuItem _miPause;
    private readonly System.Windows.Forms.Timer _uiTimer;
    private readonly System.Windows.Forms.Timer _topTimer;
    private readonly System.Windows.Forms.Timer _gameTimer;
    private NotifyIcon _tray;
    private bool _gameRunning;
    private bool _uuRunning;
    private bool _captureStarted;
    private bool _userHidden;
    private PeerListForm _peerListForm;
    private bool _paused;
    private float _fontScale = -1f;
    private Font _fontTitle, _fontRow, _fontSmall, _fontStatus;
    private SolidBrush _brText, _brDim, _brGreen, _brYellow, _brRed, _brGray;
    private Bitmap _buffer;
    private int _lastX;
    private int _lastY;
    private DateTime _lastRenderError = DateTime.MinValue;
    private TargetState _primary;
    private bool _moveMode;
    private bool _dragging;
    private Point _dragCursor;
    private int _posX = int.MinValue;
    private readonly RockstarIdService _rockstar = new();
    private readonly AcceleratorNodeService _accelNode = new();
    private string _directIp = "";
    private string _srvKey = "";
    private string _srvIp = "";
    private int _srvPort;
    private string _srvProto = "";
    private string _srvGeo = "";
    private double? _srvMs;
    private DateTime _srvProbeAt = DateTime.MinValue;
    private int _srvProbing;
    private int _posY = int.MinValue;

    public OverlayForm(LatencyEngine engine, AppConfig cfg, UdpPeerCapture capture, GeoIpService geo, SessionTracker tracker, UuAccelerator uu, PublicIpService publicIp, PerfMonitor perf)
    {
        _engine = engine;
        _cfg = cfg;
        _capture = capture;
        _geo = geo;
        _tracker = tracker;
        _uu = uu;
        _publicIp = publicIp;
        _perf = perf;

        _monitor = new SessionMonitor(cfg.StuckCloudWarningSeconds, cfg.SessionTargetMinutes, cfg.SyncStuckSeconds);

        _brText = new SolidBrush(ColText);
        _brDim = new SolidBrush(ColDim);
        _brGreen = new SolidBrush(ColGreen);
        _brYellow = new SolidBrush(ColYellow);
        _brRed = new SolidBrush(ColRed);
        _brGray = new SolidBrush(ColGray);

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Color.Black;
        Text = "GTA5 延迟悬浮窗";
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);


        _uiTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _uiTimer.Tick += (_, __) => { Sample(); Render(); };

        _gameTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _gameTimer.Tick += (_, __) => CheckGame();

        CreateTray();

        Load += (_, __) =>
        {
            CheckGame();
            if (_cfg.StartWithGame && !_gameRunning)
            {
                // Form.Load 里直接 Hide 会被随后的 Show 覆盖，延后到消息循环里再隐藏
                BeginInvoke(new Action(() =>
                {
                    if (_cfg.StartWithGame && !_gameRunning) Hide();
                }));
            }
            EnsurePerfPanel();
            MaybeAutoCheckUpdates();
            if (Environment.GetEnvironmentVariable("GTAOSD_TEST_UPDATE") == "1") CheckUpdates(false);
            if (Environment.GetEnvironmentVariable("GTAOSD_OPEN_SETTINGS") == "1")
                BeginInvoke(new Action(OpenSettings));
            if (Environment.GetEnvironmentVariable("GTAOSD_OPEN_PEERS") == "1")
            {
                BeginInvoke(new Action(ShowPeerList));
            }
            Render();
        };

        _uiTimer.Start();
        _gameTimer.Start();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 分层窗口由 UpdateLayeredWindow 负责绘制，绝不擦背景（否则会黑闪）
    }


    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterHotkeys();
    }

    protected override void WndProc(ref Message m)
    {
        if (_moveMode)
        {
            switch (m.Msg)
            {
                case 0x0201: // WM_LBUTTONDOWN
                    _dragging = true;
                    _dragCursor = Cursor.Position;
                    Native.SetCapture(Handle);
                    return;
                case 0x0200: // WM_MOUSEMOVE
                    if (_dragging)
                    {
                        var p = Cursor.Position;
                        _posX += p.X - _dragCursor.X;
                        _posY += p.Y - _dragCursor.Y;
                        _dragCursor = p;
                        Native.SetWindowPos(Handle, IntPtr.Zero, _posX, _posY, 0, 0,
                            Native.SWP_NOSIZE | Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
                        return;
                    }
                    break;
                case 0x0202: // WM_LBUTTONUP
                    if (_dragging) { EndMoveMode(); return; }
                    break;
            }
        }

        if (m.Msg == 0x0014) // WM_ERASEBKGND
        {
            m.Result = (IntPtr)1;
            return;
        }

        if (m.Msg == Native.WM_DISPLAYCHANGE || m.Msg == Native.WM_DPICHANGED)
        {
            Program.Log($"display change msg=0x{m.Msg:X}");
            ResetDisplayAndRender();
            base.WndProc(ref m);
            return;
        }

        if (m.Msg == Native.WM_HOTKEY)
        {
            int id = m.WParam.ToInt32();
            switch (id)
            {
                case HK_TOGGLE:
                    if (Visible) { _userHidden = true; Hide(); }
                    else { _userHidden = false; Show(); Render(); }
                    return;
                case HK_PAUSE:
                    _paused = !_paused;
                    _engine.Paused = _paused;
                    Render();
                    return;
                case HK_LEFT: Nudge(-12, 0); return;
                case HK_RIGHT: Nudge(12, 0); return;
                case HK_UP: Nudge(0, -12); return;
                case HK_DOWN: Nudge(0, 12); return;
                case HK_PERF: TogglePerfPanel(); return;
            }
        }
        base.WndProc(ref m);
    }

    private void ResetDisplayAndRender()
    {
        try
        {
            _fontScale = -1f;
            _buffer?.Dispose();
            _buffer = null;

            if (_cfg.StartWithGame && !_gameRunning) return;

            _userHidden = false;
            Show();
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
            Render();
        }
        catch { }
    }

    private void Nudge(int dx, int dy)
    {
        if (_cfg.WindowX < 0) _cfg.WindowX = _lastX;
        _cfg.WindowX += dx;
        _cfg.WindowY += dy;
        _cfg.Save();
        Render();
    }

    private void CreateTray()
    {
        var menu = new ContextMenuStrip();
        ToolStripMenuItem perfItem = null;
        _miToggle = new ToolStripMenuItem($"显示 / 隐藏 ({_cfg.HotkeyToggle})");
        _miToggle.Click += (_, __) =>
        {
            if (Visible) { _userHidden = true; Hide(); }
            else { _userHidden = false; Show(); Render(); }
        };
        menu.Items.Add(_miToggle);

        _miPause = new ToolStripMenuItem($"暂停 / 继续 ({_cfg.HotkeyPause})");
        _miPause.Click += (_, __) => { _paused = !_paused; _engine.Paused = _paused; Render(); };
        menu.Items.Add(_miPause);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("设置…", null, (_, __) => OpenSettings());

        var stuckItem = new ToolStripMenuItem("卡云提醒") { Checked = _cfg.EnableStuckAlert };
        stuckItem.Click += (_, __) =>
        {
            _cfg.EnableStuckAlert = !_cfg.EnableStuckAlert;
            stuckItem.Checked = _cfg.EnableStuckAlert;
            _cfg.Save();
        };
        menu.Items.Add(stuckItem);

        var regionMenu = new ToolStripMenuItem("偏好区域");
        foreach (var r in Regions.Selectable)
        {
            var item = new ToolStripMenuItem(r);
            item.Click += (_, __) => { _cfg.PreferredRegion = r; _cfg.Save(); Render(); };
            regionMenu.DropDownItems.Add(item);
        }
        menu.Items.Add(regionMenu);


        menu.Items.Add("区域切换指引…", null, (_, __) => ShowRegionGuide());

        if (!UdpPeerCapture.IsElevated)
            menu.Items.Add("以管理员身份重启（抓取战局对端）", null, (_, __) => RelaunchElevated());

        var gameOnlyItem = new ToolStripMenuItem("仅游戏运行时显示") { Checked = _cfg.StartWithGame };
        gameOnlyItem.Click += (_, __) =>
        {
            _cfg.StartWithGame = !_cfg.StartWithGame;
            gameOnlyItem.Checked = _cfg.StartWithGame;
            _cfg.Save();
        };
        menu.Items.Add(gameOnlyItem);

        var autostartItem = new ToolStripMenuItem("随游戏启动（登录后常驻）") { Checked = AutostartManager.IsEnabled() };
        autostartItem.Click += (_, __) =>
        {
            bool ok = autostartItem.Checked ? AutostartManager.Disable() : AutostartManager.Enable();
            if (ok) autostartItem.Checked = !autostartItem.Checked;
            else MessageBox.Show("操作失败：需要管理员权限（当前可能未提权）。", "GTA5 延迟悬浮窗",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        };

        menu.Items.Add(autostartItem);
        menu.Opening += (_, __) =>
        {

            autostartItem.Checked = AutostartManager.IsEnabled();
            if (perfItem != null) perfItem.Checked = _cfg.EnablePerfPanel;
            autostartItem.Enabled = UdpPeerCapture.IsElevated;
            foreach (ToolStripMenuItem item in regionMenu.DropDownItems)
                item.Checked = item.Text == (_cfg.PreferredRegion ?? Regions.Auto);
        };

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("移动延迟面板位置（拖动）…", null, (_, __) => BeginMoveMode());
        menu.Items.Add("移动性能面板位置（拖动）…", null, (_, __) =>
        {
            EnsurePerfPanel();
            _perfPanel?.Show();
            _perfPanel?.BeginMoveMode();
        });
        perfItem = new ToolStripMenuItem("性能监测面板") { Checked = _cfg.EnablePerfPanel };
        perfItem.Click += (_, __) =>
        {
            TogglePerfPanel();
            if (perfItem != null) perfItem.Checked = _cfg.EnablePerfPanel;
        };
        menu.Items.Add(perfItem);
        menu.Items.Add("诊断 FPS（PresentMon）…", null, (_, __) =>
        {
            try
            {
                string path = _perf.RunPresentMonDiagnostics(4);
                MessageBox.Show("诊断已写入：\n" + path, "FPS 诊断", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show("诊断失败：" + ex.Message); }
        });
        menu.Items.Add("检查更新…", null, (_, __) => CheckUpdates(false));
        menu.Items.Add("查看战局对端列表…", null, (_, __) => ShowPeerList());
        menu.Items.Add("导出曲线数据 CSV", null, (_, __) => ExportCsv());
        menu.Items.Add("战局记录", null, (_, __) => ShowSessions());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出", null, (_, __) => Close());

        _tray = new NotifyIcon
        {
            Icon = SystemIcons.Information,
            Text = "GTA5 延迟悬浮窗",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _tray.DoubleClick += (_, __) => OpenSettings();
    }

    /// <summa    /// <summary>从抓到的对端里选出“战局服务器/中继”并异步测真实 RTT。</summary>
    private void UpdateServerProbe(List<PeerStat> peers)
    {
        try
        {
            if (peers == null || peers.Count == 0) return;

            PeerStat cand = peers
                .Where(p => p.Bytes > 0 && !string.IsNullOrEmpty(p.Ip))
                .OrderByDescending(p => DirectProbe.IsServicePort(p.Port) ? 1 : 0)
                .ThenByDescending(p => p.Bytes)
                .FirstOrDefault();
            if (cand == null) return;

            string key = cand.Ip + ":" + cand.Port;
            bool changed = !string.Equals(key, _srvKey, StringComparison.OrdinalIgnoreCase);
            if (changed)
            {
                _srvKey = key;
                _srvIp = cand.Ip;
                _srvPort = cand.Port;
                _srvProto = "";
                _srvGeo = "";
                _srvMs = null;
            }

            if (!changed && (DateTime.Now - _srvProbeAt).TotalSeconds < 3.0) return;
            if (Interlocked.CompareExchange(ref _srvProbing, 1, 0) != 0) return;

            string ip = cand.Ip;
            int port = cand.Port;
            Task.Run(() =>
            {
                try
                {
                    var (proto, ms) = DirectProbe.Probe(ip, port);
                    var (geo, iso) = _geo != null ? _geo.Lookup2(ip) : ("", "");
                    _srvProto = proto;
                    _srvMs = ms;
                    _srvGeo = geo;
                    _srvProbeAt = DateTime.Now;
                    Program.Log($"session server {ip}:{port} -> {proto} {ms:F0}ms {geo}");
                }
                catch (Exception ex) { Program.Log("session server probe: " + ex.Message); }
                finally { Interlocked.Exchange(ref _srvProbing, 0); }
            });
        }
        catch { }
    }

    /// <summary>按入口服务器 IP 的归属地推断加速器节点地区。</summary>
    private string NodeFromIp(string ip)
    {
        if (string.IsNullOrWhiteSpace(ip) || _geo == null) return "";
        try
        {
            var (_, iso) = _geo.Lookup2(ip);
            return (iso ?? "").ToUpperInvariant() switch
            {
                "HK" => "香港",
                "JP" => "日本",
                "US" => "美国",
                "SG" => "新加坡",
                "KR" => "韩国",
                "TW" => "台湾",
                "GB" or "DE" or "NL" or "FR" => "欧洲",
                "RU" => "俄罗斯",
                "AU" => "澳大利亚",
                _ => "",
            };
        }
        catch { return ""; }
    }

    private string BuildServerLine()
    {
        if (string.IsNullOrEmpty(_srvIp)) return null;

        string geoText = _srvGeo ?? "";
        if (geoText.Length > 14) geoText = geoText.Substring(0, 14) + "…";
        string geo = string.IsNullOrEmpty(geoText) ? "" : " · " + geoText;
        string ms;
        if (_srvMs.HasValue) ms = $" · 真实 {_srvMs.Value:F0}ms ({_srvProto})";
        else if (_srvProto == "none") ms = " · 真实 — (被拦)";
        else ms = " · 真实 探测中…";

        string rid = string.IsNullOrWhiteSpace(_cfg.RockstarIdOverride) ? _rockstar.Id : _cfg.RockstarIdOverride.Trim();
        string head = string.IsNullOrEmpty(rid) ? "服务器" : $"R* ID {rid} · 主机";
        return $"{head} {_srvIp}:{_srvPort}{geo}{ms}";
    }

    private void MaybeAutoCheckUpdates()
    {
        try
        {
            if (!_cfg.CheckUpdateOnStart) return;
            if (DateTime.TryParse(_cfg.LastUpdateCheckUtc, null,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var last)
                && (DateTime.UtcNow - last.ToUniversalTime()).TotalHours < 24)
                return;

            CheckUpdates(true);
        }
        catch { }
    }

    private void CheckUpdates(bool silent)
    {
        string channel = _cfg.UpdateChannel ?? "stable";
        Task.Run(async () =>
        {
            try
            {
                var (release, newer) = await UpdateService.CheckAsync(channel).ConfigureAwait(false);

                _cfg.LastUpdateCheckUtc = DateTime.UtcNow.ToString("o");
                try { _cfg.Save(); } catch { }

                if (release == null)
                {
                    if (!silent) BeginInvoke(new Action(() =>
                        MessageBox.Show("没有找到可用版本（可能仓库还没有发布 Release）。", "检查更新",
                            MessageBoxButtons.OK, MessageBoxIcon.Information)));
                    return;
                }

                if (!newer)
                {
                    if (!silent) BeginInvoke(new Action(() =>
                        MessageBox.Show($"当前已是最新版本：{UpdateService.CurrentVersion()}", "检查更新",
                            MessageBoxButtons.OK, MessageBoxIcon.Information)));
                    return;
                }

                string body = (release.Body ?? "").Trim();
                if (body.Length > 700) body = body.Substring(0, 700) + "…";

                BeginInvoke(new Action(() =>
                {
                    string text = $"发现新版本 {release.Tag}（当前 {UpdateService.CurrentVersion()}）\n\n{body}\n\n是否打开下载页面？";
                    var r = MessageBox.Show(text, "发现更新",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                    if (r == DialogResult.Yes)
                    {
                        try
                        {
                            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(release.HtmlUrl)
                            {
                                UseShellExecute = true
                            });
                        }
                        catch { }
                    }
                }));
            }
            catch (Exception ex)
            {
                Program.Log("update check: " + ex.Message);
                if (!silent) BeginInvoke(new Action(() =>
                    MessageBox.Show("检查更新失败：\n" + ex.Message, "检查更新",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning)));
            }
        });
    }

    private void OpenSettings()
    {
        try
        {
            using var f = new SettingsForm(_cfg);
            if (f.ShowDialog(this) == DialogResult.OK) ApplySettings();
        }
        catch (Exception ex)
        {
            Program.Log("settings dialog: " + ex);
            MessageBox.Show("打开设置失败：" + ex.Message, "GTA5 延迟悬浮窗", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ApplySettings()
    {
        try
        {
            for (int id = HK_TOGGLE; id <= HK_PERF; id++) Native.UnregisterHotKey(Handle, id);
            RegisterHotkeys();
            UpdateTrayLabels();

            if (_cfg.EnablePerfPanel)
            {
                EnsurePerfPanel();
                if (Visible) _perfPanel?.Show();
            }
            else
            {
                try { _perfPanel?.Close(); } catch { }
                _perfPanel = null;
            }

            _posX = int.MinValue;
            _posY = int.MinValue;
            Render();
            Program.Log("settings applied");
        }
        catch (Exception ex) { Program.Log("apply settings: " + ex.Message); }
    }

    private void UpdateTrayLabels()
    {
        if (_miToggle != null) _miToggle.Text = $"显示 / 隐藏 ({_cfg.HotkeyToggle})";
        if (_miPause != null) _miPause.Text = $"暂停 / 继续 ({_cfg.HotkeyPause})";
    }

    private void EnsurePerfPanel()
    {
        if (!_cfg.EnablePerfPanel) return;
        if (_perfPanel != null && !_perfPanel.IsDisposed) return;

        _perfPanel = new PerfPanelForm(_perf, _cfg);
        _perfPanel.Show();
    }

    private void TogglePerfPanel()
    {
        _cfg.EnablePerfPanel = !_cfg.EnablePerfPanel;
        _cfg.Save();

        if (_cfg.EnablePerfPanel)
        {
            EnsurePerfPanel();
            _perfPanel?.Show();
        }
        else
        {
            try { _perfPanel?.Hide(); } catch { }
            _perfPanel?.Close();
            _perfPanel = null;
        }
    }

    private void ShowPeerList()
    {
        if (_peerListForm != null && !_peerListForm.IsDisposed)
        {
            _peerListForm.Activate();
            return;
        }
        _peerListForm = new PeerListForm(() => GetPeers(100).OrderByDescending(p => p.Packets).ToList(), _geo);
        _peerListForm.FormClosed += (_, __) => _peerListForm = null;
        _peerListForm.Show();
    }

    private void ExportCsv()
    {
        try
        {
            var path = _tracker.ExportCsv();
            _tray.ShowBalloonTip(5000, "已导出曲线数据", path, ToolTipIcon.Info);
        }
        catch (Exception ex)
        {
            MessageBox.Show("导出失败：" + ex.Message, "GTA5 延迟悬浮窗", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ShowSessions()
    {
        var list = _tracker.GetSessions(8);
        if (list.Count == 0)
        {
            MessageBox.Show("还没有完成的战局记录。\n\n对端出现即开局，对端消失超过 8 秒自动结算。",
                "战局记录", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var text = string.Join(Environment.NewLine, list.Select(r =>
            $"{r.Start:HH:mm:ss} ~ {r.End:HH:mm:ss}  {r.Duration.TotalSeconds:F0}s  平均 {r.AvgRos:F0}ms（{r.MinRos:F0}~{r.MaxRos:F0}）  对端 {r.AvgPeer:F0}ms"));

        MessageBox.Show(text, "最近战局", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }


    private void ShowRegionGuide()
    {
        var peers = GetPeers(64);
        var lines = new List<string>
        {
            "GTA Online 没有可选的“服务器”，战局是 P2P：",
            "  · 匹配到的战局主机 / 中继决定实际“区服”",
            "  · 你的出口 IP 所在区域会明显影响匹配对象",
            "",
        };

        if (peers.Count > 0)
        {
            lines.Add("当前战局对端：");
            foreach (var p in peers)
            {
                var (geo, iso) = _geo?.Lookup2(p.Ip) ?? ("", "");
                string rtt = p.RttMs.HasValue ? $"{p.RttMs.Value:F0}ms" : "—";
                lines.Add($"  {p.Ip}:{p.Port}  {Regions.Of(iso)}  {rtt}  {geo}");
            }
        }
        else
        {
            lines.Add("当前未检测到战局对端（需要管理员权限抓包）。");
        }

        lines.Add("");
        lines.Add("切换区域的做法：");
        lines.Add("  1) 网易UU加速器 → 加速节点改为目标区域（欧洲/美国）");
        lines.Add("  2) 或代理 / VPN 出口改到目标区域（全局或 TUN 模式）");
        lines.Add("  3) 退出战局重新匹配，然后看面板“战局区域”一行是否变化");
        lines.Add("");
        lines.Add("提示：本工具只做识别与验证，不修改游戏或网络设置。");

        MessageBox.Show(string.Join(Environment.NewLine, lines), "区域切换指引",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void RelaunchElevated()
    {
        try
        {
            var psi = new ProcessStartInfo(Application.ExecutablePath)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = AppContext.BaseDirectory,
            };
            Process.Start(psi);
            Application.Exit();
        }
        catch { }
    }

    private void CheckGame()
    {
        bool running = false;
        foreach (var name in _cfg.GameProcesses)
        {
            try
            {
                if (Process.GetProcessesByName(name).Length > 0) { running = true; break; }
            }
            catch { }
        }

        if (!running)
        {
            try { if (Native.FindWindow("grcWindow", null) != IntPtr.Zero) running = true; } catch { }
        }
        if (!running && Environment.GetEnvironmentVariable("GTAOSD_FAKE_GAME") == "1") running = true;
        if (Environment.GetEnvironmentVariable("GTAOSD_FAKE_NOGAME") == "1") running = false;

        try { _uuRunning = Process.GetProcessesByName("uu").Length > 0; } catch { _uuRunning = false; }

        if (running != _gameRunning)
        {
            _gameRunning = running;
            Program.Log($"game running={running}");

            if (_cfg.StartWithGame)
            {
                if (running)
                {
                    EnsureCaptureStarted();
                    _engine.Paused = _paused;
                    if (!Visible && !_userHidden)
                    {
                        Show();
                        Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_SHOWWINDOW);
                    }
                    Render();
                }
                else
                {
                    StopCaptureIfStarted();
                    _engine.Paused = true;
                    if (Visible) Hide();
                }
            }
            else
            {
                Render();
            }
        }

        if (!_cfg.StartWithGame && _cfg.HideWhenGameMissing)
        {
            if (!running && Visible) Hide();
            else if (running && !Visible) { Show(); Render(); }
        }
    }

    /// <summary>真实抓包结果优先；设置 GTAOSD_FAKE_PEERS 时用模拟对端（调试/演示用）。</summary>
    private List<PeerStat> GetPeers(int max)
    {
        var real = _capture?.Snapshot(max) ?? new List<PeerStat>();
        if (real.Count > 0) return real;

        var spec = Environment.GetEnvironmentVariable("GTAOSD_FAKE_PEERS");
        if (string.IsNullOrWhiteSpace(spec)) return real;

        var list = new List<PeerStat>();
        foreach (var item in spec.Split(',', StringSplitOptions.RemoveEmptyEntries).Take(max))
        {
            var parts = item.Split(':');
            if (parts.Length < 2) continue;
            if (!int.TryParse(parts[1], out int port)) port = 6672;
            var rnd = new Random(parts[0].GetHashCode() + DateTime.Now.Second / 3);
            list.Add(new PeerStat
            {
                Ip = parts[0].Trim(),
                Port = port,
                Packets = 100,
                Bytes = 100000,
                LastSeen = DateTime.Now,
                RttMs = 55 + rnd.Next(0, 80),
            });
        }
        return list;
    }

    private void EnsureCaptureStarted()
    {
        if (!_cfg.EnablePeerCapture || _capture == null || _captureStarted) return;
        _capture.Start();
        _captureStarted = _capture.Available;
        Program.Log($"capture start requested: {_capture.Status}");
    }

    private void StopCaptureIfStarted()
    {
        if (_capture == null || !_captureStarted) return;
        _capture.Stop();
        _captureStarted = false;
        Program.Log("capture stopped");
    }

    private void Sample()
    {
        if (_paused) return;

        _primary ??= _engine.Targets.FirstOrDefault(t => t.Config.Mode == "tcp") ?? _engine.Targets.FirstOrDefault();
        var snap = _primary?.Snapshot();
        double? ros = snap?.last;

        int peerCount = 0;
        double? peer = null;
        string peerIp = "";
        double kbps = 0;
        bool fakeCapture = Environment.GetEnvironmentVariable("GTAOSD_FAKE_CAPTURE") == "1";
        bool captureAvailable = _capture?.Available == true || fakeCapture;

        try
        {
            var peers = GetPeers(64);
            peerCount = peers.Count;
            if (peers.Count > 0)
            {
                peerIp = peers[0].Ip;
                peer = peers[0].RttMs;
            }
            if (_capture?.Available == true) kbps = _capture.TrafficSample().kbps;
            else if (fakeCapture) kbps = 36.0;
        }
        catch { }

        bool justStuck = _monitor.Update(_gameRunning, peerCount, kbps, captureAvailable);
        if (justStuck && _cfg.EnableStuckAlert)
        {
            Program.Log($"stuck cloud: {_monitor.Describe()}");
            _tray.ShowBalloonTip(8000, "疑似卡云", _monitor.Describe() + "\n可以试试切加速器节点或重启战局。", ToolTipIcon.Warning);
        }

        _tracker.Tick(ros, peer, peerIp);
    }

    private float UiScale => Math.Max(0.5f, DeviceDpi / 96f * _cfg.Scale);

    private void EnsureFonts(float s)
    {
        if (Math.Abs(s - _fontScale) < 0.001f && _fontTitle != null) return;

        _fontTitle?.Dispose();
        _fontRow?.Dispose();
        _fontSmall?.Dispose();
        _fontStatus?.Dispose();

        _fontTitle = new Font("Microsoft YaHei UI", 10.5f * s, FontStyle.Bold, GraphicsUnit.Point);
        _fontRow = new Font("Microsoft YaHei UI", 9.5f * s, FontStyle.Regular, GraphicsUnit.Point);
        _fontSmall = new Font("Microsoft YaHei UI", 8f * s, FontStyle.Regular, GraphicsUnit.Point);
        _fontStatus = new Font("Microsoft YaHei UI", 8.5f * s, FontStyle.Regular, GraphicsUnit.Point);
        _fontScale = s;
    }

    private void RegisterHotkeys()
    {
        RegisterOne(HK_TOGGLE, _cfg.HotkeyToggle ?? "Ctrl+Shift+F9", "Ctrl+Shift+F9");
        RegisterOne(HK_PAUSE, _cfg.HotkeyPause ?? "Ctrl+Shift+F10", "Ctrl+Shift+F10");
        RegisterOne(HK_LEFT, "Ctrl+Shift+Left", null);
        RegisterOne(HK_UP, "Ctrl+Shift+Up", null);
        RegisterOne(HK_RIGHT, "Ctrl+Shift+Right", null);
        RegisterOne(HK_DOWN, "Ctrl+Shift+Down", null);
        RegisterOne(HK_PERF, _cfg.HotkeyPerfPanel ?? "Ctrl+Shift+F11", "Ctrl+Shift+F11");
    }

    private void RegisterOne(int id, string spec, string fallback)
    {
        try
        {
            var (mods, vk) = ParseHotkey(spec);
            if (vk != 0 && Native.RegisterHotKey(Handle, id, mods, vk))
            {
                Program.Log("hotkey ok: " + spec);
                return;
            }

            Program.Log($"hotkey failed: {spec} err={System.Runtime.InteropServices.Marshal.GetLastWin32Error()}");

            if (!string.IsNullOrEmpty(fallback) && !string.Equals(fallback, spec, StringComparison.OrdinalIgnoreCase))
            {
                var (m2, v2) = ParseHotkey(fallback);
                if (v2 != 0 && Native.RegisterHotKey(Handle, id, m2, v2))
                    Program.Log("hotkey fallback ok: " + fallback);
            }
        }
        catch (Exception ex) { Program.Log("hotkey error: " + ex.Message); }
    }

    private static (uint mods, uint vk) ParseHotkey(string spec)
    {
        uint mods = 0;
        uint vk = 0;
        foreach (var raw in (spec ?? "").Split('+'))
        {
            var p = raw.Trim();
            if (p.Length == 0) continue;
            switch (p.ToLowerInvariant())
            {
                case "ctrl":
                case "control": mods |= Native.MOD_CONTROL; break;
                case "alt": mods |= Native.MOD_ALT; break;
                case "shift": mods |= Native.MOD_SHIFT; break;
                case "win": mods |= 0x0008; break;
                default:
                    if (Enum.TryParse<Keys>(p, true, out var key) && key != Keys.None)
                        vk = (uint)key;
                    break;
            }
        }
        if (mods != 0) mods |= Native.MOD_NOREPEAT;
        return (mods, vk);
    }

    private void EnsureTopmost()
    {
        if (!_cfg.KeepTopmost || !Visible || _userHidden) return;
        try
        {
            long ex = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
            if ((ex & Native.WS_EX_TOPMOST) == 0)
            {
                Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0,
                    Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
        }
        catch { }
    }

    /// <summary>进入拖动模式：临时取消点击穿透，拖完保存位置。</summary>
    public void BeginMoveMode()
    {
        _moveMode = true;
        _dragging = false;
        long ex = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, (IntPtr)(ex & ~(long)Native.WS_EX_TRANSPARENT));
        Cursor = Cursors.SizeAll;
        Program.Log("overlay move mode on");
        Render();
    }

    private void EndMoveMode()
    {
        _moveMode = false;
        _dragging = false;
        try { Native.ReleaseCapture(); } catch { }
        long ex = Native.GetWindowLongPtr(Handle, Native.GWL_EXSTYLE).ToInt64();
        Native.SetWindowLongPtr(Handle, Native.GWL_EXSTYLE, (IntPtr)(ex | Native.WS_EX_TRANSPARENT));
        Cursor = Cursors.Default;
        _cfg.WindowX = _posX;
        _cfg.WindowY = _posY;
        _cfg.Save();
        Program.Log($"overlay moved to {_posX},{_posY}");
    }

    private void Render()
    {
        if (!IsHandleCreated || !Visible) return;

        try
        {
            if (_brText == null)
            {
                _brText = new SolidBrush(ColText);
                _brDim = new SolidBrush(ColDim);
                _brGreen = new SolidBrush(ColGreen);
                _brYellow = new SolidBrush(ColYellow);
                _brRed = new SolidBrush(ColRed);
                _brGray = new SolidBrush(ColGray);
            }

            float s = UiScale;
            EnsureFonts(s);

            int pad = (int)(12 * s);
            int width = (int)(372 * s);
            int titleH = (int)(28 * s);
            int rowH = (int)(21 * s);
            int sepH = (int)(12 * s);
            int summaryH = (int)(19 * s);
            int regionH = (int)(18 * s);
            int sessionH = (int)(17 * s);
            int chartH = (int)(58 * s);
            int progressH = (int)(9 * s);
            int lineH = (int)(17 * s);
            int footerH = (int)(16 * s);

            var targets = _engine.Targets;
            var rows = new List<(string label, string value, Color color)>();
            TargetState primary = null;

            var snaps = targets.Select(t => (t, snap: t.Snapshot())).ToList();
            bool anyOtherOk = snaps.Any(x => x.t.Config.Host != "auto" && x.snap.last.HasValue);

            foreach (var (t, snap) in snaps)
            {
                if (primary == null && t.Config.Mode == "tcp") primary = t;

                string label = t.Config.Name;

                var (proto, best) = t.SelectBest();
                string suffix = proto switch
                {
                    "udp" => " (UDP)",
                    "tls" => " (TLS)",
                    "tcp" => " (TCP)",
                    _ => "",
                };

                string value;
                Color color;
                if (best.HasValue)
                {
                    value = $"{best.Value:F0} ms{suffix}";
                    color = best.Value <= t.Config.WarnMs ? ColGreen
                          : best.Value <= t.Config.BadMs ? ColYellow
                          : ColRed;
                }
                else if (t.Config.Host == "auto" && anyOtherOk)
                {
                    value = "本地";
                    color = ColGreen;
                }
                else
                {
                    value = "超时";
                    color = ColGray;
                }
                rows.Add((label, value, color));
            }

            primary ??= targets.FirstOrDefault();
            var psnap = primary?.Snapshot();

            // ---- 战局对端 / 区域 ----
            var peers = GetPeers(64);
            _rockstar.Refresh();
            UpdateServerProbe(peers);
            var peerRows = new List<(string label, string value, Color color, string geo)>();
            var peerDetails = new List<(PeerStat p, string geo, string iso, string region)>();
            string regionText = "";
            string extraPeersText = "";
            Color regionColor = ColDim;
            if (_cfg.EnablePeerCapture)
            {
                if (peers.Count > 0)
                {
                    foreach (var p in peers)
                    {
                        var (geo, iso) = _geo?.Lookup2(p.Ip) ?? ("", "");
                        peerDetails.Add((p, geo, iso, Regions.Of(iso)));
                    }

                    int shown = 0;
                    foreach (var d in peerDetails)
                    {
                        if (shown >= 12) break;
                        shown++;

                        string label = $"{d.p.Ip}:{d.p.Port}";
                        string value;
                        Color color;
                        if (d.p.RttMs.HasValue)
                        {
                            value = $"{d.p.RttMs.Value:F0}ms";
                            color = d.p.RttMs.Value <= 80 ? ColGreen : d.p.RttMs.Value <= 150 ? ColYellow : ColRed;
                        }
                        else
                        {
                            value = "—";
                            color = ColGray;
                        }

                        string tag = Regions.Tag(d.region) + (Regions.IsCloudIsp(d.geo) ? "·中继" : "");
                        string geo = string.IsNullOrEmpty(d.geo) ? "" : $"[{tag}] {d.geo}";
                        peerRows.Add((label, value, color, geo));
                    }

                    if (peerDetails.Count > shown)
                        extraPeersText = $"… 还有 {peerDetails.Count - shown} 个（托盘→对端列表）";

                    // 按“流量权重”投票：包数越多越可信；云厂商/机房 IP（中继）权重降低
                    var votes = new Dictionary<string, double>();
                    double totalWeight = 0;
                    foreach (var d in peerDetails)
                    {
                        if (d.region != Regions.Asia && d.region != Regions.Europe && d.region != Regions.America) continue;
                        double w = Math.Max(1, d.p.Packets);
                        if (Regions.IsCloudIsp(d.geo)) w *= 0.25;
                        votes[d.region] = votes.TryGetValue(d.region, out var old) ? old + w : w;
                        totalWeight += w;
                    }

                    string dominant = "未知";
                    double share = 0;
                    if (votes.Count > 0 && totalWeight > 0)
                    {
                        var top = votes.OrderByDescending(kv => kv.Value).First();
                        dominant = top.Key;
                        share = top.Value / totalWeight;
                    }

                    string pref = string.IsNullOrWhiteSpace(_cfg.PreferredRegion) ? Regions.Auto : _cfg.PreferredRegion;
                    regionText = totalWeight > 0
                        ? $"战局区域 {dominant} {share * 100:F0}% · {peerDetails.Count} 对端"
                        : $"战局区域 未知 · {peerDetails.Count} 对端";

                    if (share < 0.6 && totalWeight > 0) regionText += "（混合）";

                    if (pref != Regions.Auto && pref != dominant && totalWeight > 0)
                    {
                        regionText += $"（偏好 {pref}）";
                        regionColor = ColYellow;
                    }
                    else
                    {
                        regionColor = dominant == Regions.Asia ? ColGreen
                                    : dominant == Regions.Other ? ColGray
                                    : ColYellow;
                    }
                }
                else
                {
                    string status = _capture?.Available == true ? "等待战局会话…" : (_capture?.Status ?? "未启用");
                    Color color = _capture?.Available == true ? ColDim : ColGray;
                    if (!UdpPeerCapture.IsElevated && _capture?.Available != true) color = ColYellow;
                    peerRows.Add(("战局对端", status, color, ""));
                    regionText = "战局区域 —";
                }
            }

            int peerLineH = (int)(19 * s);
            string serverLine = BuildServerLine();
            int peerBlockH = peerRows.Count * peerLineH;
            if (!string.IsNullOrEmpty(serverLine)) peerBlockH += peerLineH;
            if (!string.IsNullOrEmpty(extraPeersText)) peerBlockH += peerLineH;
            if (peerRows.Count > 0) peerBlockH += (int)(4 * s);

            // ---- 逐跳 ----
            var (hops, _, _) = _engine.TraceSnapshot();
            var hopLines = BuildHopLines(hops, width, pad);

            // ---- 曲线数据 ----
            var window = _tracker.GetSamples(Math.Max(20, _cfg.ChartSamples));

            var session = _tracker.CurrentSession;
            var lastSession = _tracker.LastSession;

            // ---- 加速器出口 / 入口 ----
            string accelLine1 = "", accelLine2 = "";
            Color accelColor = ColGray;
            if (_cfg.EnableUuLatency)
            {
                string vendorRaw = _capture?.AcceleratorVendor ?? "";
                var fakeVendor = Environment.GetEnvironmentVariable("GTAOSD_FAKE_VENDOR");
                if (!string.IsNullOrWhiteSpace(fakeVendor)) vendorRaw = fakeVendor.Trim();
                bool tun = LocalNetwork.TunnelDetected;
                bool procAccel = !string.IsNullOrEmpty(vendorRaw);
                bool accelRunning = tun || procAccel;

                string vendor = vendorRaw;
                if (string.IsNullOrEmpty(vendor) && tun)
                    vendor = LocalNetwork.TunnelName.Contains("Xy", StringComparison.OrdinalIgnoreCase) ? "迅游" : "加速器";
                string v = string.IsNullOrEmpty(vendor) ? "加速器" : vendor;

                string publicIp = _publicIp?.PublicIp ?? "";
                string entryIp = "";
                try
                {
                    var rem = _capture?.AcceleratorRemotes(1);
                    if (rem != null && rem.Count > 0) entryIp = rem[0].ip ?? "";
                }
                catch { }

                // 节点地区：优先按“加速器入口服务器 IP”的归属地推断（隧道服务器通常就在节点所在地），
                // 拿不到再退回加速器配置/日志扫描，最后才显示未识别。
                string nodeTxt = NodeFromIp(entryIp);
                if (string.IsNullOrEmpty(nodeTxt))
                {
                    _accelNode.Refresh(accelRunning);
                    nodeTxt = _accelNode.Node ?? "";
                }
                if (string.IsNullOrEmpty(nodeTxt)) nodeTxt = "未识别";

                if (!accelRunning)
                {
                    if (!string.IsNullOrEmpty(publicIp))
                    {
                        _directIp = publicIp;
                        var (g0, iso0) = _geo?.Lookup2(publicIp) ?? ("", "");
                        accelLine1 = $"公网 {publicIp}";
                        accelLine2 = $"[{Regions.Tag(Regions.Of(iso0))}] {g0}";
                        accelColor = ColDim;
                    }
                    else
                    {
                        accelLine1 = "加速器 — 未加速（加速器待机）";
                    }
                }
                else if (tun && !string.IsNullOrEmpty(publicIp))
                {
                    // TUN/全局接管：HTTP 也走隧道，这时公网 IP 才是真实出口
                    var (geo, iso) = _geo?.Lookup2(publicIp) ?? ("", "");
                    bool nodeIsCn = nodeTxt.Equals("中国", StringComparison.Ordinal);
                    bool sameAsDirect = (!string.IsNullOrEmpty(_directIp)
                                        && string.Equals(publicIp, _directIp, StringComparison.Ordinal))
                                        // 节点在香港/日本等境外，但公网 IP 还是中国大陆 → 本机 HTTP 未走隧道
                                        || (!nodeIsCn && nodeTxt != "未识别"
                                            && string.Equals(iso ?? "", "CN", StringComparison.OrdinalIgnoreCase));
                    if (sameAsDirect)
                    {
                        accelLine1 = $"{v} · 直连 {publicIp}（出口不可见）"
                                     + (_uu?.EntryMs is int e1 ? $" · 入口 {e1}ms" : "");
                        accelLine2 = $"节点 {nodeTxt} · 出口未被接管（需全局/TUN 模式）"
                                     + (_uu?.TunnelMs is int t1 ? $" · 隧道 {t1}ms" : "");
                        accelColor = ColYellow;
                    }
                    else
                    {
                        accelLine1 = $"{v} · 出口 {publicIp}"
                                     + (_uu?.EntryMs is int e1 ? $" · 入口 {e1}ms" : "");
                        accelLine2 = $"[{Regions.Tag(Regions.Of(iso))}] {geo} · 节点 {nodeTxt}"
                                     + (_uu?.TunnelMs is int t1 ? $" · 隧道 {t1}ms" : "");
                        accelColor = ColGreen;
                    }
                }
                else if (procAccel)
                {
                    // 进程级加速：只有游戏流量走加速器，本机 HTTP 仍是直连
                    // 所以“出口 IP”不可见，只能显示加速器入口（隧道服务器）
                    accelLine1 = $"{v} · " + (string.IsNullOrEmpty(entryIp) ? "入口 —" : $"入口 {entryIp}")
                                 + (_uu?.EntryMs is int e2 ? $" {e2}ms" : "");
                    accelLine2 = $"节点 {nodeTxt} · 出口 IP 不可见（进程级加速）";
                    accelColor = ColYellow;
                }
                else if (_uu?.TunnelMs is int tunnel)
                {
                    accelLine1 = $"加速器 隧道 {tunnel}ms" + (_uu.EntryMs is int e3 ? $" · 入口 {e3}ms" : "");
                    accelColor = ColGreen;
                }
                else
                {
                    accelLine1 = "加速器 — 未加速（加速器待机）";
                    accelColor = ColGray;
                }
            }
            int accelHeight = (string.IsNullOrEmpty(accelLine1) ? 0 : lineH)
                              + (string.IsNullOrEmpty(accelLine2) ? 0 : lineH);

            int height = pad + titleH + rows.Count * rowH + sepH + summaryH + lineH + progressH + sessionH + accelHeight
                         + (int)(4 * s) + chartH + (int)(6 * s)
                         + (peerRows.Count > 0 ? regionH : 0) + peerBlockH
                         + (hopLines.Count > 0 ? hopLines.Count * lineH + (int)(2 * s) : 0)
                         + footerH + pad;

            if (_buffer == null || _buffer.Width != width || _buffer.Height != height)
            {
                _buffer?.Dispose();
                _buffer = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
            }
            var bmp = _buffer;
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;

                int radius = (int)(8 * s);
                using (var path = RoundedRect(new Rectangle(0, 0, width - 1, height - 1), radius))
                using (var bg = new SolidBrush(Color.FromArgb(_cfg.BackgroundOpacity, 16, 18, 23)))
                using (var border = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, 1f * s)))
                {
                    g.FillPath(bg, path);
                    g.DrawPath(border, path);
                }

                using (var accent = new SolidBrush(Color.FromArgb(180, 90, 170, 255)))
                    g.FillRectangle(accent, pad, (int)(6 * s), (int)(3 * s), (int)(14 * s));

                float y = pad;
                g.DrawString("GTA5 线上全链路延迟", _fontTitle, _brText, pad + (int)(10 * s), y + (int)(1 * s));

                string status = _paused ? "已暂停" : _gameRunning ? "● 游戏在线" : "○ 未检测到游戏";
                Color statusColor = _paused ? ColYellow : _gameRunning ? ColGreen : ColGray;
                var statusSize = g.MeasureString(status, _fontStatus);
                g.DrawString(status, _fontStatus, new SolidBrush(statusColor), width - pad - statusSize.Width, y + (int)(4 * s));

                y += titleH;

                foreach (var row in rows)
                {
                    g.DrawString(row.label, _fontRow, _brDim, pad, y + (int)(1 * s));
                    var size = g.MeasureString(row.value, _fontSmall);
                    g.DrawString(row.value, _fontSmall, new SolidBrush(row.color), width - pad - size.Width, y + (int)(3 * s));
                    y += rowH;
                }

                using (var pen = new Pen(Color.FromArgb(55, 255, 255, 255), Math.Max(1f, 1f * s)))
                    g.DrawLine(pen, pad, y + (int)(3 * s), width - pad, y + (int)(3 * s));
                y += sepH;

                string summary = psnap != null
                    ? $"端到端 {psnap.Value.avg:F0}ms   抖动 {psnap.Value.jitter:F1}ms   丢包 {psnap.Value.loss:F1}%"
                    : "等待采样…";
                g.DrawString(summary, _fontSmall, _brText, pad, y);
                y += summaryH;

                // ---- 战局进度 ----
                string progText = "战局进度  " + _monitor.Describe();
                Color progColor = _monitor.Stuck ? ColRed
                    : _monitor.Phase == SessionPhase.InSession ? ColGreen
                    : (_monitor.Phase == SessionPhase.Connecting || _monitor.Phase == SessionPhase.Syncing) ? ColYellow
                    : ColGray;
                g.DrawString(progText, _fontSmall, new SolidBrush(progColor), pad, y);
                y += lineH;

                var barRect = new Rectangle(pad, (int)y, width - pad * 2, Math.Max(3, (int)(5 * s)));
                using (var barBg = new SolidBrush(Color.FromArgb(90, 255, 255, 255)))
                    g.FillRectangle(barBg, barRect);
                int fillW = (int)(barRect.Width * _monitor.Progress01());
                if (fillW > 0)
                    using (var barFill = new SolidBrush(progColor))
                        g.FillRectangle(barFill, new Rectangle(barRect.X, barRect.Y, fillW, barRect.Height));
                y += barRect.Height + (int)(4 * s);

                string sessionText;
                if (session.HasValue)
                {
                    var (dur, avgRos, avgPeer, cnt) = session.Value;
                    sessionText = $"平均 {avgRos:F0}ms"
                                  + (avgPeer.HasValue ? $" · 对端 {avgPeer.Value:F0}ms" : "")
                                  + $" · {cnt} 点";
                }
                else if (lastSession != null)
                {
                    sessionText = $"上局 {lastSession.Duration.TotalSeconds:F0}s · 平均 {lastSession.AvgRos:F0}ms · 对端 {lastSession.AvgPeer:F0}ms";
                }
                else
                {
                    sessionText = "等待战局…";
                }
                g.DrawString(sessionText, _fontSmall, _brDim, pad, y);
                y += sessionH + (int)(2 * s);

                var chartRect = new Rectangle(pad, (int)y, width - pad * 2, chartH);
                DrawChart(g, chartRect, s, window);
                y += chartH + (int)(6 * s);

                // ---- 区域 ----
                if (peerRows.Count > 0 && !string.IsNullOrEmpty(regionText))
                {
                    g.DrawString(regionText, _fontSmall, new SolidBrush(regionColor), pad, y);
                    y += regionH;
                }

                // ---- 战局服务器（流量最大的连接）----
                if (!string.IsNullOrEmpty(serverLine))
                {
                    Color sc = ColGreen;
                    if (_srvMs.HasValue)
                    {
                        if (_srvMs.Value > 150) sc = ColRed;
                        else if (_srvMs.Value > 80) sc = ColYellow;
                    }
                    g.DrawString(TruncateToWidth(g, serverLine, _fontSmall, width - pad * 2), _fontSmall, new SolidBrush(sc), pad, y + (int)(2 * s));
                    y += peerLineH;
                }

                // ---- 对端（全部）----
                foreach (var row in peerRows)
                {
                    g.DrawString(row.label, _fontSmall, _brText, pad, y + (int)(2 * s));
                    var ipSize = g.MeasureString(row.label, _fontSmall);

                    var vSize = g.MeasureString(row.value, _fontSmall);
                    float vx = width - pad - vSize.Width;
                    g.DrawString(row.value, _fontSmall, new SolidBrush(row.color), vx, y + (int)(2 * s));

                    if (!string.IsNullOrEmpty(row.geo))
                    {
                        float gx = pad + ipSize.Width + (int)(6 * s);
                        float gw = vx - gx - (int)(6 * s);
                        if (gw > 40)
                        {
                            string geo = TruncateToWidth(g, row.geo, _fontSmall, gw);
                            g.DrawString(geo, _fontSmall, _brDim, gx, y + (int)(2 * s));
                        }
                    }
                    y += peerLineH;
                }

                if (!string.IsNullOrEmpty(extraPeersText))
                {
                    g.DrawString(extraPeersText, _fontSmall, _brDim, pad, y + (int)(2 * s));
                    y += peerLineH;
                }
                if (peerRows.Count > 0) y += (int)(2 * s);

                // ---- 加速器出口 ----
                if (!string.IsNullOrEmpty(accelLine1))
                {
                    g.DrawString(accelLine1, _fontSmall, new SolidBrush(accelColor), pad, y);
                    y += lineH;
                }
                if (!string.IsNullOrEmpty(accelLine2))
                {
                    g.DrawString(accelLine2, _fontSmall, _brDim, pad, y);
                    y += lineH;
                }

                foreach (var line in hopLines)
                {
                    g.DrawString(line, _fontSmall, _brDim, pad, y);
                    y += lineH;
                }
                if (hopLines.Count > 0) y += (int)(2 * s);

                string net = string.IsNullOrEmpty(LocalNetwork.PrimaryIPv4)
                    ? "跟随系统网络"
                    : $"{LocalNetwork.PrimaryIPv4}"
                      + (LocalNetwork.TunnelDetected ? " · VPN/TUN" : "")
                      + (_uuRunning ? " · UU运行中" : "");
                string hkT = _cfg.HotkeyToggle ?? "Ctrl+Shift+F9";
                string hkP = _cfg.HotkeyPause ?? "Ctrl+Shift+F10";
                string footer = $"更新 {DateTime.Now:HH:mm:ss} · 网络 {net}   {hkT} 隐藏 · {hkP} 暂停";
                if (g.MeasureString(footer, _fontSmall).Width > width - pad * 2)
                    footer = $"更新 {DateTime.Now:HH:mm:ss}   {hkT} / {hkP}";
                if (g.MeasureString(footer, _fontSmall).Width > width - pad * 2)
                    footer = $"{hkT} 隐藏 · {hkP} 暂停";
                g.DrawString(footer, _fontSmall, new SolidBrush(Color.FromArgb(120, 160, 166, 175)), pad, height - pad - footerH + (int)(2 * s));
            }

            var screen = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
            if (_posX == int.MinValue)
            {
                _posX = _cfg.WindowX < 0 ? screen.Right - width - (int)(16 * s) : _cfg.WindowX;
                _posY = _cfg.WindowY;
            }

            // 分辨率/全屏切换后把面板夹回屏幕内，避免跑到屏幕外
            _posX = Math.Max(screen.Left, Math.Min(_posX, screen.Right - width));
            _posY = Math.Max(screen.Top, Math.Min(_posY, screen.Bottom - height));

            _lastX = _posX;
            _lastY = _posY;
            Blit(bmp, _posX, _posY);
        }
        catch (Exception ex)
        {
            if ((DateTime.Now - _lastRenderError).TotalSeconds > 30)
            {
                _lastRenderError = DateTime.Now;
                Program.Log("render error: " + ex.GetType().Name + " " + ex.Message);
            }
        }
    }

    private List<string> BuildHopLines(List<HopInfo> hops, int width, int pad)
    {
        var hopLines = new List<string>();
        if (hops.Count == 0) return hopLines;

        var tokens = new List<string>();
        foreach (var h in hops)
        {
            string v = h.Ms.HasValue ? $"{h.Ms.Value:F0}ms" : "*";
            tokens.Add($"{h.Ttl}·{v}");
        }

        string cur = "逐跳 ";
        using var measureBmp = new Bitmap(1, 1);
        using var mg = Graphics.FromImage(measureBmp);
        foreach (var tok in tokens)
        {
            string candidate = cur.EndsWith(" ") ? cur + tok : cur + "  " + tok;
            if (mg.MeasureString(candidate, _fontSmall).Width > width - pad * 2)
            {
                if (!string.IsNullOrWhiteSpace(cur)) hopLines.Add(cur.TrimEnd());
                cur = "     " + tok;
                if (hopLines.Count >= 1) break;
            }
            else
            {
                cur = candidate;
            }
        }
        if (hopLines.Count < 2 && !string.IsNullOrWhiteSpace(cur)) hopLines.Add(cur.TrimEnd());
        return hopLines;
    }

    private void DrawChart(Graphics g, Rectangle rect, float s, List<SampleRow> window)
    {
        if (rect.Width <= 10 || rect.Height <= 10) return;

        using (var back = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
            g.FillRectangle(back, rect);

        var values = window.Where(r => r.Ros.HasValue || r.Peer.HasValue).ToList();
        if (values.Count < 2)
        {
            using var empty = new SolidBrush(Color.FromArgb(110, 150, 155, 165));
            g.DrawString("采样中…", _fontSmall, empty, rect.Left + 6 * s, rect.Top + 6 * s);
            return;
        }

        double min = double.MaxValue, max = double.MinValue;
        foreach (var r in values)
        {
            if (r.Ros.HasValue) { min = Math.Min(min, r.Ros.Value); max = Math.Max(max, r.Ros.Value); }
            if (r.Peer.HasValue) { min = Math.Min(min, r.Peer.Value); max = Math.Max(max, r.Peer.Value); }
        }
        if (max - min < 4) max = min + 4;

        const double margin = 0.15;
        double lo = min - (max - min) * margin;
        double hi = max + (max - min) * margin;
        if (hi - lo < 5) hi = lo + 5;

        int n = values.Count;
        float step = (float)(rect.Width - 1) / Math.Max(1, n - 1);
        float X(int i) => rect.Right - (n - 1 - i) * step;
        float Y(double v) => rect.Bottom - (float)((v - lo) / (hi - lo)) * (rect.Height - 1);

        // 网格
        using (var grid = new Pen(Color.FromArgb(30, 255, 255, 255), 1f))
        {
            for (int i = 1; i <= 3; i++)
            {
                int gy = rect.Top + rect.Height * i / 4;
                g.DrawLine(grid, rect.Left, gy, rect.Right, gy);
            }
        }

        // 卡顿标记
        using (var spikePen = new Pen(Color.FromArgb(120, 255, 80, 80), 1f))
        {
            for (int i = 0; i < n; i++)
            {
                if (!values[i].Spike) continue;
                float x = X(i);
                g.DrawLine(spikePen, x, rect.Top, x, rect.Bottom);
            }
        }

        DrawSeries(g, values, r => r.Ros, X, Y, ColRosLine, s);
        DrawSeries(g, values, r => r.Peer, X, Y, ColPeerLine, s);

        // 图例
        using (var legendFont = new Font("Microsoft YaHei UI", 7.5f * s, FontStyle.Regular, GraphicsUnit.Point))
        using (var rosBrush = new SolidBrush(ColRosLine))
        using (var peerBrush = new SolidBrush(ColPeerLine))
        using (var txt = new SolidBrush(Color.FromArgb(170, 210, 214, 220)))
        {
            g.FillRectangle(rosBrush, rect.Left + 4 * s, rect.Top + 4 * s, 8 * s, 3 * s);
            g.DrawString("ROS", legendFont, txt, rect.Left + 15 * s, rect.Top + 1 * s);
            g.FillRectangle(peerBrush, rect.Left + 52 * s, rect.Top + 4 * s, 8 * s, 3 * s);
            g.DrawString("对端", legendFont, txt, rect.Left + 63 * s, rect.Top + 1 * s);

            string label = $"{min:F0}~{max:F0}ms";
            var size = g.MeasureString(label, legendFont);
            g.DrawString(label, legendFont, txt, rect.Right - size.Width - 4 * s, rect.Top + 2 * s);
        }
    }

    private void DrawSeries(Graphics g, List<SampleRow> values, Func<SampleRow, double?> selector,
        Func<int, float> x, Func<double, float> y, Color color, float s)
    {
        using var pen = new Pen(color, Math.Max(1.1f, 1.1f * s));
        var segment = new List<PointF>();

        for (int i = 0; i < values.Count; i++)
        {
            var v = selector(values[i]);
            if (!v.HasValue)
            {
                if (segment.Count >= 2) g.DrawLines(pen, segment.ToArray());
                segment.Clear();
                continue;
            }
            segment.Add(new PointF(x(i), y(v.Value)));
        }

        if (segment.Count >= 2) g.DrawLines(pen, segment.ToArray());
        else if (segment.Count == 1)
        {
            using var dot = new SolidBrush(color);
            g.FillEllipse(dot, segment[0].X - 1.5f, segment[0].Y - 1.5f, 3f, 3f);
        }
    }

    private void Blit(Bitmap bmp, int x, int y)
    {
        IntPtr screenDc = Native.GetDC(IntPtr.Zero);
        IntPtr memDc = Native.CreateCompatibleDC(screenDc);
        IntPtr hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr oldObj = Native.SelectObject(memDc, hBitmap);

        try
        {
            var size = new Native.SIZE { CX = bmp.Width, CY = bmp.Height };
            var src = new Native.POINT { X = 0, Y = 0 };
            var dst = new Native.POINT { X = x, Y = y };
            var blend = new Native.BLENDFUNCTION
            {
                BlendOp = Native.AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = (byte)Math.Clamp(_cfg.WindowOpacity, 40, 255),
                AlphaFormat = Native.AC_SRC_ALPHA,
            };
            Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);
        }
        finally
        {
            Native.SelectObject(memDc, oldObj);
            Native.DeleteObject(hBitmap);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    private static string TruncateToWidth(Graphics g, string text, Font font, float maxWidth)
    {
        if (g.MeasureString(text, font).Width <= maxWidth) return text;
        for (int n = text.Length - 1; n > 0; n--)
        {
            var candidate = text.Substring(0, n) + "…";
            if (g.MeasureString(candidate, font).Width <= maxWidth) return candidate;
        }
        return "…";
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        if (radius <= 0) { path.AddRectangle(bounds); return path; }

        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        try
        {
            if (_perfPanel != null && !_perfPanel.IsDisposed)
            {
                if (Visible && _cfg.EnablePerfPanel) _perfPanel.Show();
                else _perfPanel.Hide();
            }
        }
        catch { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        for (int id = HK_TOGGLE; id <= HK_PERF; id++) Native.UnregisterHotKey(Handle, id);
        _uiTimer?.Stop();
        _gameTimer?.Stop();
        if (_tray != null) { _tray.Visible = false; _tray.Dispose(); }
        try { _perfPanel?.Close(); } catch { }
        try { _uu?.Dispose(); } catch { }
        _buffer?.Dispose();
        _brText?.Dispose(); _brDim?.Dispose(); _brGreen?.Dispose(); _brYellow?.Dispose(); _brRed?.Dispose(); _brGray?.Dispose();
        _fontTitle?.Dispose(); _fontRow?.Dispose(); _fontSmall?.Dispose(); _fontStatus?.Dispose();

        base.OnFormClosing(e);
    }
}
