# <img src="docs/logo.png" width="48" alt=""> DeskPanel

Windows 桌面右侧的常驻侧栏：硬件监控、常用软件、服务开关、开机启动项，贴在桌面层，`Win+D` 后可见，不占任务栏、不抢焦点。

Windows 10/11 x64 · WPF / .NET 8 · MIT · [变更记录](CHANGELOG.md)

四套可切换的皮肤：**墨夜**（原来的深色半透明）、**亚克力**（蓝灰半透明、系统模糊）、**Claude**（暖纸底、衬线字、陶土色与更柔和的动效）、**暮色**（浅象牙底，中英文和数字统一用衬线字）。

![DeskPanel：贴在桌面右侧的侧栏](docs/screenshot.png)

面板右上角的齿轮（或托盘菜单「设置…」）打开可视化设置：

![DeskPanel 设置：外观 / 监控 / 常用 / 服务 / 额度 / 关于](docs/settings.png)

## 功能

| 模块 | 说明 |
|---|---|
| **硬件监控** | CPU 占用（PDH）、GPU 3D 引擎占用（PDH）、内存占用、指定盘符占用（含总容量）、CPU 温度（PDH `\Thermal Zone Information(*)\Temperature`，ACPI 热区，无需管理员）、GPU 温度与功耗（NVIDIA NVML，用户态 `nvml.dll`，无需管理员）。数值条带弹簧动画（墨夜 `Omega=17/Zeta=0.58`，Claude 更慢更软），>75℃ 琥珀、>85℃ 红。 |
| **常用软件** | 磁贴网格，点一下启动；支持从资源管理器 / 桌面拖 `exe` / `lnk` / 文件夹 / 网址进来添加；右键可编辑、删除、在资源管理器中显示；图标优先取 exe 内嵌图标（`ExtractIconEx`），退回 shell 图标，网址用 favicon；超出可视行数时内部滚轮滚动，不显示滚动条。 |
| **服务启动器** | 自定义服务由 config 的 `Services` 数组驱动（名字 + 启动命令 + 进程名 + 可选 `StopMatch`）；另有第一条内置「屏蔽网线」，不走 config。点标题右侧 `+ 新增` 直接在界面里添加（命令 / 参数 / 工作目录 / 进程名都有表单），右键自定义条目可编辑 / 删除。每行显示运行中指示灯，点 `▶` 启动、点 `■` 停止。 |
| **屏蔽网线（内置）** | 服务区第一条固定显示「屏蔽网线」，不需要在 config 里配置。点 `▶` 只禁用真实的物理有线网卡（802.3），Windows 改用已连接的 WiFi；**点一次 `■` 立即恢复**本功能禁用的网卡（UAC 本身是确认，不再需要二次点击）。首次操作会弹系统 UAC 管理员授权，拒绝就不改动；不碰 Wi-Fi / VPN / WAN Miniport，恢复按状态文件里记录的 InterfaceGuid 精确启用。状态文件 `%LOCALAPPDATA%\DeskPanel\wired-guard.json`，日志 `wired-guard.log`，脚本是随应用发布的 `Scripts/WiredGuard.ps1`（纯 ASCII，兼容 PowerShell 5.1）。 |
| **开机启动项** | 鼠标悬停名称可查看中文用途备注。三类来源一起读：HKCU / HKLM 的 Run、用户启动文件夹、**打包应用（Microsoft Store / MSIX）的启动任务**（Codex、AMD Radeon、ControlCenter 这类在任务管理器里标「应用」的项）。按名字混排，开关直接改系统真实状态（`StartupApproved` / 任务 `State`），不删除任何东西；支持「+ 新增」、右键禁用 / 启用 / 移除 / 打开位置；列表内部滚动，不显示滚动条。 |
| **额度区**（可选，默认关闭） | 在设置中单独开关内置来源和自定义接口，点「额度 ⇄」只切换已开启的来源，箭头位置固定。全部关闭时隐藏额度区，带淡出 / 上浮动画：<br>Codex：按本地记录显示额度窗口，单窗口时 Claude 用进度卡，暮色用横排摘要，深色皮肤用单环，同时有 5 小时额度时显示双环，选为默认视图时启动即读取本地会话，之后每分钟刷新，时间为记录时间；<br>a) OpenCode Go 订阅额度：5 小时 / 本周 / 本月三环，显示已用百分比与重置倒计时；<br>b) DeepSeek 官方余额：`GET https://api.deepseek.com/user/balance`，显示总余额 + 赠金 / 充值明细，≤5 元转琥珀色；<br>c) 百度千帆 Token Plan 积分：套餐余量、重置时间与剩余时间条；<br>d) Antigravity（默认关闭）：调用本机 `agy usage --json`，双卡片显示 Gemini 与 Claude / GPT 的 5h 和周额度。缺失或过期的窗口显示 `--`，读取失败时标记缓存。 |
| **自适应布局** | 宽度按设置值贴右，最大不超过工作区；按工作区高度决定密度；装不下先减行、再整体等比缩小（最低 0.75），保证底部额度不被裁。插拔显示器 / 改缩放 / 虚拟显示器（远程桌面等）切换时自动重新贴边——用物理像素 +「鼠标所在屏」选屏，不依赖 WPF 的 DIP 工作区。 |
| **额度** | 关闭单个来源后停止刷新并隐藏对应配置，保留已有凭据。可选来源：Codex（本地会话返回的各窗口已用比例，过期显示 --）、OpenCode Go 三环、DeepSeek 官方余额、**百度千帆 Token Plan 积分**（套餐余量进度条 + 百分比 + 剩余/总量积分）。千帆余量走控制台接口：设置里点「登录并抓取」会弹出浏览器，登录一次即可自动捕获，登录状态会记住。 |
| **自动检测更新** | 启动后与每隔几小时（默认 6）查 GitHub Release；有新版时齿轮上出现小圆点、托盘显示「有新版 · 去下载」。设置 → 关于里可开关与手动检查。只做检测和跳转，不自动替换程序。 |
| **不可见就停摆** | 被全屏应用或任何窗口完全盖住（4×8 采样点全被挡住；独占全屏由 `SHQueryUserNotificationState` 兜底）、窗口隐藏、最小化或 DWM cloaked 时，暂停所有周期 UI 更新、时钟、开启项扫描、服务探测、额度轮询、更新检查、PDH/NVML/磁盘采样和弹簧动画；只保留 500ms 可见性探测。重新可见后立即补时钟 / 服务 / 额度 / 更新，指标先预热一轮 PDH 再恢复，弹簧接着走。 |
| **可视化设置** | 面板右上角齿轮或托盘「设置…」打开：六个分区共用相同的行距和边距。窗口选项改动后按需显示重启提醒，保存失败时显示原因。外观（皮肤 / 透明度 / 配色 / 字体 / 宽度 / 时钟 / 桌面层 / 亚克力 / 不抢焦点）、监控（刷新间隔、要显示的磁盘）、常用（列数 / 可见行数 / 清空常用）、服务（列表增删改）、额度（开关 / 视图 / 密钥 / 自定义接口）、关于（版本、开机自启、打开配置与日志）。 |
| **其它** | 托盘右键菜单：设置…、开机自启（勾选）、面板宽度（260/300/340/380 DIP）、刷新启动项、重新载入配置（不重启进程）、打开配置文件 / 配置目录、退出。时钟、`Win+D` 后自动浮到桌面层、无边框圆角。配置存 `%LOCALAPPDATA%\DeskPanel\config.json`，日志 `app.log`。 |

