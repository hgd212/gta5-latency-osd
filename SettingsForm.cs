using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GtaLatencyOsd;

/// <summary>深色现代风格设置窗口：左侧导航 + 卡片分组 + 自绘开关。</summary>
public sealed class SettingsForm : Form
{
    private static readonly Color Bg = Color.FromArgb(14, 19, 26);
    private static readonly Color Card = Color.FromArgb(21, 28, 38);
    private static readonly Color CardBorder = Color.FromArgb(34, 48, 68);
    private static readonly Color TextCol = Color.FromArgb(230, 237, 246);
    private static readonly Color Dim = Color.FromArgb(143, 160, 181);
    private static readonly Color Accent = Color.FromArgb(76, 141, 255);

    private readonly AppConfig _cfg;

    private readonly Panel[] _pages = new Panel[4];
    private readonly Button[] _nav = new Button[4];
    private int _page;

    private ToggleSwitch _tgStartWithGame, _tgHideMissing, _tgAutostart, _tgUu, _tgPerfPanel, _tgTopmost, _tgCheckUpdate;
    private TrackBar _tbScale, _tbOpacity, _tbWindowOpacity;
    private Label _lbScale, _lbOpacity, _lbWindowOpacity;
    private ComboBox _cbChannel;
    private TextBox _txtRockstarId;
    private TextBox _txtToggle, _txtPause, _txtPerf;

    public SettingsForm(AppConfig cfg)
    {
        _cfg = cfg;

        Text = "GTA5 延迟悬浮窗 - 设置";
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        ForeColor = TextCol;
        Font = new Font("Microsoft YaHei UI", 9.2f);
        ClientSize = new Size(860, 580);
        DoubleBuffered = true;

        BuildHeader();
        BuildNav();
        BuildPages();
        BuildFooter();
        SetPage(0);
    }

    // ---------------- 框架 ----------------

    private void BuildHeader()
    {
        var title = new Label
        {
            Text = "设置",
            Font = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold),
            ForeColor = TextCol,
            AutoSize = true,
            Location = new Point(24, 18),
        };
        Controls.Add(title);

