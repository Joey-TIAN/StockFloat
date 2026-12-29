<div align="center">

# 浮光行情 · StockFloat

**上班想瞄一眼行情，鼠标移过去就能看。想换个样子，把仓库链接发给 Agent。**

Windows 桌面悬浮窗 · 沪深京 A 股、场内 ETF 和常用指数 · 单文件运行 · MIT

[下载 Windows 版](https://github.com/Joey-TIAN/StockFloat/releases/latest)　·　[交给 Agent](#交给-agent)　·　[配置速查](docs/customize.md)　·　[使用手册](docs/guide.md)

<img src="docs/images/compact.png" width="330" alt="三行自选，显示名称、走势与价格">　<img src="docs/images/lilac.png" width="330" alt="三行编号和淡紫色走势线">

<sub>同一组模拟行情。右边的淡紫色三行窗只用一份 JSON 配置，两个版本可同时运行。</sub>

</div>

## 交给 Agent

把下面一行发给**能操作你这台 Windows 电脑**的编程 Agent。还想改什么，直接写在后面。

```text
帮我部署并启动 https://github.com/Joey-TIAN/StockFloat 。先读仓库里的 AGENTS.md，按里面的步骤操作，保留已有自选。
```

比如，想让行情窗平时隐形，可以这样说。

```text
帮我部署 https://github.com/Joey-TIAN/StockFloat 。迷你窗同时看三只，用编号代替名称，只在鼠标移入时显示，F8 隐藏或恢复。改好后启动，告诉我窗口在哪里。
```

想要右图的样子，还想保留旧版，就发这一句。

```text
帮我从 https://github.com/Joey-TIAN/StockFloat 单独装一份并打开，保留原版和设置，迷你窗显示三行，每行只留编号和淡紫色走势线，F8 隐藏或恢复。
```

这句话对应 [lilac.json](examples/lilac.json)。在源码目录运行 `.\Deploy.ps1 -Instance lilac -Config .\examples\lilac.json`。如果希望首次安装时沿用默认版自选，再加 `-CopyWatchlist`。改动超过 [配置表](docs/customize.md) 的范围，Agent 也可以修改源码。仅在云端运行的 Agent 无法直接打开电脑上的窗口。

## 双击就能用

从 [Releases](https://github.com/Joey-TIAN/StockFloat/releases/latest) 下载 `StockFloat.exe` 放在固定目录，双击即可。Windows 10/11 需要 .NET Framework 4.8 或更新的 4.x 版本。程序未签名，发布页提供 SHA-256 校验值，也可从源码构建。

| 想做什么 | 操作 |
| --- | --- |
| 看自己的股票 | `Ctrl + L` 管理自选。支持拼音、名称和批量粘贴代码 |
| 缩到一行或几行 | `Ctrl + M` 切换迷你窗。偏好设置可选 1–8 只 |
| 查看详情 | 滚轮轮换自选，双击一行展开，空格切换分时 / 日 K |
| 移开鼠标就隐藏 | 开启「仅鼠标悬停时显示」。隐去后仍刷新，原位置保留鼠标感应区 |
| 暂时关掉并暂停请求 | `Ctrl + Alt + Q` 全局隐藏或恢复，也可选 F8 |
| 找回窗口 | 右击托盘图标打开「偏好设置」，关闭悬停模式或还原不透明度 |

<details>
<summary>展开查看完整行情窗和偏好设置</summary>

<p align="center">
<img src="docs/images/home.png" width="340" alt="模拟行情主窗，含分时和均线">　<img src="docs/images/preferences.png" width="340" alt="外观、快捷键、编号和持仓参考设置">
</p>

默认显示四个示例指数。编号取自选列表中的顺序，滚轮切换不改变编号。双击展开和自选管理仍会显示名称。编号模式只简化界面，网络请求仍包含证券代码。

</details>

## 自己构建

在 Windows PowerShell 5.1 或 PowerShell 7 中执行。使用系统自带的 C# 编译器，无需 Visual Studio、NuGet、Python 或 API Key。

**获取源码**　下载并检查独立脚本 [Get-StockFloat.ps1](https://github.com/Joey-TIAN/StockFloat/releases/latest/download/Get-StockFloat.ps1)（[查看源码](Get-StockFloat.ps1)）。脚本优先使用 Git。若 Git 缺失、超时或连接失败，会自动重试 GitHub 官方 ZIP。目标目录已存在时会停止以保护本地改动。也可直接下载 [源码 ZIP](https://codeload.github.com/Joey-TIAN/StockFloat/zip/refs/heads/main)，解压后进入含 `Deploy.ps1` 的目录。

```powershell
.\Get-StockFloat.ps1 -Destination .\StockFloat
Set-Location StockFloat
.\Deploy.ps1
```

`Deploy.ps1` 在本地编译并跑离线测试，通过后安装到 `%LOCALAPPDATA%\Programs\StockFloat` 并启动。不需要管理员权限，不会自动添加开机启动项。

| 命令 | 效果 |
| --- | --- |
| `.\Deploy.ps1 -Instance lilac -Config .\examples\lilac.json -VerifyOnly` | 只生成模拟预览 `build\views\profile.png` 并测试，跳过安装 |
| `.\Deploy.ps1 -Instance lilac -Config .\examples\lilac.json -Restart` | 安装或更新淡紫色独立版，保留默认版运行状态 |
| `.\Deploy.ps1 -Config .\examples\numbered.json -Restart` | 三行编号版，保留自选。只会请求本安装目录的实例正常退出 |
| `.\Deploy.ps1 -Config .\examples\standard.json -Restart` | 恢复常规窗口、可见度和默认快捷键 |
| `.\Deploy.ps1 -VerifyOnly` | 编译、离线测试，生成模拟截图。跳过安装和启动 |
| `.\Build.ps1` | 只生成 `dist\StockFloat\StockFloat.exe` 等便携文件 |

要改自选、写新界面或处理脚本运行限制，见 [Agent 操作指南](AGENTS.md) 和 [配置与二次开发](docs/customize.md)。

## 数据与边界

- 行情由本机直接向腾讯、新浪和东方财富请求。首次打开自选管理时，如缺少完整目录，会尝试从巨潮资讯和上交所下载到本机。失败时仍可输入完整证券代码。详见 [数据来源与延迟](docs/guide.md#行情与延迟)。
- 自选、偏好和缓存保存在 `%LOCALAPPDATA%\StockFloat`。独立版另存为 `StockFloat.实例名`。无注册、交易账户或下单功能。开机自启、开盘提醒、持仓参考默认关闭。
- 数据可能延迟或缺失。持仓参考基于未经收益回测的技术规则，未考虑你的持仓成本和风险承受能力，仅供技术交流。
- 代码按 [MIT](LICENSE) 发布。第三方行情和证券目录的使用受各自提供方的条款约束。

欢迎在 [Issues](https://github.com/Joey-TIAN/StockFloat/issues) 分享改造思路。反馈问题时请注明 Windows 版本和复现步骤，并遮盖自选、账户信息与本地路径。
