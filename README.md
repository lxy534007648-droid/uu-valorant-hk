# UU 港服选线助手 · Valorant

**[直接下载 Windows x64 版（EXE）](https://github.com/lxy534007648-droid/uu-valorant-hk/releases/download/v3.1.2/UUHK-3.1.2-win-x64.exe)** · [版本说明与校验值](https://github.com/lxy534007648-droid/uu-valorant-hk/releases/tag/v3.1.2) · **[提交 Bug 报告](https://github.com/lxy534007648-droid/uu-valorant-hk/issues/new?template=bug_report.yml)** · [查看已有问题](https://github.com/lxy534007648-droid/uu-valorant-hk/issues)

**普通用户只需下载 `UUHK-3.1.2-win-x64.exe`，无需编译。** 请先确认已安装兼容的网易 UU 与命令行组件，登录并启用 AI 连接。将 Valorant 国际服卡片放在首页第一排，在游戏关闭时双击 EXE。程序需要管理员权限，当前版本未签名。下文的 C# 编译器仅用于自行构建。

反馈会公开显示在 GitHub Issues 中。提交前请遮住截图或日志中的账号、个人路径、IP 地址和令牌。

在 Windows 上启动网易 UU，读取本轮「中国香港」节点列表，从明确显示 **0% 丢包** 的线路中选择最低延迟节点。并列时取列表中的第一条。既可以只预览，也可以选中节点并提交加速。

**V3.1.2** · Windows x64 · C# / .NET Framework · [MIT](LICENSE)

![启动、测速、选线、确认连接和结果窗口示例](preview.png)

## 先确认兼容性

这是独立的社区工具，与网易、Riot Games 无隶属关系。它依赖指定版本的 UU 桌面界面和本机命令行组件，版本不匹配时会停止。仓库不附带 UU、游戏客户端、登录信息或第三方命令行程序。

| 项目 | 需要的条件 |
| --- | --- |
| 运行环境 | Windows x64，已测试 Windows 11。使用 .NET Framework 4.8 和 64 位 C# 编译器 |
| UU 客户端 | 已适配 6.26.2.100，构建目录为 `5266`。默认位置为 `C:\Program Files (x86)\Netease\UU` |
| 本机查询 | 在 UU 中登录并启用 AI 连接。需要兼容的网易 `uu-cli.exe`，程序会验证文件版本 |
| 游戏卡片 | 将 **Valorant 国际服** 放在 UU 首页第一排。保留默认窗口尺寸，关闭手动打开的区服选择框 |
| 运行时机 | 启动游戏之前使用。已有加速任务时不会主动断开或切换线路 |

程序会从以下位置寻找配套命令行工具，文件校验值见 [UUStatus.cs](UUStatus.cs)。

- `%APPDATA%\Netease\UU\netease-uu-booster\bin\uu-cli.exe`
- `%USERPROFILE%\.codex\skills\netease-uu-booster\bin\uu-cli.exe`

UU 主程序与启动器的路径和校验值在 [Main.cs](Main.cs) 和 [Startup.cs](Startup.cs)。如果本机版本不同，请先核对客户端和界面变化，不建议直接删除校验逻辑。

## 从源码构建

在 Windows 上下载并解压本仓库，在仓库根目录打开 PowerShell。构建不需要启动 UU，也不需要管理员权限。

```powershell
.\build.ps1
```

脚本先构建并运行 60 项离线检查。看到 `Passed 60` 后会生成 `bin\UUHK312.exe` 并输出 SHA-256。测试覆盖空闲状态、进程重启、窗口切换、空列表、区域识别、列表拼接和零丢包优先级。

**第一次建议先预览。** 下列命令会视需要打开 UU、展开列表、读取测速并复核候选，不会点击「立即加速」。

```powershell
Start-Process -FilePath .\bin\UUHK312.exe -ArgumentList '--preview'
```

确认预览结果后，直接双击 `bin\UUHK312.exe` 即可选线并加速。应用的 [清单](app.manifest) 请求管理员权限，以便与 UU 窗口交互。运行前请检查源码和构建脚本。工具不会启动游戏。

## 如何选线

1. **启动 UU**。识别正在退出的旧进程，必要时调用网易启动器。并行进行本机只读查询和列表读取。
2. **节点测速**。验证游戏和区服，通过 Windows 窗口消息与 UU 交互。展开本轮列表，检查相邻页面重叠、行间距和末尾标志。若首屏持续为空，最多重开一次本轮打开的节点页。
3. **选择最优**。只采用可识别的香港节点、正延迟和明确的 0% 丢包值。重新定位目标，复核节点名称、模式、延迟和丢包。无法确认客户端空闲或发现游戏已启动时停止。
4. **确认连接**。发送一次加速请求，并查询实际的加速状态、节点名和质量指标。状态超时时不会重复提交，请在 UU 中确认当前连接。

窗口显示已读条数、目前最低延迟和运行时间。进度条按阶段推进，UU 没有预先提供列表总数。选择「收起」后任务继续运行，点击托盘图标可以恢复。应用读取光标位置并临时调整 UU 自身的窗口位置，不移动物理鼠标。冷启动时仍可能看到 UU 的窗口。

## 数据来源和限制

- 选择依据是当前账号本轮可以展开的列表和 UU 显示的测速值。实际节点 ID 只在连接后从 UU 状态中读取。网络质量可能随时变化，测速时显示 0% 丢包不保证全程无丢包。
- 这是依赖界面布局的自动化工具。分辨率、显示缩放、客户端更新和额外弹窗都可能影响识别。运行用时取决于列表长度与网络响应。
- 只调用本机 UU 的 `doctor` 和 `status --all` 查询。工具不读取登录密码、进程内存或抓包记录。
- 最近一次进度保存在 `%LOCALAPPDATA%\UUHKSelector\V3\最近一次.txt`。每次运行另建目录保存记录，成功读取完整列表后写入 `本次候选.tsv`。预览和异常诊断可能保存节点页的局部图像。**公开反馈前请移除个人路径、账号信息和其他隐私内容。**

## 源码导航

| 文件 | 作用 |
| --- | --- |
| [Main.cs](Main.cs)、[Win.cs](Win.cs) | 入口、窗口操作、选线、连接复核 |
| [Startup.cs](Startup.cs)、[Gate.cs](Gate.cs)、[UUStatus.cs](UUStatus.cs) | 客户端启动、进程核对、只读状态查询 |
| [Scanner.cs](Scanner.cs)、[Reader.cs](Reader.cs) | 列表展开、翻页、字段识别和目标定位 |
| [Calibration.cs](Calibration.cs)、`hkread.dat` | 识别用的局部灰度特征，公开版不需要原始窗口截图 |
| [Gauge.cs](Gauge.cs) | 进度窗口与系统托盘 |
| [Tests.cs](Tests.cs) | 以合成样本执行的离线测试 |

`hkread.dat` 按顺序存放 32 条局部特征。每条包含 .NET 二进制字符串键名、四个小端 Int32 数值（横坐标、纵坐标、宽、高），随后是按行排列的归一化灰度字节，长度为宽乘高。读取逻辑见 `Reader.cs` 中的 `InitTags`。维护时请先验证游戏、区服、节点行与确认按钮，再测试预览模式。

## 许可

项目代码采用 [MIT 许可证](LICENSE)。第三方软件、商标及相关权利归各自权利人所有。