## 安装与使用

### 皮肤

设置 → 外观顶部有四张皮肤卡片，**点一下立即预览**（面板与设置窗口一起换，不用重启）；点「取消」或关窗会退回原皮肤，点「保存」才写入 `config.json`。左右拖动宽度数字可实时调节。各皮肤分别保存透明度、背景色、文字色、强调色、字体和模糊开关。背景透明度只影响底色。选「跟随皮肤」可恢复默认字体。

| `Theme` | 皮肤 | 观感 |
|---|---|---|
| `ink`（默认） | 墨夜 | 深色半透明、薄荷 / 淡紫点缀；按钮 9px 圆角，干脆的 100–260ms 短动效与偏硬的弹簧。 |
| `glass` | 亚克力 | 默认 34% 透明，开启系统模糊。系统不支持时保留半透明底色。原 `solid` 自动迁移到透明度 0% 的墨夜。 |
| `claude` | Claude | 暖白底、浅灰米色侧栏、细描边卡片与陶土橙进度条。标题、标签、路径、中英文和数字统一用衬线字，优先使用本机已有的 Anthropic Serif 或 Tiempos Text，缺少时用 Georgia 和 Noto Serif SC 等替代。单窗口 Codex 额度卡上条为已用额度，下条已过时间连续显示，周额度剩余时间从重置时刻往前每 24 小时分一格，底部为重置倒计时。 |
| `dusk` | 暮色 | 浅象牙底、陶土橙开关，中英文和数字优先使用 Noto Serif SC。时钟旁显示日落图标，监控区对齐容量和百分比，Codex 只有一个额度窗口时横排显示。 |

