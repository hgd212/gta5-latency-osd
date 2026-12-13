# GTA5 线上全链路延迟悬浮窗（GtaLatencyOsd）— 战局服务器识别 / 真实延迟 / FPS 监控

一个**独立运行、不注入游戏**的 OSD 悬浮窗：在 GTA5 线上画面上实时显示本机到 Rockstar 各段节点的延迟、抖动、丢包、延迟曲线，以及战局对端 / 中继 IP 的 RTT。

> 纯外部窗口（Layered Window + 置顶 + 鼠标穿透），不读写游戏内存、不挂钩子、不注入 DLL，BattlEye 不会拦截。

> 在线介绍页：<https://hgd212.github.io/gta5-latency-osd/>

> **关键词**：GTA5 延迟、GTA Online 卡顿/掉线、战局服务器 IP、真实 Ping、丢包/抖动检测、FPS 悬浮窗、UU/迅游加速器延迟、免安装绿色版、Windows 性能监控
## 战局服务器与真实延时

面板在「战局区域」下方新增一行：

```
服务器 45.202.223.42:6672 · 中国 香港 · 真实 212ms (ICMP)
```

- **识别**：从游戏进程的 UDP 流量里选出流量最大的连接；优先识别 443 / 6672 / 3478 / 27015 等服务端口（Rockstar 中继、Steam 数据中心），否则取流量最大的对端
- **真实延时**：ICMP → UDP（等 ICMP port unreachable，绕过 TCP 代理）→ TCP 握手，三级兜底并标注实际协议
- 每 3 秒重测一次；对端列表里仍会逐个显示玩家 IP

## 更新通道

程序内置更新检查（托盘 → **检查更新…**，或启动时每 24 小时自动一次）：

- **stable（稳定版）**：只提示正式 Release
- **beta（测试版）**：正式版 + 预发布版

发现新版本会弹窗显示版本号和更新说明，点「是」打开 GitHub Releases 下载页；不会静默替换 exe。

设置 → 常规 → 更新：可切换通道、开关「启动时检查更新」。

## 一键便携版

`GTA5延迟悬浮窗-便携版.exe`（单文件，约 95MB）：

- 双击即用，**不安装**、不写注册表、不建快捷方式
- 首次运行把程序解压到 `%LOCALAPPDATA%\GtaLatencyOsd\app-<版本>`，之后直接启动
- 会请求管理员权限（抓包 / FPS 需要）

## 战局进度与卡云识别

面板的「战局进度」是按网络状态推断的，不是读游戏内存：

| 阶段 | 判定 | 显示 |
|---|---|---|
| 连接中 | 有游戏进程、抓到 0 个对端 | `等待进入战局 · 00:05` |
| 同步中 | 出现对端，但流量/连接数还不稳定 | `同步战局中 · 00:12 · 对端 2 · 6 KB/s` |
| 战局中 | 对端 ≥1 且（流量 ≥8 KB/s 或对端 ≥3）连续 3 秒 | `战局中 · 00:08 · 对端 3 · 36 KB/s · 进局 3s` |
| 结算中 | 对端消失 | `结算 / 退出中` |

卡云提醒有两种：

- **疑似卡云**：连接中超过 120 秒（可配 `StuckCloudWarningSeconds`）仍没有对端
- **同步卡住**：已有对端但 60 秒内流量一直低于 8 KB/s（可配 `SyncStuckSeconds`）

触发后托盘会弹提醒。进局耗时（`进局 3s`）会显示 2 分钟，方便判断是不是卡匹配。

## R* ID 与战局主机延时

面板在「战局区域」下方会显示：

```
R* ID dfh6634532 · 主机 45.202.223.42:6672 · 中国 香港 · 真实 212ms (ICMP)
```

- **R* ID 兼容**：
  - 自动扫描 `Documents` / `%LOCALAPPDATA%` / `%PROGRAMDATA%` 下的 `Rockstar Games` 日志（限深度）
  - 自动识别 UTF-8 / UTF-16 / ANSI 编码
  - 读不到时可在 **设置 → 关于 → R* ID（留空自动识别）** 手动填写
  - 从本地 Rockstar / Social Club 日志读取当前登录的 Social Club 昵称
  - `Documents\Rockstar Games\Social Club\socialclub_launcher.log`
  - 只读文本日志，不注入游戏、不读游戏内存，每 30 秒或日志变化时刷新
- **战局主机**：抓包中流量最大的对端（通常就是战局主机 / Rockstar 中继）
- **真实延时**：ICMP → UDP → TCP 三级探测，标注实际协议；明显 <5ms 的 TCP 视为本地代理假值丢弃
## 加速器兼容

自动识别以下加速器进程，并结合 TUN 虚拟网卡 / 加速器流量确认“是否正在加速”：

| 厂商 | 进程关键词 |
|---|---|
| UU | `uu`、`uu_*`、`UUGameBooster` |
| 迅游 | `xunyou`、`XYProtect*` |
| 奇游 | `qiyou`、`QYClient` |
| 雷神 | `leigod`、`leishen` |
| 腾讯 | `TencentQos`、`qqacc` |
| 海豚 | `dolphin`、`haitun` |
| 其他 | `8lag`、`zoogame`、`heybox`、`biubiu`、`funiu`、`linglong`、`jixun`、`paopao` |

- 识别到厂商：按下面规则显示
- 只检测到 TUN/未知加速器：显示 `加速器 · 出口 IP · 入口 xx ms`（读取本机公网 IP + 入口 RTT）
- UU 额外支持 OCR 读取悬浮球隧道延迟

### 节点地区怎么判断

进程级加速时看不到出口 IP，但能判断“用的哪个地区的节点”：

