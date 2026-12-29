# 按自己的习惯定制

普通用户可以从托盘右键打开「偏好设置」。想批量设置或让 Agent 帮你改，可以用一个 UTF-8 JSON 文件。每次只改文件中列出的内容。省略 `symbols` 即可保留当前自选和选中项。

## 选一个起点

| 预设 | 效果 |
| --- | --- |
| [lilac.json](../examples/lilac.json) | 三行编号和淡紫色走势，不显示涨跌幅、股名或股价，F8 切换 |
| [numbered.json](../examples/numbered.json) | 三行编号，单色走势，隐藏名称、绝对价格和持仓提示 |
| [hover.json](../examples/hover.json) | 两行迷你窗，鼠标移入时显示，35% 背景和 85% 内容不透明度 |
| [standard.json](../examples/standard.json) | 恢复常规主窗、默认透明度和全局快捷键 |
| [indices.json](../examples/indices.json) | **替换自选**为四个指数并进入四行迷你窗 |

从仓库根目录运行 `.\Deploy.ps1 -Config .\examples\numbered.json -Restart` 即可安装或更新。测试和配置校验先于安装。用 `-VerifyOnly` 可只检查、不安装。把自己的文件存在 `local/` 下，提交代码时不会跟进 Git。

## 在原版旁边再装一份

在源码目录执行以下命令。第一条仅预览。第二条会安装并启动，也可以直接执行第二条。

```powershell
.\Deploy.ps1 -Instance lilac -Config .\examples\lilac.json -VerifyOnly
.\Deploy.ps1 -Instance lilac -Config .\examples\lilac.json
```

预览在 `build\views\profile.png`。画面使用独立的模拟数据和默认偏好，不读取个人自选。编号窗遇到缓存或旧报价时，编号会变成橙色，悬停可查报价状态。以下两图分别展示正常状态和缓存状态。

<img src="images/lilac.png" width="320" alt="三行淡紫色迷你窗">　<img src="images/lilac-cache.png" width="320" alt="缓存标的编号变橙">

| 位置 | 默认版 | `-Instance lilac` |
| --- | --- | --- |
| 应用目录，相对 `%LOCALAPPDATA%` | `Programs\StockFloat` | `Programs\StockFloat.lilac` |
| 启动文件 | `StockFloat.exe` | `StockFloat.lilac.exe` |
| 自选、偏好和缓存目录 | `StockFloat` | `StockFloat.lilac` |
| 开机自启快捷方式，需手动勾选 | `StockFloat.lnk` | `StockFloat.lilac.lnk` |

- 名称由 1–24 位英文字母、数字、下划线或连字符组成，第一位为字母或数字，统一转为小写。程序从文件名识别实例，请保留安装后的文件名。两个实例可同时运行，托盘标题包含各自的名称。
- 首次安装时想复制默认版的**自选、顺序和选中项**，在安装命令后加 `-CopyWatchlist`。其他偏好、缓存和开机启动项均独立。这个选项需要默认版已有保存的设置，且目标尚无设置文件，不能与 `symbols` 同时指定。
- 更新时使用 `.\Deploy.ps1 -Instance lilac -Restart`。配置好后再更新不必重复传入 `-Config` 或 `-CopyWatchlist`。遗漏实例名会操作默认版。
- 新的独立实例默认关闭全局热键，示例文件可显式选择 F8 等按键。全局快捷键在同一桌面会冲突，遇到占用时从该实例托盘进入「偏好设置」更换。不要同时给多份程序分配 F8。

## 一次组合多个偏好

“保留我的自选，做一个浅色迷你窗，显示四只，按 F8 隐藏。看日 K，用 MACD。”

```json
{
  "light": true,
  "mini": true,
  "rows": 4,
  "hotkey": "F8",
  "daily": true,
  "indicator": "MACD",
  "hoverOnly": false,
  "numbered": false
}
```

保存为 `local\desk.json` 后运行 `.\Deploy.ps1 -Config .\local\desk.json -Restart`。配置只在显式传入时合并一次。之后仍可在窗口里修改，普通更新不会重放示例文件。

## 可用字段

字段名区分大小写。使用 JSON 的 `true`、`false` 和整数。未知键、无效类型、越界数字或重复代码会报错。

