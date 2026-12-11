# 色差与色适应数值验收

在 `83a67409` 的 Core 上用 .NET 10.0.302 Release 直接调用 `ChromaticAdaptation`、`Convert` 和图卡验证入口 `ToLinearRgb`。色差量尺调用普通 Windows 发布已携带的 Little CMS 2.12 `cmsCIE2000DeltaE`，二进制 SHA 与产品 `LcmsRgbEngine.ExpectedSha` 相同。没有修改产品算法。

| 项目 | 独立期望与最差观测 |
| --- | --- |
| Sharma–Wu–Dalal 34 组，Lab 顺序及反序 | 68 次逐组绝对误差均 ≤ 0.0001，最大交换差为 0。最差第 23 组 `(50,2.5,0)` 与 `(50,1.8634,0.5757)`，公布值 `1.0000`，正反实测均 `1.0000494989772715`，绝对误差 `0.0000494989772715`。L*=0、1、18、50、100 的相同中性灰各得有限精确零。权重均为 1。 |
| D65 → D50，XYZ 归一化 Y=1 | 独立目标 `(0.964295676430,1,0.825104602510)`，实测 `(0.964295666081,1.000000036116,0.825104548567)`，最大分量差 `5.39433e−8`。从独立目标白点反向回到 D65，最大差 `5.12874e−8`。 |
| D65 → ACES D60 | 独立目标 `(0.952646074570,1,1.008825184352)`，实测 `(0.952646072887,1.000000030020,1.008825132288)`，最大差 `5.20638e−8`。从独立目标反向最大差 `5.12874e−8`。采用 ACES 的 `.32168,.33767` 白点。 |
| Linear sRGB、Linear ProPhoto、ACEScg | 每空间各自的标准三原色与白点独立求解 RGB/XYZ 矩阵，再用 Little CMS Bradford 生成参考。9 路 × 7 个输入含黑、白、灰、单通道原色及扩展域。最差是 ProPhoto → sRGB、输入 `(-0.07,0.23,1.35)` 的 B：期望 `1.533813350510`，实得 `1.534380300609`，差 `0.000566950099`。扩展值保留。最差往返分量差 `5.02400e−7`。另一组 9 路验证真实 `ReferenceColorValidation.ToLinearRgb` 对 `Lab(50,32,−27)`，最大误差 `9.11812e−5`。 |

D65 的独立 XYZ 是 `(0.950455927052,1,1.089057750760)`。验证先从公开 xy 计算 XYZ 并对比目标，再从该独立目标检查反向，同时用 Little CMS 比较完整 Bradford 矩阵。这样往返过程中的成对错误也能被发现。三空间的单向差包含 Core 现有四至十位小数矩阵与从规范色度重新解出的矩阵差异；RGB 独立对照容差 `0.001`、往返 `3e−6` 是本探针的回归界限。所有色差逐组结果、双向 XYZ、各空间路线最差样例及图卡值见[数值回执](RESULTS.json)。

## 实际调用范围