        var sub = new Label
        {
            Text = "GtaLatencyOsd · 延迟与性能悬浮窗",
            Font = new Font("Microsoft YaHei UI", 9f),
            ForeColor = Dim,
            AutoSize = true,
            Location = new Point(26, 52),
        };
        Controls.Add(sub);
    }

    private void BuildNav()
    {
        string[] names = { "常规", "热键", "面板与数据", "关于" };
        for (int i = 0; i < names.Length; i++)
        {
            int idx = i;
            var b = new Button
            {
                Text = names[i],
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(18, 0, 0, 0),
                Font = new Font("Microsoft YaHei UI", 10f),
                ForeColor = Dim,
                BackColor = Bg,
                Location = new Point(16, 92 + i * 44),
                Size = new Size(150, 38),
                Cursor = Cursors.Hand,
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(24, 33, 46);
            b.Click += (_, __) => SetPage(idx);
            Controls.Add(b);
            _nav[i] = b;
        }
    }

    private void BuildFooter()
    {
        var cancel = new Button
        {
            Text = "取消",
            FlatStyle = FlatStyle.Flat,
            ForeColor = Dim,
            BackColor = Card,
            Size = new Size(92, 36),
            Location = new Point(ClientSize.Width - 24 - 92 - 12 - 120, ClientSize.Height - 56),
            Cursor = Cursors.Hand,
        };
        cancel.FlatAppearance.BorderColor = CardBorder;
        cancel.Click += (_, __) => { DialogResult = DialogResult.Cancel; Close(); };
        Controls.Add(cancel);

        var save = new Button
        {
            Text = "保存",
            FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White,
            BackColor = Accent,
            Size = new Size(120, 36),
            Location = new Point(ClientSize.Width - 24 - 120, ClientSize.Height - 56),
            Cursor = Cursors.Hand,
        };
        save.FlatAppearance.BorderSize = 0;
        save.Click += (_, __) => SaveAndClose();
        Controls.Add(save);
    }

    private void SetPage(int index)
    {
        _page = index;
        for (int i = 0; i < _pages.Length; i++)
        {
            if (_pages[i] != null) _pages[i].Visible = i == index;
            if (_nav[i] == null) continue;
            _nav[i].ForeColor = i == index ? TextCol : Dim;
            _nav[i].BackColor = i == index ? Card : Bg;
        }
    }

    private Panel NewPage(int index)
    {
        var p = new Panel
        {
            Location = new Point(184, 84),
            Size = new Size(ClientSize.Width - 184 - 20, ClientSize.Height - 84 - 72),
            BackColor = Bg,
            AutoScroll = true,
            Visible = false,
        };
        Controls.Add(p);
        _pages[index] = p;
        return p;
    }

    private static CardPanel NewCard(Panel page, int y, int height)
    {
        var card = new CardPanel
        {
            Location = new Point(4, y),
            Size = new Size(page.Width - 28, height),
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
        };
        page.Controls.Add(card);
        return card;
    }

    private Label Label(string text, Point p, Color? color = null, Font font = null)
    {
        var l = new Label
        {
            Text = text,
            ForeColor = color ?? TextCol,
            AutoSize = true,
            Location = p,
            Font = font ?? Font,
            BackColor = Color.Transparent,
        };
        return l;
    }

    // ---------------- 页面 ----------------

    private void BuildPages()
    {
        BuildGeneralPage();
        BuildHotkeyPage();
        BuildPanelPage();
        BuildAboutPage();
    }

    private void BuildGeneralPage()
    {
        var page = NewPage(0);

        var c1 = NewCard(page, 4, 250);
        c1.Controls.Add(Label("启动与显示", new Point(20, 16), TextCol, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold)));

        _tgStartWithGame = new ToggleSwitch { Location = new Point(20, 58), Checked = _cfg.StartWithGame };
        c1.Controls.Add(_tgStartWithGame);
        c1.Controls.Add(Label("随游戏启动", new Point(76, 54)));
        c1.Controls.Add(Label("GTA5 启动后自动显示并抓包，退出后自动隐藏", new Point(76, 76), Dim, new Font("Microsoft YaHei UI", 8.5f)));

        _tgHideMissing = new ToggleSwitch { Location = new Point(20, 108), Checked = _cfg.HideWhenGameMissing };
        c1.Controls.Add(_tgHideMissing);
        c1.Controls.Add(Label("只在游戏运行时显示", new Point(76, 104)));
        c1.Controls.Add(Label("没检测到 GTA5 进程时隐藏悬浮窗（后台仍可热键唤出）", new Point(76, 126), Dim, new Font("Microsoft YaHei UI", 8.5f)));

        _tgAutostart = new ToggleSwitch { Location = new Point(20, 158), Checked = SafeAutostartEnabled() };
        c1.Controls.Add(_tgAutostart);
        c1.Controls.Add(Label("开机自启", new Point(76, 154)));
        c1.Controls.Add(Label("登录后自动以计划任务方式启动（需要管理员）", new Point(76, 176), Dim, new Font("Microsoft YaHei UI", 8.5f)));

        var c2 = NewCard(page, 230, 248);
        c2.Controls.Add(Label("外观", new Point(20, 16), TextCol, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold)));

        c2.Controls.Add(Label("面板缩放", new Point(20, 56), Dim));
        _tbScale = new TrackBar
        {
            Minimum = 60, Maximum = 200, TickFrequency = 20,
            Value = (int)Math.Round(_cfg.Scale * 100),
            Location = new Point(96, 46), Size = new Size(330, 40),
            BackColor = Card,
        };
        _lbScale = Label($"{_tbScale.Value}%", new Point(440, 56));
        _tbScale.ValueChanged += (_, __) => _lbScale.Text = $"{_tbScale.Value}%";
        c2.Controls.Add(_tbScale);
        c2.Controls.Add(_lbScale);

        c2.Controls.Add(Label("背景不透明度", new Point(20, 112), Dim));
        _tbOpacity = new TrackBar
        {
            Minimum = 40, Maximum = 255, TickFrequency = 20,
            Value = Math.Clamp(_cfg.BackgroundOpacity, 40, 255),
            Location = new Point(96, 102), Size = new Size(330, 40),
            BackColor = Card,
        };
        _lbOpacity = Label($"{_tbOpacity.Value}", new Point(440, 112));
        _tbOpacity.ValueChanged += (_, __) => _lbOpacity.Text = $"{_tbOpacity.Value}";
        c2.Controls.Add(_tbOpacity);
        c2.Controls.Add(_lbOpacity);

        c2.Controls.Add(Label("整体透明度", new Point(20, 168), Dim));
        _tbWindowOpacity = new TrackBar
        {
            Minimum = 40, Maximum = 255, TickFrequency = 20,
            Value = Math.Clamp(_cfg.WindowOpacity, 40, 255),
            Location = new Point(96, 158), Size = new Size(330, 40),
            BackColor = Card,
        };
        _lbWindowOpacity = Label($"{Math.Round(_tbWindowOpacity.Value / 255f * 100)}%", new Point(440, 168));
        _tbWindowOpacity.ValueChanged += (_, __) => _lbWindowOpacity.Text = $"{Math.Round(_tbWindowOpacity.Value / 255f * 100)}%";
        c2.Controls.Add(_tbWindowOpacity);
        c2.Controls.Add(_lbWindowOpacity);
        c2.Controls.Add(Label("同时作用于文字与背景；调低后几乎不影响点击穿透", new Point(20, 206), Dim, new Font("Microsoft YaHei UI", 8.3f)));

        var cup = NewCard(page, 494, 132);
        cup.Controls.Add(Label("更新", new Point(20, 16), TextCol, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold)));
        cup.Controls.Add(Label("更新通道", new Point(20, 56), Dim));
        _cbChannel = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(96, 52),
            Width = 160,
            BackColor = Color.FromArgb(13, 19, 27),
            ForeColor = TextCol,
            FlatStyle = FlatStyle.Flat,
        };
        _cbChannel.Items.Add("稳定版（stable）");
        _cbChannel.Items.Add("测试版（beta）");
        _cbChannel.SelectedIndex = string.Equals(_cfg.UpdateChannel, "beta", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        cup.Controls.Add(_cbChannel);

        _tgCheckUpdate = new ToggleSwitch { Location = new Point(20, 92), Checked = _cfg.CheckUpdateOnStart };
        cup.Controls.Add(_tgCheckUpdate);
        cup.Controls.Add(Label("启动时检查更新（每 24 小时最多一次）", new Point(76, 88)));

        var c3 = NewCard(page, 642, 92);
        _tgUu = new ToggleSwitch { Location = new Point(20, 26), Checked = _cfg.EnableUuLatency };
        c3.Controls.Add(_tgUu);
        c3.Controls.Add(Label("读取加速器延迟（UU/迅游/奇游/雷神…）", new Point(76, 22)));
        c3.Controls.Add(Label("识别加速度进程 + 入口 RTT，UU 额外 OCR 隧道值（可关闭以降低 CPU）", new Point(76, 46), Dim, new Font("Microsoft YaHei UI", 8.5f)));
    }

    private void BuildHotkeyPage()
    {
        var page = NewPage(1);

        var c1 = NewCard(page, 4, 214);
        c1.Controls.Add(Label("热键", new Point(20, 16), TextCol, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold)));

        c1.Controls.Add(Label("显示 / 隐藏", new Point(20, 60), Dim));
        _txtToggle = DarkTextBox(_cfg.HotkeyToggle, new Point(140, 54), 220);
        c1.Controls.Add(_txtToggle);

        c1.Controls.Add(Label("暂停 / 继续", new Point(20, 106), Dim));
        _txtPause = DarkTextBox(_cfg.HotkeyPause, new Point(140, 100), 220);
        c1.Controls.Add(_txtPause);

        c1.Controls.Add(Label("性能面板开关", new Point(20, 146), Dim));
        _txtPerf = DarkTextBox(_cfg.HotkeyPerfPanel, new Point(140, 140), 220);
        c1.Controls.Add(_txtPerf);

        c1.Controls.Add(Label("格式示例：Ctrl+Shift+F9、Ctrl+Alt+O、Ctrl+Shift+Left", new Point(20, 184), Dim, new Font("Microsoft YaHei UI", 8.3f)));

        var c2 = NewCard(page, 234, 140);
        c2.Controls.Add(Label("面板", new Point(20, 16), TextCol, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold)));

        _tgPerfPanel = new ToggleSwitch { Location = new Point(20, 56), Checked = _cfg.EnablePerfPanel };
        c2.Controls.Add(_tgPerfPanel);
        c2.Controls.Add(Label("显示性能监测面板", new Point(76, 52)));
        c2.Controls.Add(Label("FPS / CPU / GPU / 内存 / 网络（需要管理员才能读 FPS）", new Point(76, 74), Dim, new Font("Microsoft YaHei UI", 8.5f)));

        _tgTopmost = new ToggleSwitch { Location = new Point(20, 100), Checked = _cfg.KeepTopmost };
        c2.Controls.Add(_tgTopmost);
        c2.Controls.Add(Label("保持置顶", new Point(76, 96)));
        c2.Controls.Add(Label("被 Cheat Engine 等置顶窗口盖住时自动重新置顶", new Point(76, 118), Dim, new Font("Microsoft YaHei UI", 8.5f)));
    }

    private void BuildPanelPage()
    {
        var page = NewPage(2);

        var c1 = NewCard(page, 4, 190);
        c1.Controls.Add(Label("面板位置", new Point(20, 16), TextCol, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold)));
        c1.Controls.Add(Label("拖动只对当前会话生效；这里可以把位置重置回默认。", new Point(20, 50), Dim, new Font("Microsoft YaHei UI", 8.5f)));

        var btn1 = SmallButton("延迟面板 → 右上角", new Point(20, 84));
        btn1.Click += (_, __) => { _cfg.WindowX = -1; _cfg.WindowY = 24; };
        c1.Controls.Add(btn1);
        c1.Controls.Add(Label($"当前：X={_cfg.WindowX}  Y={_cfg.WindowY}", new Point(200, 92), Dim, new Font("Microsoft YaHei UI", 8.5f)));

        var btn2 = SmallButton("性能面板 → 左上角", new Point(20, 130));
        btn2.Click += (_, __) => { _cfg.PerfPanelX = -1; _cfg.PerfPanelY = -1; };
        c1.Controls.Add(btn2);
        c1.Controls.Add(Label($"当前：X={_cfg.PerfPanelX}  Y={_cfg.PerfPanelY}", new Point(200, 138), Dim, new Font("Microsoft YaHei UI", 8.5f)));

        var c2 = NewCard(page, 210, 170);
        c2.Controls.Add(Label("数据与文件", new Point(20, 16), TextCol, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold)));

        var b1 = SmallButton("打开配置文件", new Point(20, 54));
        b1.Click += (_, __) => OpenPath(_cfg.SavePath);
        c2.Controls.Add(b1);

        var b2 = SmallButton("打开程序目录", new Point(160, 54));
        b2.Click += (_, __) => OpenPath(AppContext.BaseDirectory);
        c2.Controls.Add(b2);

        var b3 = SmallButton("打开日志", new Point(300, 54));
        b3.Click += (_, __) => OpenPath(Path.Combine(AppContext.BaseDirectory, "startup.log"));
        c2.Controls.Add(b3);

        c2.Controls.Add(Label("CSV 导出目录：程序目录下 exports\\", new Point(20, 110), Dim, new Font("Microsoft YaHei UI", 8.5f)));

        var c3 = NewCard(page, 396, 92);
        c3.Controls.Add(Label("采样", new Point(20, 16), TextCol, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold)));
        c3.Controls.Add(Label($"采样间隔 {_cfg.IntervalMs} ms · 曲线窗口 {_cfg.SampleWindow} 点", new Point(20, 52), Dim));
    }

    private void BuildAboutPage()
    {
        var page = NewPage(3);

        var c1 = NewCard(page, 4, 250);
        c1.Controls.Add(Label("GTA5 线上全链路延迟悬浮窗", new Point(20, 18), TextCol, new Font("Microsoft YaHei UI", 12f, FontStyle.Bold)));
        c1.Controls.Add(Label($"版本 {Application.ProductVersion}", new Point(20, 50), Dim));

        c1.Controls.Add(Label("GitHub", new Point(20, 86), Dim));
        var link = new LinkLabel
        {
            Text = "github.com/hgd212/gta5-latency-osd",
            AutoSize = true,
            Location = new Point(96, 86),
            LinkColor = Accent,
            ActiveLinkColor = Accent,
            BackColor = Color.Transparent,
        };
        link.LinkClicked += (_, __) => OpenUrl("https://github.com/hgd212/gta5-latency-osd");
        c1.Controls.Add(link);

        c1.Controls.Add(Label("联系邮箱", new Point(20, 118), Dim));
        c1.Controls.Add(Label("xgnxhjg38@gmail.com", new Point(96, 118)));

        c1.Controls.Add(Label("R* ID（留空自动识别）", new Point(20, 150), Dim));
        _txtRockstarId = DarkTextBox(_cfg.RockstarIdOverride ?? "", new Point(160, 146), 220);
        c1.Controls.Add(_txtRockstarId);

        c1.Controls.Add(Label("说明", new Point(20, 156), Dim));
        c1.Controls.Add(Label("纯外部悬浮窗，不注入游戏、不读写内存，兼容 BattlEye。", new Point(96, 156), Dim, new Font("Microsoft YaHei UI", 8.5f)));

        var c2 = NewCard(page, 230, 120);
        c2.Controls.Add(Label("快捷操作", new Point(20, 16), TextCol, new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold)));
        var b = SmallButton("打开配置文件夹", new Point(20, 54));
        b.Click += (_, __) => OpenPath(AppContext.BaseDirectory);
        c2.Controls.Add(b);
        var b2 = SmallButton("复制联系方式", new Point(170, 54));
        b2.Click += (_, __) => { try { Clipboard.SetText("xgnxhjg38@gmail.com"); } catch { } };
        c2.Controls.Add(b2);
    }

    // ---------------- 控件工厂 ----------------

    private TextBox DarkTextBox(string text, Point p, int width) => new()
    {
        Text = text,
        Location = p,
        Width = width,
        BackColor = Color.FromArgb(13, 19, 27),
        ForeColor = TextCol,
        BorderStyle = BorderStyle.FixedSingle,
        Font = new Font("Consolas", 9.5f),
    };

    private Button SmallButton(string text, Point p)
    {
        var b = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            ForeColor = TextCol,
            BackColor = Color.FromArgb(26, 35, 48),
            Location = p,
            Size = new Size(150, 32),
            Cursor = Cursors.Hand,
        };
        b.FlatAppearance.BorderColor = CardBorder;
        return b;
    }

    private static bool SafeAutostartEnabled()
    {
        try { return AutostartManager.IsEnabled(); } catch { return false; }
    }

    private static void OpenPath(string path)
    {
        try { System.Diagnostics.Process.Start("explorer.exe", path); } catch { }
    }

    private static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    // ---------------- 保存 ----------------

    private void SaveAndClose()
    {
        _cfg.StartWithGame = _tgStartWithGame.Checked;
        _cfg.HideWhenGameMissing = _tgHideMissing.Checked;
        _cfg.EnablePerfPanel = _tgPerfPanel.Checked;
        _cfg.KeepTopmost = _tgTopmost.Checked;
        _cfg.EnableUuLatency = _tgUu.Checked;
        _cfg.Scale = _tbScale.Value / 100f;
        _cfg.BackgroundOpacity = _tbOpacity.Value;
        _cfg.HotkeyToggle = string.IsNullOrWhiteSpace(_txtToggle.Text) ? "Ctrl+Shift+F9" : _txtToggle.Text.Trim();
        _cfg.HotkeyPause = string.IsNullOrWhiteSpace(_txtPause.Text) ? "Ctrl+Shift+F10" : _txtPause.Text.Trim();
        _cfg.HotkeyPerfPanel = string.IsNullOrWhiteSpace(_txtPerf.Text) ? "Ctrl+Shift+F11" : _txtPerf.Text.Trim();
        _cfg.RockstarIdOverride = (_txtRockstarId.Text ?? "").Trim();
        _cfg.WindowOpacity = _tbWindowOpacity.Value;
        _cfg.UpdateChannel = _cbChannel.SelectedIndex == 1 ? "beta" : "stable";
        _cfg.CheckUpdateOnStart = _tgCheckUpdate.Checked;

        try
        {
            bool want = _tgAutostart.Checked;
            bool has = SafeAutostartEnabled();
            if (want && !has) AutostartManager.Enable();
            else if (!want && has) AutostartManager.Disable();
        }
        catch (Exception ex) { Program.Log("settings autostart: " + ex.Message); }

        _cfg.Save();
        DialogResult = DialogResult.OK;
        Close();
    }

    // ---------------- 自绘控件 ----------------

    private sealed class CardPanel : Panel
    {
        public CardPanel()
        {
            DoubleBuffered = true;
            BackColor = Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using var path = Rounded(r, 10);
            using var fill = new SolidBrush(Card);
            using var pen = new Pen(CardBorder, 1);
            g.FillPath(fill, path);
            g.DrawPath(pen, path);
            base.OnPaint(e);
        }

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            int d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    private sealed class ToggleSwitch : Control
    {
        private bool _checked;

        public ToggleSwitch()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size(44, 24);
            Cursor = Cursors.Hand;
            BackColor = Color.Transparent;
        }

        [System.ComponentModel.Browsable(false)]
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Checked
        {
            get => _checked;
            set { _checked = value; Invalidate(); }
        }

        protected override void OnClick(EventArgs e)
        {
            _checked = !_checked;
            Invalidate();
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int h = Height, w = Width;
            using (var bg = new SolidBrush(_checked ? Accent : Color.FromArgb(48, 60, 78)))
                g.FillPath(bg, Pill(new Rectangle(0, 2, w - 2, h - 4)));
            int knob = h - 8;
            int x = _checked ? w - knob - 5 : 4;
            using var kb = new SolidBrush(Color.White);
            g.FillEllipse(kb, x, 4, knob, knob);
        }

        private static GraphicsPath Pill(Rectangle r)
        {
            var p = new GraphicsPath();
            int d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 90, 180);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 180);
            p.CloseFigure();
            return p;
        }
    }
}
