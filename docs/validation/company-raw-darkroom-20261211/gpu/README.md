# 普通产品的 Match V4 GPU 回退与 HDR 边界

`MatchV4Beta` 有生产调用。普通版照片页「帮助与诊断 → 旧版工作区」，在「高级 → 匹配引擎」显式选择 Beta，随后可选 Auto / Cpu。默认引擎仍是 Stable。入口绑定到实际 `TetherReferenceModeViewModel`；Beta 要求冻结的高精度 RAW、一个可读取的参考与受支持的调整栈。`App` 装配 `MatchV4BackendResolver`，由它连接 ComputeSharp DX12 及 CPU 执行器。`RawExport` 也对适用的冻结 RAW 使用该执行器。这次检查了 XAML、条件与绑定，并直接调用产品装配和会话；没有启动窗口点选。[默认页切换按钮](../../../../src/RAWSelectionAssistant/Views/PhotoGradePageView.xaml) · [旧工作区引擎与执行模式](../../../../src/RAWSelectionAssistant/Views/ReferenceColorWorkspaceView.xaml) · [产品装配](../../../../src/RAWSelectionAssistant/Services/MatchV4BackendResolver.cs) · [导出分支](../../../../src/RAWSelectionAssistant/ViewModels/ReferenceColorWorkspaceViewModel.RawExport.cs)

## 实测

使用既有 CC0 A7S `small-control/FRAME.ARW` 作目标、独立的 A7 IV `A/FRAME.ARW` 作参考，直接解码原件。目标冻结主图 2784 × 1872，16 位编码 sRGB；参考通过产品 RAW 解码器生成 320 边长参考缓冲。将 320 × 215 的目标预览交给实际 `MatchV4ProductSession`。CPU 与 GPU 比较统一使用相同输入、强度 0.72、相同保护参数、方向与处理代次。这条产品 RAW 路径规定的工作域是编码 sRGB，因而同域 CPU 是这里的基线。[产品解码条件](../../../../src/RAWSelectionAssistant.Core/Services/Projects/RawMatchTiff16ProductPipeline.cs) · [原片许可与复取](../../company-sony-raw-delivery-20261209/samples/README.md)

| 情况 | 实际结果 |
| --- | --- |
| GTX 1650 / 驱动 572.70 / DX12，Auto 分析和执行 | 适配器建立、设备自检及 GPU 分析/像素均成功。对同一冻结变换的 CPU 结果，最大 RGB32F 通道差 `1.3709068298e−6`（x=38，y=42），平均 `1.1373094483e−7`，P99 `5.9604644775e−7`，非有限值 0。 |
| Auto 与从头独立分析并执行的 Cpu | 最大差 `1.3709068298e−6`，平均 `1.1373931401e−7`，P99 `5.9604644775e−7`。 |
| 注入 GPU 不可用 / 派发异常 / 显存分配异常 | 从现有 `IMatchV4PixelBackend` 测试缝分别触发 `BackendUnavailable`、`ExecutionFailure`、`OutOfMemory`。三次均返回 CPU 回退，生成 ID、变换标识、方向保持，全部 206,400 个通道与同一变换的 CPU 基线逐位一致。第一次没有派发，后两次各派发一次。真实硬件成功路径单独测量，未模拟显示驱动重置或人为耗尽系统显存。 |

复用项目既有 `ClosureMetrics.Compare` 的绝对误差门槛：均值 ≤ `1e−5`，P95 ≤ `3e−5`，P99 ≤ `5e−5`，最大值 ≤ `1e−4`。回执含两种独立比较、三种回退的结果摘要和参考/目标原件摘要。[数值回执](RESULTS.json)

## 工作空间与 HDR

冻结目标要求 16 位编码 sRGB，像素执行器对 sRGB 解码后进入 Oklab。会话还核对预览与主图的空间、方向。实际传入标签与冻结主图不符的 Linear sRGB、Linear ProPhoto D50、ACEScg、scRGB 和 Rec.2100 PQ 时，均在进入 GPU 之前得到产品的域不匹配异常。Linear sRGB、ProPhoto D50、ACEScg 的色适应和数学转换另有[三空间 CPU 数值回执](../color/README.md)，没有为它们构造 GPU 后端。[会话检查](../../../../src/RAWSelectionAssistant.Core/Services/Projects/MatchV4ProductSession.cs) · [现有执行及回退](../../../../src/RAWSelectionAssistant.Core/Services/Projects/MatchV4PixelExecutor.cs)

就现行普通应用代码，色彩管理窗口提供「显式 SDR 显示 ICC 转换」，工具提示载明 HDR/系统 ACM 未验证。`ColorStudioBitmapRenderer` 的 WPF scRGB 浮点中间缓冲在处理前转成编码 sRGB；「HDR 影调」是高光、阴影、白场与黑场参数组。源码审查没有找到独立 PQ/HLG 显示输出、HDR 交换链或 HDR 预览切换的产品分支。故本次 HDR 屏幕呈现及其他工作空间的 GPU 比较均列为后续，无显示实机结论。[显示 ICC 开关](../../../../src/RAWSelectionAssistant/Views/PhotoGradePageView.ColorManagement.cs) · [WPF 中间缓冲](../../../../src/RAWSelectionAssistant/Services/ColorStudioBitmapRenderer.cs) · [工具目录](../../../../src/RAWSelectionAssistant.Core/Services/Projects/ColorStudioToolCatalog.cs)

## 上游与复跑

RapidRAW 固定源码 `3e221af2` 的公开说明记录了 GPU 解码失败后 CPU 再试、手选 CPU 和独立 HDR 预览。查阅同修订 AGPL-3.0 许可；仅据公开场景选取光镜相应的故障回退和独立 CPU 对照。上游 RAW 解码回退与本产品的 Match V4 像素回退处于不同阶段。未移植上游代码、模型或着色器。[上游行为](https://github.com/CyberTimon/RapidRAW/blob/3e221af2f5a0701820e18733bad52c2ad2705842/README.md) · [固定许可](https://github.com/CyberTimon/RapidRAW/blob/3e221af2f5a0701820e18733bad52c2ad2705842/LICENSE)

Windows x64、.NET SDK 10.0.302。在本目录运行，`$out` 指向新建的外部目录，`$source`、`$reference` 分别指向上面两份公开 ARW 原件。保留源产品 `4eaa1152` 的独立 Git 归档再次构建实测，排除并行开发的解码改动。若要重现这份 GPU 成功结果，需要可用的 DX12 硬件，请核对回执的 `analysisBackend` 及相应 `rows[].backend`。

```powershell
& $sdk build ./GpuProbe.csproj -c Release --artifacts-path "$out/artifacts" --nologo
if ($LASTEXITCODE) { throw 'GPU parity probe build failed.' }
& $sdk "$out/artifacts/bin/GpuProbe/release/GpuProbe.dll" $source $reference "$out/RESULTS.json"
if ($LASTEXITCODE) { throw 'GPU / CPU comparison failed.' }
```