字体都用系统已安装的字体（Georgia、Noto Serif SC、Segoe UI Variable、Microsoft YaHei UI，SimSun 兜底），不打包商业字体；系统没有 Noto Serif SC 时会自动回退到宋体。切换皮肤会同步刷新已打开窗口里的颜色、字体（含衬线 / 无衬线角色）、字重、圆角与自绘控件。应用图标优先取 .url 里 IconFile 指定的最大尺寸 ICO；不透明的「深色方底 + 圆形徽记」图标会自动裁成抗锯齿圆形徽记，避免在暖纸背景上露出黑方框。

### 下载即用

1. 在 GitHub Releases 页下载最新的 zip。
2. 解压到任意可写目录，**保持目录内的文件完整**。
3. 双击 `DeskPanel.exe`。首次启动会在 `%LOCALAPPDATA%\DeskPanel\` 生成 `config.json` 和 `app.log`。
4. 按 `Win+D` 回到桌面，右侧即出现面板；托盘图标可显示 / 隐藏 / 退出。

无需安装、不写 `Program Files`、不请求管理员权限。

### 上手三件事

- **加软件**：把 `exe` / `.lnk` / 文件夹 / 网址从桌面或资源管理器拖进「常用」区；也可以点「编辑」再点 `+` 手动添加。
- **加服务**：点「服务」标题右侧的 `+ 新增`，填启动命令和进程名即可；也可以直接编辑 `config.json` 的 `Services` 数组（见下）。
- **开机自启**：在「开机启动」区点「+ 新增」把自己加进去，或者把 `DeskPanel.exe` 的快捷方式放进启动文件夹。
- **调参数**：点面板右上角齿轮 → 设置，改宽度、刷新间隔、常用列数、服务、额度都在这里，不用手改 JSON。

### 从源码构建

前置：Windows 10/11 x64 + .NET 8 SDK。在仓库根目录执行：

```powershell
dotnet publish src/DeskPanel/DeskPanel.csproj -c Release -r win-x64 `
  --self-contained true -p:PublishSingleFile=false -p:DebugType=none -o publish
```

发布产物直接运行 `publish\DeskPanel.exe`；`DeskPanel.exe --settings` 可以直接打开设置（面板已在运行时也能把请求转发给已运行的实例）。

