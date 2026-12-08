# 暗室笔迹转折、自交、重叠与局部擦除

2026-12-08。四种笔迹均符合现有 V1 蒙版语义。衣领转折从冻结的普通 Windows 画笔候选导出，局部擦除从带完整局部蒙版工具的诊断版窗口导出。两例在保存、撤销、重做、正常退出和重开后都保留了同一照片、变体及全部笔迹。此次增量为可复跑回放、针对性回归和结果记录。

`test/company-darkroom-brush-first-stroke-20261203` fetch 后本地与远端同在 `5ed4a5dfc1f90b6d9bf6f2fa7ea78212e8c41d49`，工作树干净。该提交与冻结普通候选 `5b0966b2b53a48f0adf23095015832ee3ecbc5c3` 的产品源码一致。上次的大 JPEG 三轮及预览时序继续采用原记录。本次输入为上次使用的 960 × 640 合成 JPEG，摘要为 `f225f458908648a1c17925cbb9cd96988a43b24e15a94678c9231e3dcee2e507`。[现场与独立直线研究](../company-darkroom-brush-field-20261207/REPORT.md) · [大图与时序](../company-darkroom-brush-preview-sync-20261203/REPORT.md) · [四类坐标与探针](replay/SHAPES.json)

## 同一输入上的蒙版与曝光

V1 对一笔中的每个位置取到整条折线的最近距离。内半径以内有平顶，随后线性羽化至零。跨笔按书写次序向密度上限累积。擦除按已有覆盖乘以 `1 − 羽化覆盖 × 流量`。本例外半径是短边的 0.08，即 51.2 个源像素，羽化 0.5、流量 0.5、密度 1。主测试的曝光为 +1.40 EV。直线对照先由冻结 Core 复算，结果与上次整幅摘要相同。Blender 样条的中心线衰减继续按上次的独立研究解释。[V1 实现](../../../src/RAWSelectionAssistant.Core/Services/Projects/StudioLayerComposite.cs) · [既有流量、羽化和擦除测试](../../../tests/RAWSelectionAssistant.Tests/R53LocalCompositeTests.cs) · [曝光候选准入](../../../src/RAWSelectionAssistant/ViewModels/ReferenceColorWorkspaceViewModel.ExposureBrush.cs)

| 笔迹 | 中心覆盖 | 羽化覆盖 | 笔外覆盖 | 同一暗部采样的中心 / 羽化 / 笔外灰阶 |
| --- | ---: | ---: | ---: | --- |
| 衣领转折 | 0.50，入段、拐点、出段连续 | 0.2578125 | 0 | 96 / 87 / 77 |
| 一笔自交 | 0.50，交点与单次经过一致 | 0.2578125 | 0 | 96 / 87 / 77 |
| 两笔部分重叠 | 0.75，两端独占区各 0.50 | 0.4491577 | 0 | 106 / 95 / 77 |
| 已画局部擦除 | 0.50 降至 0.25，保留区仍为 0.50 | 0.37109375 | 0 | 87 / 91 / 77 |

蒙版核验在源坐标系里对每幅全部 614,400 个像素作浮点比较。独立几何实现与冻结 Core 的整图最大绝对差为 `2.98 × 10⁻⁸`。曝光另用同一图的零曝光和全图曝光作对照，表中暗部两端分别为 77 和 116。每写一笔都撤销和重做，比较完整 RGB24 帧。保存后新建产品视图模型重开，核对源摘要、目标、活动版本、全部笔点与参数、整幅蒙版和整幅曝光帧。独立曝光候选通过三类正画，擦除按该构建的设计跳过。完整局部蒙版诊断配置四类全部通过。[蒙版与曝光回执](MASK_RESULTS.json) · [WPF 回归](../../../tests/RAWSelectionAssistant.WpfTests/ExposureBrushShapeTests.cs)

## 窗口导出

- **普通画笔候选，衣领转折。** `5b0966b2` 普通 Release，仅启用 `ExposureBrushCandidateBuild`。在私有 Windows 桌面的真实照片页按 B，通过定向窗口输入画五点折线。五点的单轴最大误差为 0.861 个源像素。普通菜单生成零曝光、全图 +1.40 EV、局部曝光、重开后局部曝光四份 JPEG。按实际保存折线和两份对照核对曝光位置，整幅最大单通道误差为 1.5 个 RGB8 级。笔迹外缘再向外 16 像素的 549,995 个像素与零曝光成片完全一致。两次局部成片的 RGB 和 JPEG 字节均一致。三个进程退出码均为 0，最高私有字节 562,737,152，最高 OS 峰值工作集 580,038,656。[普通 EXE 回执](exe/EXE_RESULTS.json) · [复跑说明](exe/README.md)
- **完整诊断版，局部擦除。** 窗口标题为「光镜 · 完整范围诊断预览 · 未完成验证 / 不能发行」。在独立照片页按 B 画、按 X 擦，工作文件保存两笔分别为正画和擦除。先保存绘画结果，再撤销、重做、重开并解码曝光成片。擦除中心由 96 降至 87，羽化处由 96 降至 91；旁边保留的正画为 96，原羽化为 87，空白为 77。擦除外缘再向外一个 JPEG 编码块后的 582,782 个像素逐通道相同。重开前后 JPEG 的字节相同。此项使用 `WholeAppDiagnosticBuild=true`，构建身份、五组输出及各进程的双 2 GiB 采样见回执。[诊断版回执](erase-exe/ERASE_RESULTS.json) · [诊断版复跑入口](erase-exe/run.ps1)

## 打开与复跑

公司桌面上的「打开光镜画笔验收（5b0966b2）」仍指向带守卫的冻结候选。衣领样片位于 `E:\Kitao-IsolatedRuns\company-brush-shapes-20261208\portable-run-01\control-reopen\FRAME_仿色.jpg`。自动操作使用定向窗口输入。实体鼠标手感和 7752 × 5184 TIFF 分割线端点回抓仍待现场观察，两项 2 GiB 守卫沿用。诊断版的固定包与源码重建包各自又在新目录运行，两个构建的五组 JPEG 均与归档成片逐字节相同。[诊断版重建说明](erase-exe/README.md) · [两次独立回放](erase-exe/REPLAY_RESULTS.json)

蒙版回放使用 PowerShell 7、.NET 10 Windows Desktop SDK、Python 和 NumPy。传入 `5b0966b2` 已发布目录中的 `RAWSelectionAssistant.Core.dll` 和一个新输出目录。普通窗口、诊断窗口和 WPF 回归各有独立入口，原始输入与窗口驱动都随分支保存。

```powershell
.\replay\run.ps1 -Dotnet $sdk -FrozenCore $coreDll -OutputRoot $newMaskRun
.\exe\run.ps1 -Dotnet $sdk -CandidateDir $brushPackage -RunRoot $newCollarRun
.\erase-exe\run.ps1 -Dotnet $sdk -RunRoot $newEraseRun
```
