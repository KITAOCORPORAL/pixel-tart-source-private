# 在完整诊断版照片页复跑局部擦除

Windows x64、PowerShell 7、.NET 10 SDK 和带 Pillow、NumPy 的 Python 可运行此例。脚本从仓内 `../exe/NativeWindow.cs` 编译窗口驱动，并用同目录 `desktop.py` 创建独立 Windows 桌面。三个产品进程分别生成对照、绘制与撤销重做、重开导出，均使用私有数据目录与两项 2 GiB 守卫。每次传入新的输出目录。

在仓库根目录执行以下命令，从当前源码构建完整诊断版并运行。脚本开启 `WholeAppDiagnosticBuild`，关闭 `ExposureBrushCandidateBuild` 和 `PhotographerTrialBuild`。

```powershell
$runner = './docs/validation/company-darkroom-brush-shapes-20261208/erase-exe/run.ps1'
& $runner -RunRoot "$env:TEMP/guangjing-erase-rebuilt-001" -Dotnet 'dotnet.exe'
```

公司机原已验完整诊断版位于下列目录。传入 `-DiagnosticDir` 后，脚本从历史 [ERASE_RESULTS.json](ERASE_RESULTS.json) 读取三项 SHA-256，核对 EXE、主 DLL、Core DLL 后才启动。两种模式都在结束后复核三项哈希，并检查每次普通进程的窗口标题、目标、输出身份和守卫退出回执。

```powershell
$pinned = 'E:\Kitao-IsolatedRuns\company-brush-shapes-masks-20261208\entrypoint\WholeAppDiagnosticBuild\bin\RAWSelectionAssistant\release_win-x64'
& $runner -RunRoot "$env:TEMP/guangjing-erase-pinned-001" -DiagnosticDir $pinned -Dotnet 'dotnet.exe'
```

在新目录查看 `ERASE_RESULTS.json`，成片在 `control-reopen/FRAME_仿色.jpg`。`build-identity.json` 记录本次实际读取的哈希。重新构建可产生不同的 Core DLL 哈希。不同回放会生成新的隔离项目、照片与变体 ID，同一回放内这些身份以及撤销、重做和重开状态都必须一致。

[仓内驱动重验结果](REPLAY_RESULTS.json) 包含固定包和源码复建各一次的实际身份、输出回执摘要和三个进程的退出记录。两轮的五份 JPEG 及其解码 RGB 哈希均与原归档一致。
