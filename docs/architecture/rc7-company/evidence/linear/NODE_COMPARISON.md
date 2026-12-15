# PV8 线性节点准入记录 · 2026-12-15

## 边界与决策

仅限用户显式新建的 RC7 候选变体。保持 PV4/PV5 解码容器、旧 PV1/2 图、PV6 与既有 LCMS 输入/输出不变，PV7 实验仍关。输入是已旋正坐标取样的无 alpha RGB32F，在线性 ROMM D50 文档中读入，依次变换至所选线性域、执行图、转回文档、由原 ICC 变换执行显示或输出。RAW 已作黑电平、相机 WB 和矩阵，LibRaw 的 16 位截断无法还原。预编码图必须由已有 RGB ICC 入口显式解释。仅一次相机增益，母片曝光为零。负数和超白贯穿图，最终编码才量化。选区权重限制到 [0,1]，不限制 RGB。本轮独立实现以下运算，沿用已有工具 V2 的相对白平衡方向与影调定义。无三方代码或新二进制随包。

|运算|两个独立实现及检查|接入约定|
|---|---|---|
|原色与白点|Colour 的原色推导、von Kries Bradford 对 LCMS 的 cmsAdaptToIlluminant。另用 OCIO 内建 AP1 到 Rec.709 的反向 BFD 检查|线性 sRGB D65、ROMM D50、AP1 D60。双精度构造矩阵，逐像素 float。相对冷暖/色调只偏移该域的 xy，再 Bradford 回当前白点。不是相机 Kelvin|
|曝光、对比、高光、阴影、白场与黑场|OCIO linear exposure 与 OIIO mul。对保色增益用 OpenCV log、sqrt、exp 和 OIIO mul，另以 NumPy float64 独立检查。并查阅下列两个摄影软件的曝光、曲线和合成顺序|同一输入 Y 的平滑权重，正 Y 时以 .18 为对比枢轴，阴影 .18、高光 .75、黑 .04、白 1.0 为半权，最大 EV 幅度依次 .25/.8/.8/.4/.4。Y≤0 只做曝光。保留通道比值，不承诺恢复已剪切纹理。组合权重为本产品设计，未声称第三方使用相同影调曲线|
|饱和度、亮度限定、色相限定|OCIO MatrixTransform.Sat 与 OpenCV transform 比各空间独立 XYZ 第二行。OpenCV RGB2HSV 与 Colour RGB_to_HSV 检查角度，含跨零边界|以线性 Y 为饱和度轴。取输入色相最短弧，并排除消色差，羽化及亮度带与独立源坐标蒙版和强度相乘。HSV 只取角度，不把 RGB 截到 SDR|
|串行及并行图、组强度|OIIO add/sub、mad、min、max、mul 与 OpenCV addWeighted、subtract、multiply、min、max|在声明域逐通道做 normal、ab、1−(1−a)(1−b)、min、max。基底至混合结果线性插值。并行源仅处理一次，输入端口明确为 base、layer。拒绝 SDR 亮度混合及未知节点，不沿用旧 PhotographicBlend|

## 源码与许可

- OpenColorIO 2.4.2 6918fad3f5d22ac3ef2397c754bf4268c2b58dd0，src/OpenColorIO/ops/exposurecontrast/ExposureContrastOpCPU.cpp 线性执行器，ops/matrix/MatrixOpCPU.cpp，transforms/builtins/ACES.cpp 的 UTILITY - ACES-AP1_to_LINEAR-REC709_BFD。BSD-3-Clause。
- Colour 0.4.6 0c6f868c4b5c5ae861f868ba8015be3abf0f92f0，colour/models/rgb/rgb_colourspace.py 的 matrix_RGB_to_RGB 与 derived matrices，colour/adaptation/vonkries.py 的 matrix_chromatic_adaptation_VonKries，colour/models/rgb/cylindrical.py 的 RGB_to_HSV。BSD-3-Clause。
- Little CMS 2.12 924a020d09bfe468c665467caf24aadeb41ff77c，src/cmswtpnt.c 的 cmsAdaptToIlluminant。MIT，复用现有二进制和许可声明。不同输入和输出 ICC 复用既有 DocumentColorWorkflowV1 及其测试，不自建 ICC 解析器。
- OpenImageIO 3.0.6.1 8272a573231fa223feda82b3d6d493d1fae19804，src/libOpenImageIO/imagebufalgo_{pixelmath,addsub,mad,muldiv}.cpp。OpenCV 4.10.0 71d3237a093b60a27601c20e9ee6c3e52154e8b1，modules/core/src/{arithm,matmul.dispatch}.cpp 及 modules/imgproc/src/color_hsv.simd.hpp。两者 Apache-2.0。
- darktable 2799e97753b9f45ecd5904da9639b62fb203fabd src/iop/exposure.c、src/develop/blend.c，RawTherapee ed85e6628fdc7a7ef305cb8c32c7075f70111abf rtengine/{rawimagesource,improcfun,curves}.cc。GPL 仅研究语义，黑位和显示曲线不可照搬，历史摄影工具原生比较见 docs/validation/r53-canvas-tone-closure-20261028。BSD/MIT 再分发须保留许可及版权，Apache 须保留许可、适用 NOTICE 和修改说明。本轮 Python 研究组件不进入安装包。

## 独立执行

在 Windows x64 Python 3.13 下用以上固定版本，另用 rawpy 0.28.0、NumPy 2.5.5。执行 `python reference.py <CC0 A/FRAME.ARW 副本> <RC6 随包 lcms2.dll> results.json`。仅以 rawpy 的相机 WB、gamma 1、无自动增亮的 16 位 ProPhoto 输出作真实数值刺激，不将其当作相机绝对真值或产品解码器。取样步长 33×41，加负灰、原色、18%灰、超白和混合通道。输入、组件摘要、所有矩阵、逐项误差和阈值在 results.json。24,609 个 RGB，54 项检查，角度最大偏差 0.000711°，其余最大 4.77×10⁻⁷。独立运行 7.688 秒，工作集峰值 719,687,680 B，提交峰值 724,684,800 B。未在此脚本检验产品取消、保存或预览。

准入为 VERIFIED_RESEARCH。产品回归必须另测取消、图与强度、保存重开、预览及写出，不自动改变历史工程。CalibrationEligible=false。
