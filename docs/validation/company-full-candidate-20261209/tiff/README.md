# 集成普通版的实 TIFF 与 WPF 回归

被测产品版本为 `2.3.0+18ec6035dd7a7b004584d38f27a416aa79bcaaa1`。实测启动该发布目录中的普通 `KitaoPhotoSelector.exe`，在独立项目中恢复单张授权 TIFF。程序启动时核对 EXE、主 DLL、Core 三个文件的摘要。独立桌面的定向鼠标/键盘输入操纵普通窗口；只读 WPF 观察器采样绘图层。采样不代表现场鼠标手感或显示器色彩。[构建身份](BUILD_IDENTITY.json) · [实图回执](TIFF_RESULTS.json)

本轮在适应倍率 0.124355 下获取原片、调整后和左右对比三组实绘样本，再在 100% 下独立获取两个全尺寸图层及三组拖动前后的 13 个检查点。每组取六处 RGB，并在同一版、同倍率、同坐标的独立单图上复核。按下、持按、松开和空移均检查捕获，平移保持 (0,0)。守卫监测私有字节和系统工作集高水位，阈值各为 2 GiB，直至正常退出。

从本目录用 PowerShell 运行以下命令。`$AuthorizedTiff` 和 `$SingleTargetWorkfile` 分别指向已授权的 TIFF 和冻结单目标工作文件；`$FreshRun` 指向尚不存在的目录。`$CandidateDir` 指向所核对集成候选的发布目录，`$Dotnet` 指向 .NET 10 Windows Desktop SDK。

```powershell
& ..\..\company-darkroom-tiff-split-20261209\exe\run.ps1 -CaptureFit -RunRoot $FreshRun -CandidateDir $CandidateDir -BuildIdentity .\BUILD_IDENTITY.json -Tiff $AuthorizedTiff -SingleTargetWorkfile $SingleTargetWorkfile -Dotnet $Dotnet
```

WPF 测试使用同一源码的普通 Release 配置，每个测试类在独立进程中运行。分割线 1/1、客户确认渲染 4/4、已确认选片 5/5。`WPF_RESULTS.json` 记录 SDK 版本、每项测试名及 TRX 摘要。复跑可在仓库根目录对 `tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj` 执行 `dotnet test -c Release -r win-x64 --filter FullyQualifiedName~<类名> --artifacts-path <独立路径>`，每次使用独立的 `PIXEL_TART_ISOLATED_RUNTIME_ROOT`，并设置 `PIXEL_TART_ISOLATED_RUNTIME=1`。[WPF 回执](WPF_RESULTS.json)
