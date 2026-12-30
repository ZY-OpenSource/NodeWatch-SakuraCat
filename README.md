# NodeWatch SakuraCat

一个独立的 Windows 托盘工具，通过本机 Clash / Mihomo 兼容接口管理当前模式对应的策略组。项目与樱花猫运营方无关联。

0.1.1 已在 Windows 樱花猫 1.6.2 全局模式下验证节点读取和测速。全局模式使用 GLOBAL，若它指向「节点选择」则跟随该组。规则模式使用「节点选择」，其他模式跳过。旧版 0.1.0 只支持「节点选择」，全局模式请使用新版。

[下载最新版 Windows 压缩包](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/latest/download/NodeWatch-SakuraCat-Windows.zip) · [版本说明与校验值](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/latest) · [历史版本](#历史版本)

---

<h2 align="center">特别鸣谢</h2>

<p align="center">
  <a href="https://github.com/Zt-4"><img src="https://avatars.githubusercontent.com/u/177910803?v=4&amp;s=240" width="120" height="120" alt="Zt-4 的 GitHub 头像"></a>
</p>

<h3 align="center"><a href="https://github.com/Zt-4">@Zt-4</a> · 项目共建者</h3>

<p align="center">
  感谢你参与 NodeWatch SakuraCat 的早期试用与建设。<br>
  你提出的宝贵意见推动了控制端口自动识别功能的实现，<br>
  让新用户省去了查找和填写控制端口的步骤。
</p>

---

## 更新提醒

从 v0.1.5 起，程序在启动联网后检查 GitHub 最新正式版，之后每 24 小时检查一次。即使暂停节点监测或收至托盘也会检查。连接失败时一小时后重试，不影响节点监测。主界面和托盘菜单均可点「检查更新」。

发现新版时，弹窗会显示简短的更新内容。可点「前往 GitHub 下载」打开发布页，或点「稍后提醒」等下次启动或定时检查。点「跳过此版本」后该版本不再自动提醒，手动检查仍可查看。检查只向项目的 GitHub 公共接口请求版本信息，不发送控制密钥、节点名单或订阅地址。

**v0.1.4 及更早版本如何升级到最新版**

1. [下载最新版 Windows 压缩包](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/latest/download/NodeWatch-SakuraCat-Windows.zip)，无需逐版升级。
2. 保持旧版运行，将压缩包完整解压到另一个文件夹，双击其中的 `NodeWatchSakura.exe`。
3. 核对弹窗中的版本号和原安装位置，点击「是」。重启后，在标题栏确认版本号。

如果没有出现升级确认框，请从系统托盘右键退出 NodeWatch，将解压后的 `NodeWatchSakura.exe` 和 `NodeWatchSakura.exe.config` 复制到原安装目录，替换同名文件后重新启动。

升级后将保留原有设置和节点名单，无需重新配置。

## v0.2.0 监测面板

顶部显示当前节点、延迟、可用数量和测速进度。右上角可切换深色或浅色，程序会记住选择。测速时操作按钮暂时禁用。自动监测期间，先暂停再调整名单或手动检测。

节点延迟不超过 150 ms 显示绿色，151 至 300 ms 显示橙色，超过 300 ms 或超时显示红色。灰色横线表示尚无结果。只有明确超时才可能触发切换。

展开「高级设置」可查看控制端口和掩码密钥。手填到期时间按本机时间输入，例如 2027-01-30 18:00，点击「保存」生效。

## 首次运行

1. 将 Windows 压缩包解压到固定目录。运行环境为 Windows 10 / 11 和 .NET Framework 4.8。
2. 启动客户端，在当前模式下选一个非香港的具体节点。
3. 打开 NodeWatchSakura.exe 即可。程序自动识别控制接口、读取节点并启动监测。
4. 首次使用默认开启「登录时启动」，取消后不会自动重新开启。升级保留原设置。可暂停后调整名单或单次测速。关闭窗口会收至托盘。

详见 [使用说明](使用说明.txt)。

## 自动检测

首次打开即自动检测控制端口和密钥，读取节点后开始监测。未联网时等待联网，控制接口未就绪时每 15 秒重试，面板显示重试次数，「运行记录」顶部自动显示进程名、关联端口和接口验证结果。连接失败时可单独截图诊断区域，无需打开高级设置。连接后每 5 分钟检测一次。密钥以圆点显示。

点「暂停监测」后，即使退出再打开也保持暂停。点「启动监测」恢复。升级时保留原有监测名单和运行中的手填设置。旧版未运行且没有保存名单时按首次使用处理，已有名单并停止监测时保留暂停状态。

如需手动配置，先暂停，再填写控制端口和密钥，点「读取节点」核对后启动监测。要恢复自动识别，暂停后点「自动检测」，成功后启动监测。

按当前 Windows 会话中的樱花猫进程、子进程和已有本机连接定位控制接口。尝试读取启动参数和指定的 YAML 配置，也检查 SakuraCat 应用数据目录下的常见配置。仅向与配置对应的进程所监听的本机端口发送该配置的密钥。找不到匹配配置时，若关联端口不超过 12 个，则尝试免密读取。无法确认唯一接口、认证失败或无法读取节点时保留原设置。检测本身不切换节点，不修改客户端配置。密钥由 Windows DPAPI 按当前用户加密保存，请勿分享密钥或配置文件。

客户端使用不同进程名、受限服务、加密配置或仅在内存保存密钥时，可能需要手动填写。已在 Windows 樱花猫全局模式下实测自动识别免密端口和读取节点。带密钥的配置解析和认证通过模拟测试，尚未在需要密钥的客户端实测。

## 切换规则

每 5 分钟检测一轮。当前节点正常时保持连接，即使其他节点更快。池内当前节点测试返回超时、HTTP 504 或延迟 0 时，按本轮实测延迟选择最快的可用候选。控制接口异常、无可用节点、节点列表变化或用户在检测期间手动切换时跳过切换。

- 香港节点按名称过滤，不能保证出口实际位置。自动策略组不参加测速。池外选择保留。
- 仅尝试更新可识别的关联 HTTP 代理集合。没有此能力时使用客户端已有列表。
- 程序仅向 127.0.0.1 发送控制请求，委托客户端通过节点访问 https://www.gstatic.com/generate_204 测速。请先核对本地控制服务归属。
- 配置、名单、备份和日志保存在当前用户的 %LOCALAPPDATA%\\NodeWatchSakura 下。密钥由 Windows DPAPI 按用户加密。日志含节点名，提交问题前请脱敏，勿上传密钥或订阅地址。

## 构建与检查

安装 .NET 8 SDK，Windows 推荐安装 .NET Framework 4.8 Developer Pack。在项目根目录执行

```powershell
dotnet build NodeWatchSakura.csproj -c Release
dotnet run --project tests/Check.csproj -c Release
```

构建输出位于 bin/Release/net48。测试使用内存模拟控制接口和独立的 .NET 8 JSON 适配器，覆盖节点筛选、超时判断、刷新及切换确认，不接触真实节点。测试不覆盖 Windows 界面、DPAPI 和实际客户端。

App.cs 管理窗口、托盘和检测周期。Core.cs 包含筛选、切换策略与控制接口。Json.cs 提供 .NET Framework 的序列化适配。

## 许可证

[MIT](LICENSE)，允许使用、修改和再分发，分发时请保留版权与许可声明。

## 桌面提醒

自动监测仅在以下三种情况下弹窗，20 秒后关闭。持续异常在本次运行中不重复提醒。
1. 套餐已到期。可勾选「手填到期时间」并保存，按本机时间判断，续费后请更新或取消勾选并保存。手填时间优先。
2. 套餐已用尽。总流量大于零且上传与下载合计达到总量时触发。
3. 所有节点均不可用。监测名单内每一个节点都明确超时才触发，有未知结果就跳过。

自动判断套餐状态需要唯一关联订阅提供 subscriptionInfo 数据。未提供或节点列表无法读取时，不推断套餐状态。可在运行记录查看数据缺失提示。
运行 NodeWatchSakura.exe --demo 可以单独预览三种模拟提醒，不连接客户端。


## 历史版本

点击版本号查看发布说明和 SHA-256 校验值，或直接下载对应的 Windows 压缩包。

| 版本 | 主要变化 | 下载 |
| --- | --- | --- |
| [v0.2.5](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.2.5) | 运行记录顶部新增自动诊断，显示进程、关联端口和接口验证结果。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.2.5/NodeWatch-SakuraCat-Windows.zip) |
| [v0.2.4](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.2.4) | 支持识别以 com.sakuracat. 开头的单段和多段客户端进程名。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.2.4/NodeWatch-SakuraCat-Windows.zip) |
| [v0.2.3](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.2.3) | 支持识别 com.sakuracat.app.exe，解决部分客户端已启动却未被识别的问题。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.2.3/NodeWatch-SakuraCat-Windows.zip) |
| [v0.2.2](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.2.2) | 改进樱花猫自动识别和上次端口验证，显示连接失败原因与重试次数。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.2.2/NodeWatch-SakuraCat-Windows.zip) |
| [v0.2.1](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.2.1) | 打开新版时可确认升级，自动备份原文件并重启。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.2.1/NodeWatch-SakuraCat-Windows.zip) |
| [v0.2.0](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.2.0) | 新版监测面板支持深浅主题、实时进度和延迟分色，首次使用默认开启登录启动。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.2.0/NodeWatch-SakuraCat-Windows.zip) |
| [v0.1.5](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.1.5) | 首次打开自动监测，连接失败自动重试，记住暂停状态，升级弹窗显示更新摘要。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.1.5/NodeWatch-SakuraCat-Windows.zip) |
| [v0.1.4](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.1.4) | 自动识别控制端口和密钥。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.1.4/NodeWatch-SakuraCat-Windows.zip) |
| [v0.1.3](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.1.3) | 新增套餐到期、流量用尽和全部节点超时提醒。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.1.3/NodeWatch-SakuraCat-Windows.zip) |
| [v0.1.2](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.1.2) | 用地区代码替代无法正常显示的国旗。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.1.2/NodeWatch-SakuraCat-Windows.zip) |
| [v0.1.1](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.1.1) | 修正全局模式的策略组选择，切换前后核对节点。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.1.1/NodeWatch-SakuraCat-Windows.zip) |
| [v0.1.0](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/tag/v0.1.0) | 首次发布，支持节点测速和超时切换，仅支持「节点选择」组。 | [Windows ZIP](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/download/v0.1.0/NodeWatch-SakuraCat-Windows.zip) |
