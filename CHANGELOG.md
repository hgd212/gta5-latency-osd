# 更新说明

本项目所有重要改动都会记录在这里。版本号跟随 `GtaLatencyOsd.csproj` 的 `<Version>`。

---

## v1.9 — 2026-12-11

**许可与合规**

- 许可证改为 **PolyForm Noncommercial License 1.0.0**（禁止商业用途）
- 所有 `.cs` 源文件、`.csproj`、`build.cmd` 顶部加入许可声明
- 明确「无需授权可搬运代码，但必须注明来源、禁止商用」
- README 移除介绍截图，仓库不再包含 `screenshot.png`

**界面**

- 修复面板底部快捷键显示错误：之前把 `Ctrl+Shift` 剥掉只显示 `F9 / F10`，容易误以为单键可用；现在显示完整组合键，过窄时自动缩写但不丢修饰键

---

## v1.8 — 2026-12-10

**性能监测**

- 新增左侧「性能监测」面板：FPS、CPU 负载/频率/温度、GPU 负载/温度/频率/功耗/显存、内存、网络
- FPS 数据源改为 **官方 PresentMon Console**（`winget install Intel.PresentMon.Console`）
  - 修复旧版 NVIDIA 自带 PresentMon 静默退出（exit 1、无输出）导致 FPS 永远读不到的问题
  - 失败时自动写 `presentmon-diag.txt`，并显示失败原因
- 不加载任何内核驱动（不碰 WinRing0），避免与 BattlEye 冲突

**交互**

- 托盘新增「移动延迟面板位置（拖动）」「移动性能面板位置（拖动）」，拖完自动保存到 `config.json`

---

## v1.7 — 2026-12-09

**EVE Online 欧服**

- 新增延迟目标 `→ EVE 欧服 (TQ)`（`tranquility.servers.eveonline.com:26000`，ICMP 优先、TCP 回退）
- 新增 `→ EVE 登录 API`（`login.eveonline.com:443`）
- 进程识别加入 `eve-online` / `exefile` / `evelauncher`

---

## v1.6 — 2026-12-07

**稳定性**

- 修复切换输入法/输入语言时 `CultureNotFoundException` 导致线程崩溃（关闭 InvariantGlobalization）
- 拦截 `WM_ERASEBKGND`、空实现 `OnPaintBackground`，消除窗口尺寸变化时的黑闪

---

## v1.5 — 2026-12-07

**闪烁与 FPS**

- 移除每 2 秒强制置顶的定时器（与其它置顶窗口抢 z-order 会造成闪烁）
- FPS 不可用时在面板直接显示原因（如「FPS 需要管理员权限」）

---

## v1.4 — 2026-12-07

**性能面板（第一版）**

- 与延迟面板合二为一：FPS / CPU / GPU / 内存 / 网络 + 双曲线
- CPU 温度走 WMI `MSAcpi_ThermalZoneTemperature`，GPU 走 NVML

---

## v1.3 — 2026-12-07

**数据准确性**

- 协议选择改为「粘滞」：ICMP > UDP > TLS > TCP，选中后只要成功率 ≥40% 就不切换
- 换协议时清空统计窗口，避免 2ms 的 TCP 与 500ms 的 TLS 混在一起产生假抖动
- TLS 按完整握手 ≈2 RTT 处理，显示值除以 2；超过 1.5s 视为超时丢弃

---

## v1.2 — 2026-12-07

**Cheat Engine 冲突**

- 默认热键从 `Ctrl+Alt+O/P` 改为 `Ctrl+Shift+F9/F10`，方向键改为 `Ctrl+Shift+方向键`
- 新增 `KeepTopmost`：被置顶窗口压下去时自动重新置顶

---

## v1.1 — 2026-12-06

**加速器与区域**

- 支持 UU / 迅游：显示加速器出口 IP、入口 RTT
- 区域识别改为按抓包权重投票，云 ISP 降权，显示百分比与「混合」标签
- 对端列表显示全部战局对端 IP（含中继）
- 四种协议（ICMP/TCP/UDP/TLS）同时探测，每个目标自动挑最准的一路
- 处理 `XYProtectService` 等误报为加速器的情况
- 战局进度 / 卡云检测、CSV 导出与尖峰标记

---

## v1.0 — 2026-12-05

**首个版本**

- GTA5 线上全链路延迟悬浮窗（Layered Window、置顶、鼠标穿透）
- 本机网关 / DNS / Rockstar ROS / CDN / Social Club 目标
- 延迟曲线、抖动、丢包、战局对端 RTT
- GeoIP 归属地（ip2region）
- 不注入游戏、不读写内存，兼容 BattlEye