| 字段 | 取值和作用 |
| --- | --- |
| `symbols` | 1–40 个字符串，按顺序替换整份自选并选中第一只。如 `["sh000001","sz000001","510300"]`。六位代码请保留引号，校验格式不代表标的存在 |
| `mini`、`rows` | 是否启动迷你窗，同时显示 1–8 只。只数上限为当前自选数量 |
| `numbered` | 仅影响迷你窗。按自选顺序编号，重新排序会改变编号。双击后能看到真实名称 |
| `showCode` | 常规迷你窗名称下方的证券代码。持仓提示和异常状态优先，编号窗始终隐藏 |
| `showPrice` | 常规迷你窗的绝对价格。编号窗始终隐藏 |
| `showPercent` | 是否显示涨跌幅。关闭时释放的空间留给走势线 |
| `showLine` | 是否绘制迷你窗走势线。关闭后仍保留异常提醒 |
| `lineColor` | 走势线使用 `"auto"` 或 `"#RRGGBB"`，如 `"#C9B5FF"`。自动配色下常规窗跟随涨跌，编号窗使用主题色 |
| `hoverOnly` | 移出时透明，行情继续请求。手动隐藏后暂停新请求，需先用托盘或快捷键恢复 |
| `background`、`content` | 0–100 的不透明度。默认 92 和 100。调到看不见时，托盘右键进入设置还原 |
| `hotkey` | `"Ctrl+Alt+Q"`、`"Alt+Q"`、`"F8"`、`"off"`。冲突时在偏好设置中更换 |
| `pin`、`light`、`greenUp` | 置顶、浅色主题、绿涨红跌，各自独立 |
| `interval` | 盘中请求间隔秒数，1、2 或 3。实际延迟取决于数据源与网络 |
| `daily`、`indicator` | 是否显示日 K。指标选 `"MA"`、`"MACD"`、`"RSI"`、`"BOLL"` 或 `"KDJ"` |
| `signals` | 显示可选持仓参考。默认关闭。编号窗始终隐藏这项内容 |
| `openingReminder` | 开盘时显示无声圆点。开机自启需在偏好设置中单独勾选 |

以上四个 `show` 开关默认开启。图表和编号窗的示例数据均不代表实时行情。若只想在一行中保留编号和曲线，设置 `"numbered": true`、`"showPercent": false` 和 `"showLine": true` 即可。常规迷你窗如只想看名称和走势，关闭 `showCode`、`showPrice`、`showPercent`、`signals`。

## 改动超出配置表时

让 Agent 在本地分支上按 [代码入口](../AGENTS.md#需要代码改动时) 修改。例如想把编号窗右边的涨跌幅改成自定义符号，可以从 `Panes.cs` 的 `MiniRow` 入手，保留 `warn` 分支和 `State(t)` 文案。在 `tests/Preview.cs` 增加模拟情形，运行 `.\Build.ps1 -Test` 并查看 `build\views\numbered.png` 和 `numbered-cache.png`。改好后运行 `.\Deploy.ps1 -Restart`，无需手动替换程序。

## 更新、恢复与卸载

以下路径以默认版为例。独立版按上表选择对应文件夹和文件名。使用源码 ZIP 的用户可以下载新版到新目录，保留旧源码与 `local/` 个人配置，合并自己的改动后再部署。

- **更新**　先用 `git status` 检查，保留本地定制。工作区干净且能快进时可用 `git pull --ff-only`。如有冲突，请让 Agent 合并本地改动。已有 1.5 版请先右击托盘退出。公开版沿用原自选和设置路径。
- **备份**　安装目录为 `%LOCALAPPDATA%\Programs\StockFloat`。再次部署时，上一份可执行文件备份为 `StockFloat.exe.previous`。应用配置前，如果存在旧设置，最近一次备份位于 `%LOCALAPPDATA%\StockFloat\settings.xml.before-profile`。
- **恢复**　先退出程序。将当前 EXE 或设置改名留存，再将相应备份复制回 `StockFloat.exe` 或 `settings.xml`。重新打开程序。想只恢复显示可直接应用 `standard.json`。
- **卸载**　在偏好设置中关闭自启，然后从托盘退出，删除安装目录或自行保存的便携程序。自选和缓存单独保留在 `%LOCALAPPDATA%\StockFloat`，确认无需保留后再移除。源码目录也可单独保留。
