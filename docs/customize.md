# 按自己的习惯定制

普通用户可以从托盘右键打开「偏好设置」。想批量设置或让 Agent 帮你改，可以用一个 UTF-8 JSON 文件。每次只改文件中列出的内容。省略 `symbols` 即可保留当前自选和选中项。

## 选一个起点

| 预设 | 效果 |
| --- | --- |
| [numbered.json](../examples/numbered.json) | 三行编号，单色走势，隐藏名称、绝对价格和持仓提示 |
| [hover.json](../examples/hover.json) | 两行迷你窗，鼠标移入时显示，35% 背景和 85% 内容不透明度 |
| [standard.json](../examples/standard.json) | 恢复常规主窗、默认透明度和全局快捷键 |
| [indices.json](../examples/indices.json) | **替换自选**为四个指数并进入四行迷你窗 |

从仓库根目录运行 `.\Deploy.ps1 -Config .\examples\numbered.json -Restart` 即可安装或更新。测试和配置校验先于安装。用 `-VerifyOnly` 可只检查、不安装。把自己的文件存在 `local/` 下，提交代码时不会跟进 Git。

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
| `hoverOnly` | 移出时透明，行情继续请求。手动隐藏后暂停新请求，需先用托盘或快捷键恢复 |
| `background`、`content` | 0–100 的不透明度。默认 92 和 100。调到看不见时，托盘右键进入设置还原 |
| `hotkey` | `"Ctrl+Alt+Q"`、`"Alt+Q"`、`"F8"`、`"off"`。冲突时在偏好设置中更换 |
| `pin`、`light`、`greenUp` | 置顶、浅色主题、绿涨红跌，各自独立 |
| `interval` | 盘中请求间隔秒数，1、2 或 3。实际延迟取决于数据源与网络 |
| `daily`、`indicator` | 是否显示日 K。指标选 `"MA"`、`"MACD"`、`"RSI"`、`"BOLL"` 或 `"KDJ"` |
| `signals` | 显示可选持仓参考。默认关闭。编号窗始终隐藏这项内容 |
| `openingReminder` | 开盘时显示无声圆点。开机自启需在偏好设置中单独勾选 |

## 改动超出配置表时

让 Agent 在本地分支上按 [代码入口](../AGENTS.md#需要代码改动时) 修改。例如想把编号窗右边的涨跌幅改成自定义符号，可以从 `Panes.cs` 的 `MiniRow` 入手，保留 `warn` 分支和 `State(t)` 文案。在 `tests/Preview.cs` 增加模拟情形，运行 `.\Build.ps1 -Test` 并查看 `build\views\numbered.png` 和 `numbered-cache.png`。改好后运行 `.\Deploy.ps1 -Restart`，无需手动替换程序。

## 更新、恢复与卸载

- **更新**　先用 `git status` 检查，保留本地定制。工作区干净且能快进时可用 `git pull --ff-only`。如有冲突，请让 Agent 合并本地改动。已有 1.5 版请先右击托盘退出。公开版沿用原自选和设置路径。
- **备份**　安装目录为 `%LOCALAPPDATA%\Programs\StockFloat`。再次部署时，上一份可执行文件备份为 `StockFloat.exe.previous`。应用配置前，如果存在旧设置，最近一次备份位于 `%LOCALAPPDATA%\StockFloat\settings.xml.before-profile`。
- **恢复**　先退出程序。将当前 EXE 或设置改名留存，再将相应备份复制回 `StockFloat.exe` 或 `settings.xml`。重新打开程序。想只恢复显示可直接应用 `standard.json`。
- **卸载**　在偏好设置中关闭自启，然后从托盘退出，删除安装目录或自行保存的便携程序。自选和缓存单独保留在 `%LOCALAPPDATA%\StockFloat`，确认无需保留后再移除。源码目录也可单独保留。
