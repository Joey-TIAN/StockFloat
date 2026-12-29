# StockFloat · Agent 操作指南

本仓库是 Windows 桌面应用。用户要求部署时，目标是在用户自己的电脑上编译、验证、安装、启动，并保留可继续修改的本地源码。用户只要求阅读、评估或预览时，按该范围操作。

## 快速路径

1. 确认能访问目标 Windows 交互式桌面和 .NET Framework 4.8+。如果在 macOS、Linux、云端容器或无桌面的远程会话，只完成可做的修改与检查，说明还需要在哪台 Windows 电脑启动。不要把云端构建表述为本机运行。
2. 已有工作副本时先检查远端和本地修改。全新下载按下方「获取源码」执行。进入含 `Deploy.ps1` 的目录，阅读部署和构建脚本，保留用户改动。
3. 只有默认部署需求时，直接运行 `.\Deploy.ps1`。已有这个安装目录的程序且用户要求更新或重新部署时，用 `.\Deploy.ps1 -Restart`。检查命令退出状态和输出，失败时定位具体阶段。
4. 用户要单独安装、与旧版共存或保留原设置时，选一个未使用的 `-Instance` 名称，遵循下方「独立安装」。先查 [配置表](docs/customize.md)。迷你窗显示项、配色和快捷键都可直接配，无需改 C#。脚本已包含离线测试。
5. 核对程序路径、进程存活和窗口或托盘状态。向用户交代程序路径、源码目录、已做的改动、测试结果和还没验证的行为。默认 `Ctrl + Alt + Q` 显隐，托盘右键能进设置或退出。悬停模式会在移开鼠标时隐藏，提示用户从托盘找回。离线测试通过不代表实时行情可用。

若遇到 PowerShell 5.1 默认禁用本地脚本，先核对源码和执行策略。对通过 Git 获取且已审阅的本地副本，可使用单次进程命令 `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Deploy.ps1`，其他参数接在后面。遵守设备策略，保留系统设置。不要把下载的脚本内容直接管道给解释器。GUI 或联网需要授权时，按当前环境要求说明用途。

## 获取源码

- 首选下载 [Get-StockFloat.ps1](https://github.com/Joey-TIAN/StockFloat/releases/latest/download/Get-StockFloat.ps1) 到新的工作目录，备用地址为 [原始脚本](https://raw.githubusercontent.com/Joey-TIAN/StockFloat/main/Get-StockFloat.ps1)。阅读后运行 `.\Get-StockFloat.ps1 -Destination .\StockFloat`。默认给 Git 25 秒，超时、失败或缺少 Git 时自动尝试官方 ZIP。已有一次 Git 失败可加 `-ArchiveOnly`。该脚本只取源码，成功后进入目标目录。
- 若获取脚本的地址也不可用，直接下载 [官方 ZIP](https://codeload.github.com/Joey-TIAN/StockFloat/zip/refs/heads/main) 到新目录并解压，进入 `StockFloat-main`。ZIP 不含 Git 历史。保存下载地址、使用的目录和版本号。保护原工作区、保持证书验证，不要将网络响应直接传给解释器。

## 独立安装

“三行编号、淡紫色走势，隐藏名称、价格和涨跌幅，F8 切换”已有完整预设。运行 `.\Deploy.ps1 -Instance lilac -Config .\examples\lilac.json` 就能启动。独立版不需要改进程名、互斥锁或安装脚本。

- 若用户要带入原自选，并且默认版有 `%LOCALAPPDATA%\StockFloat\settings.xml`，首次安装可加 `-CopyWatchlist`。只复制代码、顺序和选中项。已有目标配置或 JSON 包含 `symbols` 时不要加此开关。
- 更新同一份定制版沿用相同的 `-Instance`，需要重启时加 `-Restart`。要安装另一份则选新名字。指定名称的新实例默认关闭全局快捷键，配置中可明确指定。多个运行实例应选不同热键。若控制台提示占用，告诉用户怎样更改。
- 程序路径为 `%LOCALAPPDATA%\Programs\StockFloat.lilac\StockFloat.lilac.exe`。不要改回 `StockFloat.exe`，双击时根据文件名选择独立配置。检查实际启动的进程和托盘名称。

## 用配置定制

例如用户说“迷你窗看三只，只显示编号，鼠标移入才显示，F8 唤回”。在仓库根目录用 PowerShell 生成本地文件。

```powershell
New-Item -ItemType Directory -Force -Path .\local | Out-Null
@'
{
  "mini": true,
  "rows": 3,
  "numbered": true,
  "hoverOnly": true,
  "hotkey": "F8"
}
'@ | Set-Content -LiteralPath .\local\my.local.json -Encoding UTF8
.\Deploy.ps1 -Config .\local\my.local.json -Restart
```

如已有本地配置，先读后合并或另取文件名。`symbols` 会替换整份自选，仅在用户要求替换时加入。只想追加标的可通过应用的「管理自选」批量添加。个人配置放在受忽略的 `local/`，避免把真实自选、缓存、截图或路径发往远端。安装不会自行打开自启、提醒或持仓参考。

## 需要代码改动时

| 需求 | 修改入口 |
| --- | --- |
| 迷你窗、编号、设置控件 | `Panes.cs` 的 `MiniPane`、`MiniRow`、`SettingsPane`。行高与双击命中在 `App.cs` |
| 配色、描边、字体、图表 | `Drawing.cs`、`Charts.cs` |
| 偏好、保存、刷新与过期判断 | `Data.cs`。增加可配项时同步 `tools/ProfileTool.cs`、`tests/ProfileTests.cs` 和配置表 |
| 自选查找与目录 | `SearchPane.cs`、`Securities.cs` |
| 报价和历史解析 | `Market.cs`。保留旧报价标记、缓存提示和错误回退 |
| 指标、可选持仓规则、详情页 | `Indicators.cs`、`Guidance.cs`、`AdvicePane.cs` |
| 快捷键、单实例与托盘 | `App.cs`。开盘提示在 `Opening.cs`，登录启动在 `Startup.cs` |

使用 .NET Framework 自带编译器支持的 C# 5 语法。根目录的 `*.cs` 会编入应用，测试和工具分别放在 `tests/`、`tools/`。Windows PowerShell 脚本保存为带 BOM 的 UTF-8。

- 只验证或交付预览时，用 `.\Deploy.ps1 -VerifyOnly -Config .\examples\lilac.json`。检查 `build\views\profile.png`，这张图用模拟数据展示所给配置叠加在出厂默认值上的效果。真实自选、旧设置、鼠标移出后的隐藏状态不会出现在图里。`home.png`、`compact.png`、`numbered.png` 和 `preferences.png` 是固定测试场景。
- `.\Build.ps1 -Live` 会请求公开样例行情。`-Native` 会显示临时测试窗口并测试全局快捷键、托盘等，使用独立数据目录。默认部署不需要这两项。
- `-NoStart` 会安装并按需写入配置，但不启动。`-Restart` 只请求当前会话、目标路径中的实例正常退出。遇到其他路径的旧版时优先使用独立实例，避免强制终止。
- `build/` 和 `dist/` 都可重新生成。不要直接改编译产物或手工覆盖用户的 `settings.xml`。纯本地定制无需创建远端仓库或推送任何内容。