1. **加速器入口服务器 IP 的归属地**（首选，隧道服务器通常就在节点所在地）
2. 加速器本地配置/日志里的节点关键词（香港/HK/日本/JP/美国/US…）
3. 都拿不到 → `节点 未识别`

所以面板会显示：

```
UU · 入口 45.6.7.8 35ms
节点 香港 · 出口 IP 不可见（进程级加速）
```

`117.179.87.0` 这类是**你本机的直连公网 IP**，不是节点出口；显示成“直连 …（出口不可见）”就说明加速器没接管本机 HTTP，但游戏流量仍在加速。

### 出口 IP 的真实性

加速器分两种接管方式，工具按实际情况标注，不硬编一个“出口”：

| 场景 | 面板显示 | 说明 |
|---|---|---|
| **TUN / 全局** 接管 | `UU · 出口 1.2.3.4 · 入口 35ms` | 本机 HTTP 也走隧道，公网 IP 就是真实出口 |
| **进程级**加速 | `UU · 入口 45.6.7.8 35ms` + `进程级加速 · 出口 IP 不可见` | 只有游戏流量走加速器，本机 HTTP 仍是直连，无法观测出口 |
| 未加速 | `公网 1.2.3.4` | 本机宽带公网 IP |
| 疑似未接管 | `出口 1.2.3.4 · 与直连相同，可能未接管` | TUN 在，但公网 IP 与直连一致，提示检查节点 |

公网 IP 会并发问 4 家服务（ipify / ifconfig.me / ipinfo.io / myip.com），不一致时标记「多源不一致」，避免单一服务缓存导致误报。

## 设置界面

托盘右键 → **设置…**（或双击托盘图标）打开深色设置窗口：

- **常规**：随游戏启动、只在游戏运行时显示、开机自启、面板缩放、背景不透明度、**整体透明度**、UU/迅游延迟开关
- **热键**：显示/隐藏、暂停/继续、**性能面板开关（Ctrl+Shift+F11）**、保持置顶
- **面板与数据**：重置两个面板位置、打开配置/程序目录/日志
- **关于**：版本、GitHub、联系邮箱

保存后立即生效（热键会重新注册，无需重启）。

## 更新说明

最近版本（完整历史见 [CHANGELOG.md](CHANGELOG.md)）：

- **v1.9**（2026-12-11）许可改为 PolyForm Noncommercial 1.0.0；修复面板底部快捷键显示
- **v1.8**（2026-12-10）新增性能监测面板；FPS 改用官方 PresentMon Console；面板可拖动定位
- **v1.7**（2026-12-09）新增 EVE 欧服目标（**v1.12 已移除**）

---

## 一、快速开始

1. 双击 `启动 GTA5 延迟悬浮窗.cmd`，弹出 UAC 时点“是”（抓取战局对端需要管理员权限，程序会自动提权重启自己）
2. 悬浮窗出现在屏幕右上角；进游戏（**无边框窗口 / 全屏窗口化**）即可看到
3. 想开机自启：右键托盘图标 → 勾选 **开机自动启动**（写入计划任务，登录时以管理员权限运行，不再弹 UAC）

> 取消 UAC 也照样能跑：只是「战局对端」一栏会显示 `需管理员权限`，其余分段延迟、曲线、逐跳都不受影响。

### 快捷键

| 快捷键 | 功能 |
|---|---|
| `Ctrl + Alt + O` | 显示 / 隐藏悬浮窗 |
| `Ctrl + Alt + P` | 暂停 / 继续采样 |
| `Ctrl + Alt + 方向键` | 微调位置（自动写回配置） |

---

## 二、面板内容

```
GTA5 线上全链路延迟          ● 游戏在线
本机 → 网关                1 ms
→ 阿里 DNS                 8 ms
→ 腾讯 DNS                 9 ms
→ Rockstar ROS           267 ms
→ 云服务 CDN             133 ms
→ Social Club            268 ms
────────────────────────────────
端到端 272ms  抖动 6.1ms  丢包 0.0%
本局 03:12 · 平均 272ms · 对端 77ms · 21 点
[ 延迟曲线：ROS + 对端两条线，红色竖线=卡顿标记 ]
战局区域 亚服 56% · 3 对端（混合）
加速器 迅游 · 出口 23.251.112.79 · 入口 12ms
[欧] Germany Hesse Frankfurt am Main Zenlayer · 隧道 32ms
对端 45.195.17.3:10282     77 ms
[亚] 中国 香港特别行政区
对端 52.139.169.71:61456   —
[亚] 中国 香港特别行政区 微软
逐跳 1·1ms 2·2ms 3·8ms …
更新 15:43:30  Ctrl+Alt+O 隐藏 · Ctrl+Alt+P 暂停
```

| 区块 | 说明 |
|---|---|
| 分段延迟 | 网关（局域网）、阿里/腾讯 DNS（运营商出口）、Rockstar ROS / CDN / Social Club（TCP 443 握手 RTT） |
| 端到端 | 以 Rockstar ROS 为基准的滑动平均 RTT |
| 抖动 / 丢包 | 滑动窗口（默认 30 样本）内的 RTT 标准差与探测失败率 |
| **延迟曲线** | 端到端 RTT 最近 120 个采样点的折线图（`ChartSamples` 可调） |
| **战局对端** | 抓取 GTA5 进程的全部 UDP 会话，**逐行列出所有对端**（IP:端口 + 区域 + 归属地 + RTT）；超过 12 个时显示「还有 N 个」，完整名单看托盘的对端列表窗口 |
| 逐跳 | 每 60 秒对 ROS 做 TTL 追踪，`*` 表示该跳不回 ICMP |

