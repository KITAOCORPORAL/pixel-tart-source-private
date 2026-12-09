# 客户确认后改主变体，实际交付哪一版

**客户专用导出交付了确认时的亮版。** 摄影师随后将同一照片的暗版设为主变体，又手动只勾选另一张同名照片。首导与关窗重开后的再导都只产生一张 B，与确认亮版的普通导出对照逐像素一致。修复前的默认暗室无法让摄影师从胶片条或照片信息辨认这份确认；修复后两个位置都可核对。

## 现行交付约定

暗室用每张照片送选时的活动编辑生成 Prepared PNG，将项目、照片目标、原件摘要、编辑版本和完整配方写入送选回执。客户在网页勾选并确认时，服务锁定相册。桌面同步会校验项目、相册和每张图片，把被选中的冻结版本保存到相应暗室目标。「导入 / 导出 → 导出客户所选照片」从这些冻结版本生成照片。摄影师的手动勾选、活动版本、显式主变体和同 ID 的后续调色都各有自己的状态。普通的「导出主变体」继续使用摄影师设定的主变体。旧暗室相册缺少可核验的冻结快照时，客户专用入口会提示并停止。[既有产品约定和版本决策](../company-conflict-selection-delivery-20261202/REPORT.md) · [同步与身份核对](../../../src/RAWSelectionAssistant/ViewModels/MainViewModel.OnlineSelection.cs) · [客户专用导出](../../../src/RAWSelectionAssistant/ViewModels/ReferenceColorWorkspaceViewModel.CustomerSelection.cs)

## 界面修复与实测

2026-12-08 先 fetch。`test/company-conflict-selection-delivery-20261202` 的工作树干净，HEAD 与远端均为 `65d902c4b3544bfefb635c8637dbd33cf9355d43`。该点与先前冻结的 `a532f94316bcd31ca674c54311a790b121170ec2` 在产品和测试目录中无差异。用旧普通 EXE 重现后，在 `248c744325ddff98475bf152c90f56fe0980af65` 为默认暗室增加独立确认标记和冻结编辑详情；该修复只改显示和变更通知。用 .NET SDK 10.0.302 从此提交发布完整普通 Windows x64 Release，EXE、主 DLL、Core DLL 身份均记录在两次启动回执中。

| 操作后观察 | 旧普通版 `a532f943` | 修复普通版 `248c7443` |
| --- | --- | --- |
| 胶片条手动只勾 A，客户确认 B | 无确认标记 | 只有 B 显示「客户已确认」 |
| 激活 B 的 −1.50 EV 主变体 | 找不到确认详情 | 「文件与编辑操作 → 变体与历史 → 照片信息」显示 B 原片路径、「客户送选亮版」、+1.25 EV；详情提示含编辑 ID 及配方指纹 |
| 首次及重开后从客户菜单导出 | 各一张 B 亮版 | 各一张 B 亮版，两次的冻结配方和解码 RGB 完全一致 |

两版各用一个独立项目、素材库、回环服务和隔离桌面。产品存储准备了两张同名 `FRAME.jpg` 及初始变体，A 为红方块，B 为蓝圆。此后发送两张活动编辑、上传、发布、刷新和同步均走普通程序控件。独立无账户桌面 Chrome 读到两张实际代理图，按内容只勾 B、确认并锁定。摄影师在首导前从当前照片的变体列表选暗版并点「设主变体」，单独从普通主变体入口导出暗版对照，再手工只勾 A。重开使用相同归片项目和工作文件，直接从客户菜单再导。独立解码覆盖每张图的全部 960 × 640 个 RGB 像素。[旧版普通窗口回执](BASELINE_RESULTS.json) · [修复版普通窗口回执](DELIVERY_RESULTS.json)

| 修复版的像素核对 | 与 B 确认亮版的 RGB 平均绝对差 | 与 B 当前暗版的 RGB 平均绝对差 |
| --- | ---: | ---: |
| 客户页面显示的代理 JPEG | 0.155346 | 70.719883 |
| 首次导出的 JPEG | 0 | 70.719818 |
| 重开后再导出的 JPEG | 0 | 70.719818 |

