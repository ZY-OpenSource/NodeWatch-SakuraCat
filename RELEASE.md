本次更新：改进樱花猫自动识别，连接失败时显示原因和重试次数。

[下载最新版 Windows 压缩包](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/latest/download/NodeWatch-SakuraCat-Windows.zip) · [版本说明与校验值](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/latest/download/SHA256SUMS.txt) · [历史版本](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat#历史版本)

解压后运行 NodeWatchSakura.exe。适用于 Windows 10 / 11 和 .NET Framework 4.8。

**如何升级到最新版（含 v0.1.4 及更早版本）**

1. [下载最新版 Windows 压缩包](https://github.com/ZY-OpenSource/NodeWatch-SakuraCat/releases/latest/download/NodeWatch-SakuraCat-Windows.zip)，无需逐版升级。
2. 保持旧版运行，将压缩包完整解压到另一个文件夹，双击其中的 `NodeWatchSakura.exe`。
3. 核对弹窗中的版本号和原安装位置，点击「是」。重启后，在标题栏确认版本号。

如果没有出现升级确认框，请从系统托盘右键退出 NodeWatch，将解压后的 `NodeWatchSakura.exe` 和 `NodeWatchSakura.exe.config` 复制到原安装目录，替换同名文件后重新启动。

升级后将保留原有设置和节点名单，无需重新配置。

## v0.2.2 自动识别与重试

支持识别文件名带版本号或副本编号的樱花猫客户端。自动检测时，如果能确认上次使用的端口仍属于客户端或其核心进程，程序会尝试重新验证该接口。

连接失败时，面板显示重试次数，运行记录会区分未识别到进程、接口冲突和端口变化等情况。连接恢复后自动继续监测。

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