> GTA5 线上战局是 P2P 模型：面板里的“对端”可能是**玩家主机**或 **Rockstar 中继服务器**，取决于战局拓扑。

---

## 三、战局对端抓取（需要管理员）

- 原理：普通接口（`GetExtendedUdpTable`）只能拿到 UDP 本地端口、拿不到对端地址，所以用**原始套接字**（`SIO_RCVALL`）镜像本机流量，按 GTA5 进程占用的 UDP 端口过滤，解析 IP/UDP 头得到对端 `IP:端口`，聚合计包数后再用 ICMP 测 RTT。
- 原始套接字必须管理员权限，所以程序**启动时自动提权**（UAC 点“是”）；取消 UAC 仍会以普通权限运行，对端一栏显示 `需管理员权限`（黄色），其余功能正常
- 对端不响应 ICMP 时显示 `—`（很多家宽公网 IP 屏蔽 ICMP），但 IP 和端口仍然有效，可据此判断对手/中继的大致位置

### 实测示例

```
战局对端 45.195.17.3:10282    77 ms
战局对端 52.139.169.71:61456   —
```

（`61456` 属于 GTA Online 的 P2P 端口段 61455–61458，`10282` 为对端自定义端口）

---

## 四、随游戏启动（计划任务）

托盘右键 → **随游戏启动（登录后常驻）**，勾选/取消即可：

- 勾选时创建计划任务 `GtaLatencyOsd`：`schtasks /create /sc onlogon /rl HIGHEST /delay 0000:15`
  - 登录后延迟 15 秒启动（等网络就绪）
  - **最高权限运行**，所以登录时**不会弹 UAC**
  - 启动后**常驻托盘、不显示悬浮窗**，只有检测到 GTA5 进程时才显示面板并开始抓包；游戏退出自动隐藏并停止抓包（省 CPU）
- 取消时删除该任务
- 也可以在命令行里装/卸（同样会自动提权）：

```bat
GtaLatencyOsd.exe --install-autostart
GtaLatencyOsd.exe --remove-autostart
```

手动检查：

```powershell
schtasks /query /tn GtaLatencyOsd /v /fo list
```

---

## 五、归属地 / 双曲线 / CSV / 战局记录

### 1. 对端归属地（离线）

内置 `app\data\ip2region_v4.xdb`（11 MB，离线，不联网），对端 IP 下方直接显示：

```
对端 45.195.17.3:10282       60 ms
中国 香港特别行政区
对端 52.139.169.71:61456     62 ms
中国 香港特别行政区 微软
```

- 数据格式 `国家|省|市|运营商`，国内中文、国外英文
- 查不到时只显示 IP，不影响其他功能
- 换库：改 `config.json` 的 `GeoIpPath` 指向任意 ip2region xdb

### 2. 双曲线（ROS + 对端）

- 蓝色：Rockstar ROS 端到端 RTT
- 橙色：当前战局主对端的 RTT（对端不回 ICMP 时断线/缺段）
- 红色竖线：**卡顿标记**（本次 RTT > 最近 20 个样本均值 × 1.5 + 30ms 时打标）
- 右上角显示窗口内 `最小~最大`

### 3. CSV 导出

托盘右键 → **导出曲线数据 CSV**，写入 `app\exports\latency_yyyyMMdd_HHmmss.csv`：

```csv
time,ros_ms,peer_ip,peer_ms,spike
2026-12-05 16:09:12,271,45.195.17.3,60,0
2026-12-05 16:09:13,1287,45.195.17.3,61,1
```

战局结束时还会自动追加一行到 `app\exports\sessions.csv`（起止时间、时长、点数、平均/最小/最大 RTT、平均对端 RTT、对端列表）。

### 4. 战局自动记录

- 对端出现 → 开局；对端消失超过 `SessionGapSeconds`（默认 8 秒）→ 结算
- 结算后自动清空对端列表，面板显示 `上局 …`
- 托盘右键 → **战局记录** 可查看最近 8 局
- 战局切换时曲线连续，但“本局”统计从零开始

---

## 六、配置文件 `app\config.json`

```jsonc
{
  "Targets": [
    { "Name": "本机 → 网关",     "Host": "auto",                         "Mode": "icmp", "WarnMs": 5,   "BadMs": 20,  "EveryTicks": 2 },
    { "Name": "→ 阿里 DNS",      "Host": "223.5.5.5",                    "Mode": "icmp", "WarnMs": 40,  "BadMs": 90,  "EveryTicks": 2 },
    { "Name": "→ 腾讯 DNS",      "Host": "119.29.29.29",                 "Mode": "icmp", "WarnMs": 40,  "BadMs": 90,  "EveryTicks": 2 },
    { "Name": "→ Rockstar ROS", "Host": "prod.ros.rockstargames.com",   "Port": 443, "Mode": "tcp", "WarnMs": 150, "BadMs": 260, "EveryTicks": 3 },
    { "Name": "→ 云服务 CDN",    "Host": "prod.cloud.rockstargames.com", "Port": 443, "Mode": "tcp", "WarnMs": 150, "BadMs": 260, "EveryTicks": 5 },
    { "Name": "→ Social Club",  "Host": "socialclub.rockstargames.com", "Port": 443, "Mode": "tcp", "WarnMs": 150, "BadMs": 260, "EveryTicks": 5 }
  ],
  "TraceTarget": "prod.ros.rockstargames.com",
  "TraceIntervalSeconds": 60,
  "IntervalMs": 1000,
  "ProbeTimeoutMs": 1500,
  "SampleWindow": 30,
  "WindowX": -1,
  "WindowY": 24,
  "Scale": 1.0,
  "BackgroundOpacity": 205,
  "EnablePeerCapture": true,
  "ChartSamples": 120,
  "HideWhenGameMissing": false,
  "GameProcesses": [ "GTA5_Enhanced", "GTA5" ]
}
```

