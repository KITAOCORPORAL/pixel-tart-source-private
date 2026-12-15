# Windows RGB48 导入失败的兼容路径

复现输入为用产品 AtomicTiffWriter 写出的 RGB48，128×96，sRGB 公共原色兼容 ICC，像素 min 0.20、max 0.358，全部不透明。6a8228a4 在 StudioQuickExport.LoadCore 请求 WIC 的 ColorConvertedBitmap RGB48 时抛出“不支持像素格式”，连续两次 LoadTargetAsync 返回 false。此前没有可用像素。普通 WIC 成功分支保持原样。

本次只在 WIC 拒绝高精度 RGB 时调用已有 LCMS 2.12 的真实 profile 变换。遵循既有 [ICC 准入记录](../../../../validation/home-r53-cms-closure-20261027/NODE_COMPARISON.md) 和 [本轮参考](NODE_COMPARISON.md)，Little CMS 924a020d09bfe468c665467caf24aadeb41ff77c 的 cmsxform.c/cmsCreateTransform、cmsDoTransform，RawTherapee 5.12 a8a3d1bc7b419ed1c974c39276c97e618a4f9a1b 的 rtengine/iccstore.cc，以及 Colour 0.4.6 的 matrix_RGB_to_RGB 和标准 sRGB 编解码。LCMS MIT 继续随包保留声明，GPL 与 BSD 工具仅外部研究。

用相同授权 RAW 副本和同一固定 LCMS 运行 python icc_reference.py <ARW> <lcms2.dll> icc.json。线性真值取已解码样点与标准色，以 sRGB 和 Display P3 编码分别刺激两个引擎。公开色度和分段 transfer 经 Colour 独立解算，对比 LCMS float intent 1 flags 0x140。每组 24,603 点，量化后最大误差 0 和 1 个 16 位码值。ICC 入口读取真实嵌入内容和 Windows 目标 profile，RGB16 → float32 → RGB16，alpha 原样独立保留，最后沿用原方向和缩图逻辑。PV8 从源文件另读工作域，不重用显示像素。此修复不改变已有配方数学，不采纳损坏 ICC 或多配置猜测。CalibrationEligible=false。
