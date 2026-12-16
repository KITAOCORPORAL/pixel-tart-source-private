# PV8 曲线 v1 · 接线前独立对照

状态 VERIFIED_RESEARCH。标志 `pv8Curve=1` 只允许出现在 PV8 新建 Curve 上。历史 PV4/5/6、编码曲线、文档 V2 旧工具以及未带标志的 PV8 定义均不自动迁移。保留现有 2 至 16 点结构、端点和工作域。不是相机配置文件或现场色卡校准，CalibrationEligible=false。

## 定义

相机解码黑位、白平衡、输入矩阵和方向由原光镜管线负责。输入为无 alpha 线性 D50 ProPhoto 文档 RGB32F，进入所选线性 RGB 工作域（sRGB D65、ROMM D50、AP1 D60）后，在节点所在位置先用 RGB 总曲线，再分别 R/G/B，再按本域 XYZ 矩阵 Y 行计算亮度。亮度曲线的差值等量加回三个分量，保留通道差，避免在极暗或负 Y 时做除法。该方法不保证色度恒定。遮罩、限定和不透明度遵从原图。出图回到 D50，显示及输出才经 LCMS。此节点不负责量化或显示裁切。

坐标 0..1 对应 0..4 的线性光，以平方根分配暗部采样，坐标 `sqrt(.18/4)` 表示中灰，0.5 表示 1。计算为 `4*f(sqrt(clamp(v,0,4)/4))² + v - clamp(v,0,4)`。负通道和高于 4 的余量按单位斜率延伸，移动端点仍保留域外间距。恒等曲线必须直通，避免反复开方再平方。使用光镜已有形状保持分段 Hermite 曲线，内点导数取相邻同向斜率的加权调和平均，反向或平坦导数为零，端点采用相邻割线。每个参数集合编译一次，避免每个像素重读字典。

## 独立校验

- SciPy 1.18.1 `e4e854eaa8f18d807cd3496028e257e36caa93cc`，`scipy/interpolate/_cubic.py` 的 `PchipInterpolator.derivative()` 及 `CubicHermiteSpline`，双精度，禁止外推。实际安装源码 hash 在 JSON。BSD-3-Clause。
- Math.NET Numerics 5.0.0 `4435308e1b0efcb40dc483140059a4e3a2204044`，`src/Numerics/Interpolation/CubicSpline.cs` 的 `InterpolatePchipSorted`、`Differentiate` 和 `InterpolateHermiteSorted`，双精度。MIT。直接读取官方 NuGet 包 SHA-256 `44724254ce8ec6ab8917b9f931b7bfa0d6ee7016e481ee942dc6c07333a0995a` 中的 net6.0 DLL，测试工程启动时再校验 DLL。两个参考均显式覆盖端点导数，避免把默认端点规则差异当成色差。它们只作为外部数值验证，随包无此依赖，若日后分发需保留许可、版权、免责等声明。
- darktable `20afd29eb3497dfbdf73eebbab369c0f91c132c3` `src/iop/rgbcurve.c` 和 RawTherapee `ed85e6628fdc7a7ef305cb8c32c7075f70111abf` `rtengine/curves.cc` 核对单调插值、无界值和采样边界，GPL 实现不移植。没有把显示域 LUT 当作线性算子。

## 重跑与边界

.NET 10.0.401，Python 3.12，Windows x64。`dotnet build CurveReference.csproj -c Release -p:ReferenceDir=<校验过的 MathNet.Numerics.dll 所在目录> -p:ProductDir=<光镜 DLL 目录> -o <独立输出>`。执行 `dotnet <输出>/CurveReference.dll <获授权 A550 ARW 隔离副本> <全新私有目录>`，再 `python check.py <私有目录> <汇总 JSON>`。最终加参数 `product` 另跑真实三域产品。每次新建隔离目录，浮点样本不入库。非有限值、错源、重用输出或超差均中止。参考输入及数据见 [首次结果](references.json)。

17,339 像素含 8,192 个授权 A550 间隔采样、4,096 个从 sRGB、Display P3、Adobe RGB、ProPhoto RGB 编码 16 位经固定 LCMS 2.12 转入 D50 的色样、灰阶与饱和边界等。Math.NET 与原曲线编辑器分别对照 SciPy，当前配置 float32 输出最大绝对误差均为 0。参考阈值 3e-6，产品对独立 Bradford/原色求解及曲线的阈值 1e-5。输入 SHA、控制点、逐段耗时、进程峰值和误差均在汇总中。此测试比较相同工作输入，不能证明 RAW 相机绝对色准。新处理器的取消、冻结定义、重开与导出须另验。