| 字段 | 含义 |
|---|---|
| `Targets[].Mode` | `icmp`（ICMP Echo）或 `tcp`（TCP 握手 RTT，更贴近真实业务） |
| `Targets[].EveryTicks` | 每 N 个采样周期探测一次（TCP 目标建议 3~5） |
| `WarnMs` / `BadMs` | 颜色阈值：绿 → 黄 → 红 |
| `EnablePeerCapture` | 是否抓取战局对端（需管理员才生效） |
| `GeoIpPath` | 离线 IP 库路径，空 = `app\data\ip2region_v4.xdb` |
| `SessionGapSeconds` | 对端消失多少秒算战局结束（默认 8） |
| `SampleHistory` | CSV/历史采样上限（秒，默认 3600） |
| `CsvExportDir` | CSV 导出目录，空 = `app\exports` |
| `PreferredRegion` | 偏好区域：`自动` / `亚服` / `欧服` / `美服`；与实测区域不符时黄色提醒 |
| `Targets[].FallbackTcpPort` | ICMP 被拦截时的 TCP 兜底端口（DNS 默认 53，0=不兜底） |

| `EnableStuckAlert` | 卡云提醒开关（默认开） |
| `StuckCloudWarningSeconds` | 多少秒没有战局连接判定“疑似卡云”（默认 120） |
| `SessionTargetMinutes` | 战局进度条的参考时长（默认 30 分钟） |
| `StartWithGame` | 随游戏启动：常驻后台，只在 GTA5 运行时显示并抓包（默认 true） |
| `EnableUuLatency` | 读取 UU 隧道延迟（默认 true） |
| `UuOcrIntervalSeconds` | 读取 UU 界面的间隔秒数（默认 5） |
| `ChartSamples` | 曲线保留点数（20~600，按 1 秒 1 点约等于秒数） |
| `TraceTarget` | 逐跳追踪目标 |
| `HideWhenGameMissing` | 只在检测到 GTA5 时显示 |

---

## 七、常见问题

**Q1：网关/DNS 一直显示「超时」，但 Rockstar 那几行有数值？**
ICMP 被拦截（安全软件/运营商）。TCP 目标不受影响；可把 `icmp` 目标改成 `tcp`，或只保留 TCP 目标。

**Q2：进游戏看不到悬浮窗 / 切全屏后显示异常？**
GTA5 里把显示模式改成「全屏窗口化 / 无边框窗口」。**独占全屏（Exclusive Fullscreen）**下任何外部叠加层都无法显示，这是系统限制，不是工具问题。

新版已处理分辨率切换：监听 `WM_DISPLAYCHANGE`/`WM_DPICHANGED`，切分辨率后自动重新置顶、重绘，并把面板夹回屏幕内（不会跑到屏幕外）；从全屏切回桌面也会自动恢复显示。

**Q3：会不会被 BattlEye 封号？**
不会。普通置顶窗口，不注入、不读写内存、不改游戏文件，与 OBS/Discord 叠加层同类。

**Q4：战局对端一直显示「需管理员权限」？**
托盘右键 → 以管理员身份重启，同意 UAC。

**Q5：对端 RTT 显示 `—`？**
对端公网 IP 屏蔽了 ICMP；IP/端口仍可用于判断位置。也可把对面加进 `Targets` 用 `tcp` 模式（需要开放端口）。

**Q6：悬浮窗挡住鼠标？**
不会，`WS_EX_TRANSPARENT` 鼠标穿透；用 `Ctrl+Alt+方向键` 移动。

**Q7：面板卡顿 / CPU 占用高？**
1) 确认没有旧版本实例在跑（旧版 UU OCR 每 5 秒截大窗口，开销大）
2) 不需要 UU 隧道读数时，把 `EnableUuLatency` 设为 `false`
3) 想更省 CPU：把 `IntervalMs` 调到 2000~3000（采样变慢，仍足够看趋势）
4) UU 读数只截小悬浮球、15 秒一次，且只在悬浮球可见时才 OCR

**Q8：双击快捷方式没反应/不显示？**
如果已有实例在托盘里（随游戏启动模式），再次双击会把已有面板**显示出来**，不会重复启动。
如果 GTA5 没运行，面板默认隐藏——这是正常的「随游戏启动」行为。

**Q9：每次启动都弹 UAC？**
正常现象：抓包需要管理员权限。嫌烦就开「开机自动启动」（计划任务，登录时静默以管理员运行），之后不用再手动启动。

**Q10：怎么关掉自启？**
托盘右键 → 取消勾选「开机自动启动」，或运行 `GtaLatencyOsd.exe --remove-autostart`。

**Q11：自启后没看到悬浮窗？**
计划任务默认延迟 15 秒；另外确认任务存在：`schtasks /query /tn GtaLatencyOsd`。

---

## 八、目录结构

```
gta-latency-osd\
├─ 启动 GTA5 延迟悬浮窗.cmd   ← 双击这个
├─ app\
│  ├─ GtaLatencyOsd.exe       ← 发布版（单文件）
│  ├─ uu-ocr.ps1              ← 读取 UU 界面延迟的 OCR 脚本
│  ├─ config.json             ← 首次运行自动生成
│  └─ startup.log             ← 启动日志
├─ screenshot.png
└─ README.md
```

源码：