> **必须 `PublishSingleFile=false`。** 单文件自解压在部分环境起不来（`Failure processing application bundle`），多文件发布已验证可用。分发时整份 `publish\` 目录一起打包，不要只拷 exe。

## 配置

配置文件：`%LOCALAPPDATA%\DeskPanel\config.json`，首次启动自动生成。**绝大多数选项可以直接在「设置」里改**，下面的 JSON 是同一份配置的对照说明。手工修改后，在托盘菜单点「重新载入配置」可即时生效：皮肤、常用磁贴（含列数/可见行数）、服务、额度开关与视图、宽度、刷新间隔、监控盘符、自动更新设置。只有贴桌面层、点击不抢焦点需要重启面板。

```json
{
  "Width": 300,
  "RefreshMs": 1000,
  "Theme": "ink",
  "Acrylic": false,
  "ShowClock": true,
  "ClockSeconds": 0,
  "DesktopLayer": true,
  "NoActivate": false,
  "Drives": ["C:", "D:"],
  "Launcher": {
    "Columns": 3,
    "MaxRows": 3,
    "Apps": [
      { "Name": "记事本", "Target": "C:\\Windows\\notepad.exe", "Args": "", "Icon": "" }
    ]
  },
  "Services": [
    {
      "Name": "示例服务",
      "StartCommand": "C:\\path\\to\\start.bat",
      "StartArgs": "",
      "WorkingDir": "",
      "ProcessNames": ["python"],
      "StopMatch": "main.py"
    }
  ],
  "Usage": {
    "Enabled": false,
    "Mode": "go",
    "OpenCodeKey": "",
    "DeepSeekKey": ""
  },
  "Update": { "Enabled": true, "CheckHours": 6 }
}
```

| 字段 | 说明 |
|---|---|
| `Width` | 面板目标宽度（DIP），默认 `300`；范围为 220–600 DIP。 |
| `RefreshMs` | 硬件指标刷新间隔（毫秒），默认 `1000`。 |
| `Theme` | 皮肤 id，默认 `ink`（墨夜，深色半透明）；可选 `glass`（亚克力）、`claude`（暖纸衬线）、`dusk`（暮色）。 |
| `Skins` | 按皮肤 id 保存 `Transparency`（0–100）、`Blur`、`Background`、`Foreground`、`Accent`（#RRGGBB）和 `Font`（本机字体名称）。 |
| `ShowClock` | 是否显示时钟，默认 `true`。 |
| `ClockSeconds` | 时钟是否带秒，默认 `0`（只显示 `HH:mm`），取值 0–59。 |
| `DesktopLayer` | 是否贴桌面层，默认 `true`（`Win+D` 后可见）；`false` 变成普通置顶窗口。 |
| `NoActivate` | `true` 时点击不抢焦点，默认 `false`；开启后可能吞掉部分鼠标输入。 |
| `Drives` | 要监控的盘符，例如 `["C:", "D:"]`；留空数组时自动取前两块固定盘。 |
| `Launcher` | 常用软件区配置：列数、可见行数与磁贴清单。 |
| `Launcher.Columns` | 常用软件每行几个磁贴，默认 `3`。 |
| `Launcher.MaxRows` | 可见行数，默认 `3`；超出后内部滚动，不显示滚动条。 |
| `Launcher.Apps` | 磁贴清单，每项一个程序 / 快捷方式 / 文件夹 / 网址。 |
| `Apps[].Name` | 磁贴显示名称。 |
| `Apps[].Target` | 启动目标：`exe`、`.lnk`、文件夹路径或网址。 |
| `Apps[].Args` | 启动参数，没有就留空。 |
| `Apps[].Icon` | 自定义图标文件；留空则自动取图标（exe 内嵌 → shell 图标，网址用 favicon）。 |
| `Services` | 服务清单；数组为空时服务区只留「+ 新增」入口和一行提示。 |
| `Services[].Name` | 服务行标题。 |
| `Services[].StartCommand` | 启动命令，支持 `.exe` / `.bat` / `.cmd` / `.ps1`。 |
| `Services[].StartArgs` | 启动参数，没有就留空。 |
| `Services[].WorkingDir` | 工作目录；留空用命令所在目录。 |
| `Services[].ProcessNames` | 判断「在跑」的进程名（不带 `.exe`），例如 `["python"]`。 |
| `Services[].StopMatch` | 可选，停止时按命令行关键字匹配，用于区分同名进程。 |
| `Usage` | 内置和自定义额度来源、视图及凭据。 |
| `Usage.Enabled` | 是否开启额度区，默认 `false`；关闭时整块隐藏且不联网。 |
| `Usage.AntigravityEnabled` | 启用 Antigravity。旧配置已选中且未隐藏该来源时保留开启状态。 |
| `Usage.Mode` | 额度视图，默认 `go`（OpenCode Go 三环）；可选 `deepseek`（DeepSeek 余额）、`qianfan`（千帆积分）、`codex`、`antigravity` 和自定义来源 id。 |
| `Usage.OpenCodeKey` | OpenCode Go 的 key；留空则读环境变量 `OPENCODE_GO_API_KEY`。 |
| `Usage.DeepSeekKey` | DeepSeek 的 key；留空则读环境变量 `DEEPSEEK_API_KEY`。 |
| `Usage.QianfanCurl` | 设置 → 额度里「登录并抓取」得到的千帆余量请求（含 Cookie，只存本机）。 |
| `Update` | 自动检测更新设置。 |
| `Update.Enabled` | 是否在启动后和每隔几小时查一次 GitHub Release，默认 `true`。 |
| `Update.CheckHours` | 检测间隔（小时），默认 6。 |

config 里的 key 优先于环境变量。`Usage.Enabled=false` 时不会发出任何额度相关请求。

### 自定义额度接口

在设置 → 额度 → 自定义接口中新增，填写 HTTPS 地址（本机另支持 HTTP）、GET 或 POST、数值路径。选择 POST 时填写 JSON 请求体。密钥可留空。默认请求头为 `Authorization`，裸密钥会添加 `Bearer` 前缀，也可填写完整鉴权值或改用 `X-API-Key` 等请求头。

例如返回 `{"data":[{"used":25,"limit":100}]}`，数值路径填 `data[0].used`，含义选「已用」，总额填 `data[0].limit` 或固定值 `100`。只查看余额时可留空总额。点「测试」会向该地址发送一次请求。点「确定」后在设置中开启额度区并保存。显示该来源时每分钟刷新，点击数值可手动刷新。

## 常见问题

**为什么 `Win+D` 才看得见？**

面板挂在桌面层（Progman / WorkerW），和壁纸同一层：普通窗口打开时被自然盖住，回到桌面才露出来。这样它不占任务栏、不挡工作窗口，鼠标移上去又能直接点。

**为什么没有风扇转速 / 显存？**

风扇、显存这类传感器通常要走笔记本 EC 或厂商驱动，需要内核驱动 + 管理员权限。本项目坚持零管理员、零驱动，只读 PDH 与 NVML 的用户态接口。

**温度显示不准？**

CPU 温度读的是 ACPI 热区（PDH `\Thermal Zone Information(*)\Temperature`），不是核心 DTS。部分机型只暴露一两个热区，读数会偏平或偏高，适合看趋势，不适合当精确值。

**面板跑到屏幕外？**

已修。现在用物理像素 +「鼠标所在屏」选屏贴边，插拔显示器、修改缩放、远程桌面等虚拟显示器切换后都会自动重新定位，不依赖 WPF 的 DIP 工作区。

**能开机自启吗？**

可以。两种方式任选：在面板「开机启动」区点「+ 新增」把自己加进去；或把 `DeskPanel.exe` 的快捷方式放进 `shell:startup`。

## 隐私

- 自定义接口的地址、请求体和密钥保存在本机配置文件中，未加密。请勿分享配置，只使用可信地址与只读密钥。请求不跟随重定向，响应上限为 1 MiB。

- 默认只访问 GitHub Release 检查更新（可在设置 → 关于关闭或调整间隔）；只有明确开启额度区（`Usage.Enabled=true`）时才会请求 OpenCode Go / DeepSeek / 千帆的接口。
- 不收集、不上传任何数据；没有统计、没有崩溃上报。
- 配置与日志只在本机：`%LOCALAPPDATA%\DeskPanel\config.json`、`%LOCALAPPDATA%\DeskPanel\app.log`。
- API key 只从本机 config 或环境变量读取。

## License

本项目以 [MIT](LICENSE) 协议发布。代码全部自写，不含第三方 GPL 代码。