相册 `bca657b2-95a3-465b-b7c4-f2c6c805d1ae` 锁定于 v1/r5。B 的目标为 `528e6c04-325e-4426-8b8c-d1f48b0ff717`，确认亮版为 `af1dcf69-608c-42b9-b0fb-52ab3a1c7216`，摄影师当前的暗主变体为 `e1a8dacc-fd61-4e11-a661-d7430f87c83b`。两份客户成片任务 ID 不同，解码 RGB 摘要相同，JPEG 文件的 SHA-256 均为 `5058bf9892620481ed02422ef8863dcd57565ded887e18c4d39fcacbe77cff0f`。归档、锁定记录、工作文件及导出侧车均按对应身份核对。素材库保留 A 四星、B 两星。两次修复版进程退出码均为 0，两项 2 GiB 守卫均未触发。[逐目标、逐任务和内存回执](DELIVERY_RESULTS.json)

9 项定向 WPF 用例全部通过。失败重试复用已有回归，验证导出碰到已有文件时予以保留、同 ID 的冻结定义被换掉时拒绝重试、恢复原快照后重试成功。该用例直接运行产品命令并核对回执。此次普通 EXE 与网页回放覆盖的是用户实际操作和最终 JPEG 像素；同 ID 改曝光沿用前次普通窗口实测。新增的控件回归同时检查了未确认 A、已确认 B、手工反选和切换活动照片时详情的归属。[WPF 回归](../../../tests/RAWSelectionAssistant.WpfTests/CustomerConfirmedRenderTests.cs) · [同 ID 后调色的普通窗口证据](../company-conflict-selection-delivery-20261202/PROTECTION_MUTATE.json)

## 打开与复跑

公司机直接运行 `E:\Kitao-IsolatedRuns\company-confirmed-edit-20261208\打开光镜客户交付复验（已确认亮版）.cmd`。它打开带双守卫的 `248c7443` 普通 EXE 和另一份独立演示项目。已实际通过该入口启动、看见 B 的确认标记和亮版详情并正常关窗。原验收项目的成片可直接打开 `E:\Kitao-IsolatedRuns\company-confirmed-edit-20261208\fixed01\second\FRAME_仿色.jpg`。

一次完整复跑需要 PowerShell 7、Windows x64 .NET 10 SDK、Chrome 和装有 Pillow、Playwright 的 Python。以下示例在本分支根目录执行，`$out` 指向新的公司机或本机测试目录。`$svc` 与 `$app` 分别是该目录中用于服务和程序的不同子目录。

```powershell
$app = Join-Path $out 'app'
$svc = Join-Path $out 'service'
$info = '2.3.0+' + (git rev-parse HEAD).Trim()
dotnet publish src/RAWSelectionAssistant/RAWSelectionAssistant.csproj -c Release -r win-x64 --self-contained true "-p:InformationalVersion=$info" -o $app
dotnet publish src/PixelTart.SelectionApi.Server/PixelTart.SelectionApi.Server.csproj -c Release -r win-x64 --self-contained true -o $svc
& ./docs/validation/company-confirmed-edit-20261208/replay/run.ps1 -ProductDir $app -ServiceExe (Join-Path $svc 'PixelTart.SelectionApi.Server.exe') -OutputRoot (Join-Path $out 'new-run')
```

脚本新建两张图和隔离工程，从头运行客户端与服务，最后输出脱敏 `RESULTS.json`。单命令复验中曾捕获到从「活动版已切换」到「显式主变体已保存」之间的一次自动保存。回放现等待工作文件里的主变体、配方和手动勾选都与预期相符才存证。完整复跑使用新项目 `dc9615ba-cc37-4e9e-a63d-bb38e2bfacd3` 和新相册，首导与重开再导的 JPEG 均复现了上表成片。也可在本报告目录单独执行 `python -B replay/verify.py <运行目录> <输出JSON>` 核对已有运行。[普通窗口回放](replay/run.ps1) · [解码与身份核验](replay/verify.py)

## 手机与联机拍摄

本机可用的 iOS 对端离线，Windows 未枚举到 iPhone 或 A7M4，未发现运行中的 Sony 传输程序。独立桌面 Edge 对两个原手机入口各作只读访问，选片和档期均返回 HTTP 502。原专用 HTTPS 路由仍指向配置的本机桥接，但桥接、选片后端和档期后端当时均无监听，连接被拒绝。此次未能读回两页内容或修订号。12 月 1 日用户报告的 iPhone 确认、档期保存及各自的后端记录保留为历史结果。两页 Safari 实机读回、A7M4 实体快门 → 原文件 → 正确项目仍待现场条件就绪。既有文件落盘/看守回放本轮未重跑。[本轮设备与原入口回执](DEVICE_READINESS.json) · [既有文件看守记录](../company-watch-selection-delivery-20261201/REPORT.md)
