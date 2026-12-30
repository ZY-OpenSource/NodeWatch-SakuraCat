# NodeWatch SakuraCat

一个独立的 Windows 托盘工具，通过本机 Clash / Mihomo 兼容接口管理当前模式对应的策略组。项目与樱花猫运营方无关联。

0.1.1 已在 Windows 樱花猫 1.6.2 全局模式下验证节点读取和测速。全局模式使用 GLOBAL，若它指向「节点选择」则跟随该组。规则模式使用「节点选择」，其他模式跳过。旧版 0.1.0 只支持「节点选择」，全局模式请使用新版。

[下载 Windows 压缩包](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/latest/download/NodeWatch-SakuraCat-Windows.zip) · [版本说明与校验值](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/latest)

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

## 首次运行

1. 将 Windows 压缩包解压到固定目录。运行环境为 Windows 10 / 11 和 .NET Framework 4.8。
2. 启动客户端，在当前模式下选一个非香港的具体节点。
3. 打开 NodeWatchSakura.exe，首次启动自动检测控制端口和密钥。旧版已保存手填设置时，点「自动检测」启用。
4. 核对当前节点和名单。识别失败可手填控制端口和密钥，点「读取节点」。9090 仅为示例，不能填 HTTP 或 SOCKS 代理端口。
5. 点「只测速一次」检查结果。想缩小范围时，取消「全部非香港节点」并勾选节点，保存名单。
6. 点「启动监测」。需要自动启动时勾选「登录时启动」，客户端自身也需要设置自启。关闭窗口会收至托盘。

详见 [使用说明](使用说明.txt)。

## 自动检测

0.1.4 支持自动检测本机控制端口和密钥。首次启动或暂停后点「自动检测」，成功时显示节点和端口，密钥以圆点显示。旧版手填设置默认保留。自动模式在下次启动及每轮监测时重新识别。手动修改端口或密钥并成功读取节点后改用手填设置。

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
