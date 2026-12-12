# Windows 双击测试入口

验证完成后用同一 Windows 账户安装快捷方式。光镜、服务和本轮隔离项目都放在同一个运行根目录下。选片服务的所有者凭证保持为本机 DPAPI 文件，入口只开启普通光镜窗口和本机回环服务。

从仓库根目录在 PowerShell 7 中执行。`ProductDir`、`ServiceDir` 为运行根下的相对目录；`Case` 指向完成三类导出的隔离项目；`DeliveryResult` 指向该项目的真实回读结果。安装本身不启动光镜或服务。安装前另以本轮构建及进程映像回执核对普通 Release 与实际验收包一致；产品版本号本身不证明源码身份。

```powershell
$runRoot = '<本轮独立运行根>'
$case = Join-Path $runRoot '<已验项目目录>'
$python = '<本机含 psutil 的 Python 3.11+ 或 venv Scripts/python.exe>'
$entry = 'docs/validation/home-selection-delivery-20261212/entry'
$link = '打开光镜送选与交付测试.lnk'
& "$entry/install.ps1" -ManualMixedRaw -RunRoot $runRoot -Case $case `
    -DeliveryResult (Join-Path $case 'DELIVERY.json') `
    -ProductDir ordinary-published -ServiceDir selection-service `
    -Python $python -ShortcutFileName $link
```

安装检查 `DELIVERY.json` 中的 `second`、`reopen-main` 和 `a-control` 三份成片、各自目标与变体的身份和文件摘要。`-ManualMixedRaw` 表示本轮「仅手选 A、客户确认 B、B 已改暗」的交付验收模式，不表示已经验证 Sony 特殊编码。端口与服务实例读取已验项目的 `private/service-profile.json`，不新建相册，不改写确认结果。

相同机器连续双击两次时，入口将尝试复用同一已打开的窗口和同一个服务。入口只打开普通光镜程序，不打开浏览器、网页预览或资源管理器；需要客户页时复制产品显示的 URL，在系统默认 Chrome 中手工打开。关闭普通窗口后入口会关闭它自己启动的隔离服务。入口的启动、复用和退出记录保存在对应运行根的 `entry` 目录。

优先使用普通自包含 Windows x64 Release 的 `PixelTart.SelectionApi.Server.exe`，包含 `wwwroot` 和发布的运行时文件。框架依赖版服务要求本机有兼容的 .NET 10、ASP.NET Core 和 Windows Desktop 运行时。

如需运行双击复用验证器，在同一账户下指定一个尚不存在的输出目录。它会在隔离的非输入 Windows 桌面中启动普通窗口，读取原生控件，连续打开快捷方式两次后通过可见关闭按钮退出；不调用浏览器。此步骤会实际启动应用及服务，应在交付验收成功后执行。

```powershell
& "$entry/smoke.ps1" -RunRoot $runRoot -OutputRoot $newSmokeDirectory -ShortcutFileName $link
```

快捷方式安装后的实际双击、窗口复用、三类成片及退出守卫结果，见本轮主报告；仅脚本解析和构建通过不能代替这些验收。