| 文件 | 职责 |
|---|---|
| `Program.cs` | 入口、单实例、日志 |
| `OverlayForm.cs` | 悬浮窗渲染（含曲线图）、热键、托盘 |
| `LatencyEngine.cs` | ICMP/TCP 探测、统计、逐跳追踪 |
| `UdpPeerCapture.cs` | 原始套接字抓 UDP 会话、对端 RTT |
| `AutostartManager.cs` | 计划任务方式的开机自启（创建/删除/查询） |
| `AppConfig.cs` | 配置模型与持久化 |

重新构建：

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o app
```

---

## 九、实现要点

- 悬浮窗：`WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW` + `UpdateLayeredWindow`，每帧绘制 32bpp 位图，实现半透明与抗锯齿文字。
- 探测：ICMP 用 `System.Net.NetworkInformation.Ping`（`PingOptions.Ttl` 做逐跳），TCP 用 `TcpClient.ConnectAsync` + `Stopwatch`。
- 抓包：`Socket(AF_INET, SOCK_RAW, IPPROTO_IP)` + `SIO_RCVALL`，按 GTA5 进程 PID 的 UDP 端口表过滤；统计 10 秒半衰，避免历史对端堆积。
- 曲线：`Queue<double>` 环形历史 + GDI+ 折线与渐变填充，右对齐时间轴。
- 统计：每目标维护 `SampleWindow` 长度滑动窗口，实时计算均值/标准差/失败率。
- 提权：启动时若 `EnablePeerCapture=true` 且当前非管理员，用 `Process.Start(Verb="runas")` 重启自身（保留命令行参数），原进程立即退出；用户取消则降级运行。
- 自启：不写注册表 Run（会弹 UAC），而是建 `ONLOGON + HIGHEST` 计划任务，登录后延迟 15 秒静默启动。

---

## 十、区域识别与切换

GTA Online 没有真正可选的“服务器”：战局是 P2P，由**房主主机 / 中继节点**决定，所谓“亚服/欧服/美服”实际取决于你的出口 IP 和匹配到的对端。

本工具做的是**识别 + 验证**：

- 对端 IP → 离线归属地 → ISO → **亚服 / 欧服 / 美服 / 其他**
- 面板显示 `战局区域 亚服 · 2 对端`
- 每个对端下方带区域标签：`[亚] 中国 香港特别行政区`
- 托盘 → **偏好区域** 选 `自动/亚服/欧服/美服`；实测与偏好不符时该行变黄：`战局区域 亚服 56% · 3 对端（混合）
加速器 迅游 · 出口 23.251.112.79 · 入口 12ms
[欧] Germany Hesse Frankfurt am Main Zenlayer · 隧道 32ms`
- 托盘 → **区域切换指引…**：列出当前对端（区域/运营商/RTT）并给出切换步骤

### 测量线路（跟随系统网络）

- 不绑定网卡、不读代理设置：ICMP/TCP 探测直接走系统路由，**你打游戏用哪张网卡/哪条线路，就用哪条测量**
- 面板底部显示当前网络：`网络 192.168.9.102`；检测到 VPN/TUN 追加 `VPN/TUN`，检测到 UU 加速器追加 `UU加速中`
- UU 是进程级加速，其他进程无法加入它的隧道；工具测的是**本地网络到目标的基础延迟**，对端列表仍然来自真实战局流量
- 已彻底移除 FlClash/代理依赖（原“一键切换区域”功能删除）

### 网易UU

UU 6.230 没有公开 API / CLI，无法程序化切节点。请在 UU 里手动切换节点，然后看本工具“战局区域”一行确认是否生效。

> 注意：如果 GTA 流量走了全局 TUN，抓到的对端可能是代理出口 IP（归属地会显示代理所在国），属正常现象。

---

## 十一、网络环境适配

| 场景 | 处理 |
|---|---|
| ICMP 被防火墙/运营商拦截 | DNS 目标自动回退 **TCP 53** 探测，行尾标注 `(TCP)`；任意目标可配 `FallbackTcpPort` |
| 网关屏蔽 ICMP | 其他目标有数据时网关显示 **`本地`**（绿色），不再误报“超时” |
| 多网卡 / 有线↔无线切换 / VPN | 抓包同时绑定所有 IPv4 网卡，每 15 秒自动增删网卡 |
| TUN/虚拟网卡（Clash 等） | 跳过 198.18.0.0/15 fake-ip 段，避免把代理假 IP 当对端 |
| 无 IPv4 网络 | 对端栏显示 `无可用 IPv4 网卡`，其余目标照常测 |
| 独显/核心网卡变化 | 网卡消失后自动关闭对应抓包套接字，不影响其他网卡 |
---

## 十二、战局进度与卡云检测

面板新增一行（带进度条）：

```
战局进度  战局中 · 12:34 · 对端 5 · 42.3 KB/s
[████████░░░░░░░░░░░░]
```

状态机（靠“游戏进程 + 抓包到的对端 + 实时流量”推断，**不读游戏内存**）：

| 状态 | 判定 | 显示 |
|---|---|---|
| 未启动游戏 | 进程不存在 | 灰色 |
| 等待进入战局 / 重新加载中 | 游戏在跑，但抓不到对端 | 黄色 |
| 战局中 | 有对端 | 绿色 + 时长/对端数/流量 |
| 结算 / 退出中 | 对端刚消失（6 秒内） | 灰色 |
| **疑似卡云** | 游戏在跑，连续 `StuckCloudWarningSeconds` 秒没有任何战局对端 | 红色 + 托盘气泡提醒 |

说明：

- 进度条在“加载”阶段按卡云阈值充能（越满越可疑），在“战局中”按 `SessionTargetMinutes` 显示本局进度
- 卡云提醒可在托盘菜单「卡云提醒」里开关；只在抓包可用（管理员）时判断，普通权限显示“需要管理员权限”
- 纯网络侧启发式：如果人在主菜单挂机超过阈值也会提示，属正常误报
- 检测到卡云只提示，不自动重连/重启游戏
---

## 十三、加速器（UU）隧道延迟

目标：显示「本机 → UU 加速器 → 游戏」的全链路延迟。

现实约束：UU 的隧道是**进程级私有通道**（LSP/驱动层），外部程序无法把自己的探针塞进去，所以唯一可靠的端到端数值来自 **UU 自己显示的延迟**。因此本工具：

1. 每 `UuOcrIntervalSeconds`（默认 5 秒）截取 UU 的悬浮球（`BALL_PING`/`BALL_FORM`）或主窗口
2. 放大 3 倍后调用 Windows OCR（`uu-ocr.ps1`）识别界面上的 `xx ms`
3. 同时从 UU 进程的 TCP 连接里取服务器 IP，测「本机 → UU 服务器」的握手 RTT 作为入口延迟

面板显示：

```
加速器 UU隧道 32ms · 入口 12ms        ← 读到 UU 显示值（绿）
加速器 入口 12ms（UU显示值未读取）     ← 只测到入口（黄）
加速器 — 未检测到 UU 加速              ← 未加速/未开悬浮球（灰）
```

要求与说明：

- 需要 UU 悬浮球上开启「显示延迟」，并且游戏处于加速状态，界面上才会出现 ms 数值
- OCR 只认 `1~3 位数字 + ms/毫秒`，识别失败不影响其他指标
- 与「战局对端」的直连 RTT 对照，可以直观看出加速器到底有没有优化这条线路
- 关闭该功能：`config.json` 里 `EnableUuLatency=false`
---

## 十四、区服识别精度 与 加速器出口 IP

### 区服投票（改造后）

- 按**流量权重**投票：每个对端的权重 = 收发包数；云厂商/机房 IP（微软/Azure/Akamai/Amazon/阿里云…）按 **0.25 倍**降权——这类通常是中继，不是玩家
- 只统计亚/欧/美三类，未知地区不计票
- 显示 `战局区域 亚服 56% · 3 对端`，占比 < 60% 追加 `（混合）`
- 对端行会标 `[亚·中继]`，一眼区分“玩家”与“中继”

### 加速器出口 IP（UU / 迅游）

- 检测 UU（`uu*`）和迅游（`xunyou`、`XYProtectService`）进程，以及迅游的 `XyNetTunnel` 隧道
- **出口 IP = 当前公网出口**：加速器接管流量时（迅游 TUN / UU 全局），每 60 秒向 `api.ipify.org` 查询一次公网 IP，拿到的就是加速器出口 IP；直连时显示本机宽带公网 IP
- 出口 IP 同时做归属地解析，显示 `[欧] Germany Hesse Frankfurt …`
- 抓包可用时，还会从加速器进程的 UDP 流里找隧道对端 IP 作为兜底

### 隧道模式下的延迟（TLS）

迅游/UU 的 LSP 会**本地终结 TCP 握手**（测出来常常是 1~5ms，是假延迟）。检测到隧道适配器时，TCP 目标自动改用 **TLS 握手**计时（真正穿过加速器到服务器），行尾标 `(TLS)`：

```
→ Rockstar ROS (TLS)   519 ms
```

`config.json` 无额外开关，隧道存在即自动启用；没有隧道时仍是普通 TCP 握手。
---

## 十五、战局对端列表（所有角色 IP）

托盘右键 → **查看战局对端列表…**，弹出独立窗口，实时（1 秒刷新）列出抓到的**全部**对端：

| 列 | 说明 |
|---|---|
| IP / 端口 | 对端的 UDP 地址 |
| 区域 | `亚 / 欧 / 美 / 他`，云厂商/机房会标 `亚·中继` |
| 归属地 / 运营商 | 离线 GeoIP（国家 省 市 ISP） |
| 包数 | 收发包数量，可用于判断谁在持续通信 |
| RTT | ICMP 往返（对端不回 ICMP 显示 `—`） |

- 需要管理员权限抓包，且游戏在战局中；否则窗口会提示
- 悬浮窗里也会**全部列出**（单行紧凑显示，最多 12 个），更多时提示去对端列表窗口
- 面板里显示的"玩家"是否真实取决于是否中继：`·中继` 基本不是真人玩家

---

## 十六、关于 Norton / 杀软误报（合法处理）

本工具**不做、也不会提供"免杀/绕过杀软"**（隐藏自身不被安全软件发现属于规避检测，风险不可控）。

正确做法是让 Norton 信任这个程序：

1. **添加排除**：Norton → 设置 → 防病毒 → 排除项（Exclusions）→ 添加文件夹
   `C:\Users\GSYL2\Documents\deepseek-harness\default-workspace\gta-latency-osd\app`
2. **从隔离区恢复**：Norton → 安全历史记录 → 隔离区 → 找到 `GtaLatencyOsd.exe` → 恢复并排除
3. **提交误报**（推荐，能减少以后再次被拦）：Norton 误报提交入口 <https://submit.norton.com/>，选"误报/False Positive"
4. 有条件的给 exe 做**代码签名**（普通代码签名证书即可），声誉建立后就不会再被启发式拦截

为什么会被拦：这类工具的行为确实像"可疑程序"——

- 原始套接字抓包（`SIO_RCVALL`）
- 枚举进程 / 读取 UDP 表
- 读取 UU 界面用的 PowerShell 子进程（OCR）

想降低误报面，可以：

- 不需要 UU 隧道读数：`config.json` 里 `EnableUuLatency=false`（不再启动 PowerShell 子进程）
- 不需要抓包：`EnablePeerCapture=false`（不再开原始套接字，对端相关功能停用）
---

## 十七、测速逻辑：四路同测，每个目标自动挑最准的

每个目标每次同时跑 **ICMP / TCP / UDP / TLS** 四路探测，然后自动挑出最可信的一路显示：

```
→ Rockstar ROS     515 ms (TLS)
→ 阿里 DNS          40 ms (UDP)
本机 → 网关          4 ms  (UDP)
```

括号里是这一路用的协议。选择规则：

| 优先级 | 协议 | 为什么 |
|---|---|---|
| 1 | `ICMP` | 纯网络 RTT，没有代理参与，最准 |
| 2 | `UDP` | 不受 LSP 影响；53 端口用真实 DNS 查询，其他端口靠 ICMP unreachable 计时 |
| 3 | `TLS` | 真正穿过加速器/代理，但包含 2 个 RTT 和服务器处理时间，偏高 |
| 4 | `TCP` | 加速器 LSP 会本地终结握手（常是 1~5ms 假值），只作兜底 |

- 每路最近 12 次成功率 ≥ 60% 才会被选中，避免上下跳变
- 四路都不通时显示 `超时`
- 端到端汇总/抖动/丢包/CSV 都用选中的那一路计算
- 想强制看某一路：把 `config.json` 里对应目标的 `Port`/`Host` 调整即可（如非 443 端口不会跑 TLS）
- 调试：`GTAOSD_DEBUG_PROBES=1` 会把四路原始值写进 `startup.log`，例如
  `probe → Rockstar ROS: icmp=— udp=— tls=531 tcp=1`
---

## 十八、加速器"是否真的在加速"的判定

`XYProtectService`、`uu_cloudsyn` 这类服务**开机就常驻**，进程存在不等于正在加速。判定规则（v1.2+）：

1. 检测到**加速器隧道适配器**处于 Up（如迅游 `XyNetTunnel`）→ 认为加速中
2. 或者抓包到**加速器进程的 UDP 流量**在最近 15 秒内活跃 → 认为加速中
3. 否则视为“待机”，面板显示 `加速器 — 未加速（UU/迅游待机）`，不会再把常驻服务误报成“迅游出口”

已知限制：迅游如果只走 LSP（无 TUN 适配器），且工具没提权抓包，就看不出“正在加速”；此时会显示待机。
---

## 与 Cheat Engine 的冲突处理（v1.2）

### 热键冲突

默认热键改为 **Ctrl+Shift** 组合，避开 CE 常用的 Ctrl+Alt：

| 功能 | 新默认 | 旧默认 |
|---|---|---|
| 显示 / 隐藏 | `Ctrl+Shift+F9` | Ctrl+Alt+O |
| 暂停 / 继续 | `Ctrl+Shift+F10` | Ctrl+Alt+P |
| 挪动面板 | `Ctrl+Shift+方向键` | Ctrl+Alt+方向键 |

可在 `config.json` 里改（格式 `"Ctrl+Alt+O"`、`"Ctrl+Shift+F9"` 都支持）：

```json
"HotkeyToggle": "Ctrl+Shift+F9",
"HotkeyPause": "Ctrl+Shift+F10"
```

注册失败会自动回退一次并写日志：`hotkey failed: ... err=...` / `hotkey fallback ok: ...`

### 被 CE 窗口遮挡 / 闪烁

- 新增 `KeepTopmost`（默认 `true`）：每 2 秒检查一次窗口是否还是 `WS_EX_TOPMOST`，被 CE 等置顶窗口压下去时自动重新置顶
- 如果 CE 的性能窗口本身一直抢置顶，两边互抢会闪：把 CE 那个窗口的「总在最前」关掉，或把 `KeepTopmost` 设为 `false`
- 日志会记录热键注册结果，排查时看 `app\startup.log`
---

## 性能监测（与延迟面板合二为一，v1.3）

左侧新增「性能监测」面板，数据来源：

| 项目 | 来源 | 说明 |
|---|---|---|
| FPS | **PresentMon**（NVIDIA FrameView SDK 自带） | 需要管理员权限；游戏未运行时显示 `—` |
| CPU 负载 / 频率 | `GetSystemTimes` / 注册表 `~MHz` | 无需驱动 |
| CPU 温度 | WMI `MSAcpi_ThermalZoneTemperature` | 需要管理员；部分机型不暴露则显示 `—` |
| GPU 负载 / 温度 / 频率 / 功耗 / 显存 | **NVML**（`nvml.dll`） | 无需驱动、无需管理员 |
| 内存 / 网络 | `GlobalMemoryStatusEx` / 网卡计数器 | — |

曲线：FPS 走势 + GPU 温度走势各一条。

**为什么不用 LibreHardwareMonitor / 图吧那套驱动**：它们要加载 WinRing0 内核驱动，而 GTA5 线上有 **BattlEye**，加载这类驱动有被判定为作弊的风险。这里全部走用户态接口（NVML/WMI/PresentMon），不碰内核。

配置项：

```json
"EnablePerfPanel": true,
"PerfPanelX": -1,
"PerfPanelY": -1
```

托盘右键 → **性能监测面板** 可开关；面板随延迟悬浮窗一起显示/隐藏（`Ctrl+Shift+F9`）。

## 桌面快捷方式

已生成：`桌面\GTA5 延迟悬浮窗.lnk`

- 双击会以**管理员**启动（抓包、CPU 温度、FPS 需要）
- 指向 `app\启动GTA5延迟悬浮窗.cmd`，工作目录已设好
- 启动后：右侧延迟面板 + 左侧性能面板，同一进程、同一托盘

> 如果 FPS 一直是 `—`：确认是管理员启动、游戏在前台、且存在 `C:\Program Files\NVIDIA Corporation\FrameViewSDK\bin\PresentMon_x64.exe`（NVIDIA 驱动/FramesView 自带；没有可把 PresentMon 放到 app 目录）
---


## 闪烁 / FPS 读不到（v1.5）

### 屏幕闪烁

原因是之前为对抗 Cheat Engine 加的「每 2 秒重新置顶」定时器，会和系统/其他置顶窗口来回抢 z-order，表现为闪烁。

已移除该定时器，只保留：
- 启动时的 `TopMost`
- 分辨率/全屏切换（WM_DISPLAYCHANGE）时的一次性重新置顶

如果仍然闪，可在 `config.json` 设 `"KeepTopmost": false`（彻底不做置顶校正），或托盘关掉「性能监测面板」定位是哪个窗口引起。

### FPS 读不到

FPS 走 **PresentMon**（NVIDIA FrameView SDK 自带），它需要**管理员权限**创建 ETW 会话：

- 非管理员启动时，面板会直接显示：`FPS · FPS 需要管理员权限`
- 请用桌面快捷方式 `GTA5 延迟悬浮窗`（会自动提权）启动
- 日志 `app\startup.log` 会写：`perf: PresentMon exited code=1, elevated=False/True`

如果提权后仍是 `code=1`，把日志里这几行发我；可能是 ETW 会话被 Intel PresentMon 服务占用（`--stop_existing_session` 需要更高权限），我改成先停服务再启动。
---

## 闪烁修复补充（v1.6）

1. **禁用 InvariantGlobalization**：之前发布配置带 `<InvariantGlobalization>true</InvariantGlobalization>`，一旦切换输入法/输入语言，WinForms 会抛 `CultureNotFoundException (1033)` 直接崩线程，表现为闪一下/窗口消失。已改为 `false`。
2. **禁止擦背景**：分层窗口的重绘由 `UpdateLayeredWindow` 负责，之前窗口高度变化（对端数量、区域行、逐跳行变化）时会触发 `WM_ERASEBKGND`，先刷成黑底再画 → 表现为黑闪。现在拦截 `WM_ERASEBKGND` 并让 `OnPaintBackground` 空实现。
3. 移除了每 2 秒的置顶重试（z-order 抖动）。

如果还有整屏闪烁：
- 确认不是多开（任务管理器里只应有一个 `GtaLatencyOsd.exe`；多开会导致热键注册失败 `err=1409`）
- 独占全屏下任何叠加层都会引起 DWM 翻转闪烁，把游戏改成「无边框窗口」；需要的话我可以加「独占全屏时自动隐藏悬浮窗」
---

## FPS 修复与面板拖动（v1.8）

### FPS：换用官方 PresentMon Console

之前用的是 NVIDIA FrameView SDK 里的 `PresentMon_x64.exe`，它在这台机器上**静默退出（exit 1，无 stdout/stderr）**，无法诊断。

已通过 winget 安装官方版本：

```
winget install --id Intel.PresentMon.Console -e
→ %LOCALAPPDATA%\Microsoft\WinGet\Packages\Intel.PresentMon.Console_...\presentmon.exe
```

程序现在优先用这个版本，错误信息完整（例如非管理员时）：

```
error: failed to start trace session: access denied.
PresentMon requires either administrative privileges or ...
```

**必须管理员启动**（桌面快捷方式就是提权启动）。失败时会自动写 `app\presentmon-diag.txt`。

### 面板位置

托盘菜单新增：

- **移动延迟面板位置（拖动）…** → 鼠标左键拖动，松开后自动保存到 `config.json` 的 `WindowX/WindowY`
- **移动性能面板位置（拖动）…** → 保存到 `PerfPanelX/PerfPanelY`

拖动模式会临时取消点击穿透（平时面板是穿透的，点不到），拖完自动恢复。

也可以继续用 `Ctrl+Shift+方向键` 微调延迟面板。
---

## GeoIP 数据文件（data/ip2region_v4.xdb）

仓库不包含 10.6MB 的 `ip2region_v4.xdb`，首次运行前请下载放到 `data\` 目录：

- 发布页附件 `ip2region_v4.xdb`，或
- 上游仓库：https://github.com/lionsoul2014/ip2region （`data/ip2region_v4.xdb`）

没有该文件时程序仍可运行，只是对端地区显示为 `—`。
---

## 许可证

本项目采用 **PolyForm Noncommercial License 1.0.0**，全文见 [LICENSE](LICENSE)。

### 搬运规则（无需授权）

- ✅ **无需事先授权**即可复制、修改、分发代码
- ✅ 可用于个人学习、研究、娱乐、直播等非商业场景
- ❗ **必须注明来源**：保留源码文件头注释与版权声明，标注作者 `hgd212` 及仓库链接
- ❗ 衍生作品必须同样使用 PolyForm Noncommercial 1.0.0
- ❌ **禁止任何商业用途**：售卖、付费下载、商业产品集成、工作室/代练/加速器捆绑、企业内部商用等
- **商业授权**请联系作者

每个 `.cs` 源文件顶部都已写入这段声明，搬运时请勿删除。

第三方组件（各自遵循原许可）：

- [ip2region](https://github.com/lionsoul2014/ip2region)（Apache-2.0）— GeoIP 数据
- IP2Region.Net（Apache-2.0）— .NET 绑定
- [PresentMon](https://github.com/GameTechDev/PresentMon)（MIT）— FPS 采集，外部程序，不随仓库分发
## 联系方式

- **邮箱**：xgnxhjg38@gmail.com （商业授权、问题反馈）
- **Issues**：https://github.com/hgd212/gta5-latency-osd/issues