- 素材库 `VisualAnalysisEngine.DeltaE` 计算欧氏 Lab 距离（ΔE76），用于调色板聚类。`VisualAssetQueryService` 用同一距离作色彩搜索与相似度。`CameraChartCaptureProtocol` 保存观察条件。对当前树检索 `cmsCIE2000`、`CIEDE2000`、`DeltaE00` 未见产品代码调用 ΔE00，故只在离线量尺调用已携带的原生 API。[库色差](../../../../src/RAWSelectionAssistant.Core/Services/AssetLibrary/VisualAnalysis/VisualAnalysisEngine.cs) · [查询](../../../../src/RAWSelectionAssistant.Core/Services/AssetLibrary/VisualAnalysis/VisualAssetQueryService.cs)
- `LinearRgbColorScience` 的实际调用方包括图卡 `ReferenceColorValidation`、合成 ICC 检查、PV7 原型和 `CandidateColorBoundary` / `ColorStudioLinearCandidate`。`tools/NightColorReport`、`tools/photo-engine/ocio_colour_contract.py` 分别驱动实验 PV7 和 OCIO / Colour 的 AP1 对照。`WorkingColorSpace.AcesCg` 在这些路径可执行；这些调用点没有建立普通照片视口提供三个可选工作空间的证据。[线性三空间](../../../../src/RAWSelectionAssistant.Core/Services/Color/LinearRgbColorScience.cs) · [图卡入口](../../../../src/RAWSelectionAssistant.Core/Services/ColorValidation/ReferenceColorValidation.cs) · [研究对照](../../../../tools/photo-engine/ocio_colour_contract.py)
- 普通专业 RAW 的 PV4 使用 LibRaw Linear ProPhoto **D65** 及该空间到线性 sRGB 的矩阵，`ProfessionalRawExport` 与 `ProfessionalWicRowEncoder` 使用该管线。受管文档工作空间则由 LCMS 把 LibRaw D65 转入线性 ProPhoto **D50**；`DocumentWorkingRendererV2`、`RawWideOutputV1`、发布和监视器显示服务使用受管 ICC 变换。实际 ICC 和实验 ACEScg 各有独立的调用路径。[PV4](../../../../src/RAWSelectionAssistant.Core/Services/Projects/ProfessionalRawPipeline.cs) · [受管渲染](../../../../src/RAWSelectionAssistant.Core/Services/Projects/DocumentWorkingRendererV2.cs) · [ICC 适配](../../../../src/RAWSelectionAssistant.Core/Services/Color/ControlledIcc/LcmsRgbEngine.cs)

## 来源与复跑

开工时逐文件查阅 Little CMS 2.12 的 MIT 许可、`src/cmspcs.c` 与 `src/cmswtpnt.c`；Colour 0.4.6 的 BSD-3-Clause 许可、`colour/difference/delta_e.py`、`colour/adaptation/vonkries.py` 及 `models/rgb/datasets/{srgb,rimm_romm_rgb,aces}.py`。这里只调用已发布二进制，验证端用公开的色度坐标和线性代数。`vkdt` 的 CAT16 属于另一种适应方法，本次 Bradford 的标准数值取自上述来源。[Little CMS 固定许可](https://github.com/mm2/Little-CMS/blob/924a020d09bfe468c665467caf24aadeb41ff77c/COPYING) · [原生适应](https://github.com/mm2/Little-CMS/blob/924a020d09bfe468c665467caf24aadeb41ff77c/src/cmswtpnt.c) · [Colour 固定许可](https://github.com/colour-science/colour/blob/0c6f868c4b5c5ae861f868ba8015be3abf0f92f0/LICENSE) · [白点表](https://github.com/colour-science/colour/blob/0c6f868c4b5c5ae861f868ba8015be3abf0f92f0/colour/colorimetry/datasets/illuminants/chromaticity_coordinates.py)

34 组直接取自原作者公开补充资料，仅在运行目录缓存、校验固定 SHA-256。原作者页面附使用说明及免责声明，未据此推定源程序可再分发。仓库只保存输出和误差；具体数对从原来源复取。[作者说明及论文](https://hajim.rochester.edu/ece/sites/gsharma/ciede2000/) · [测试数据](https://hajim.rochester.edu/ece/sites/gsharma/ciede2000/dataNprograms/ciede2000testdata.txt)

在此目录以 Windows x64 PowerShell 7 运行，使用 .NET 10 SDK、Python 3.13 + NumPy。`$out` 是独立运行目录，`$lcms` 是普通发布的 `lcms2.dll`；首次运行会下载固定数据，也可传入相同 SHA 的现有文件。Core 构建成功，原有两处未用构造参数和两处可空性警告仍随项目输出。

```powershell
[void][IO.Directory]::CreateDirectory($out)
& $sdk build ./ColorProbe.csproj -c Release --artifacts-path "$out/artifacts" --nologo
if ($LASTEXITCODE) { throw 'Core probe build failed.' }
& $sdk "$out/artifacts/bin/ColorProbe/release/ColorProbe.dll" | Set-Content -Encoding utf8 "$out/product.json"
if ($LASTEXITCODE) { throw 'Core probe failed.' }
python -B ./verify.py $lcms "$out/sharma-data" "$out/product.json" "$out/RESULTS.json"
```
