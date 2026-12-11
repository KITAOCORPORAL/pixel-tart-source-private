# A7 IV 的 Sony Lossless Compressed RAW 2

公司原件 `DSC09916.ARW` 的 SHA-256 为 `6f596bb234ee5de206c66594bc84205349c363fd6a89ae188ff76dab7c5e53b9`，使用范围限公司机本地验收。该目录只收录方法、许可说明和不可逆摘要。原片、内嵌预览、派生图均留在本机。

## 原包与新解码器

隔离进程从 `candidate-934d0205-release/raw_r.dll` 读回实际加载模块路径，SHA-256 为 `f500c0732feb21b188d5b52cea05fd824d5b3c8016eb2ca68d8312acc9f914b9`。`libraw_open_wfile` 拒绝公司片并返回 −2，尚未读取 RAW 像素。公司片 IFD0 为 ILCE-7M4、方向 8、APS-C Off。RAW SubIFD 为 5120×3584、每个像素三个 15 位样本、PhotometricInterpretation 6、SonyRawFileType 4、JPEG 压缩的分块。采用旧普通产品的同两张 7M4 Bayer 原件，各自的 open、unpack、dcraw_process 全返回 0。对 934d0205 的原版 Core、Sdcb 和原生库实测，未旋转 RGB48 的整幅字节摘要与新版逐一相同。[定量记录](RESULTS.json) · [既有授权及原件标签](../../company-sony-portrait-20261210/SOURCES.json)

新接口仅在原生 OpenFile=-2、Windows x64、扩展名 ARW 时解析。LibRaw 0.22.2 还须确认 `sony_ycbcr_load_raw()`、Sony ILCE-7M4、SonyRawFileType 4、无 CFA、三色、已应用 Sony 拍摄白平衡。其余 ARW 保留原异常。原来的 Sdcb 0.21 结构不与新 ABI 交换；静态链接的新 DLL 只向 C# 暴露四个 C 函数。独立加载新接口对两个 Bayer 均返回 −2，保障它们仍经原路径。

## 构图、颜色与参考

LibRaw 的 Sony 专用解压器展开分块，进行 YCbCr→RGB 和黑位处理。`as_shot_wb_applied` 指示相机白平衡已应用，上游 `scale_colors` 在 camera-WB 模式使用单位倍率。相机矩阵与全分辨率 `output_color=1`、sRGB 传递函数参数 1/2.4 和 12.92、原生自动提亮共同产生 RGB48。没有再套 Bayer 的白平衡或专业线性 PV4。输出有效区是 LibRaw 4624×3080，按 EXIF8 旋转后的完整产品输出应为 3080×4624。RAW 文件另有 4608×3072 的 SubIFD 默认裁框，以及 4096×3072 的 4:3 机内画幅；本路径沿用既有暗室取解码可见区域的约定。

固定 LibRaw 于 `b93f6e45c194f5df9b02a43b1af9a54b4f41f33f`。本机用正式构建 DLL 开发完整 42,725,760 个 RGB16 通道值，与 Python rawpy 0.28.0（`2705f5b223c162c3cbc48474fe1a01c3cf09fa4f`）独立二进制、同 LibRaw 0.22.2 和参数的 RGB48 全字节相同。方向 8 的旋转另由 NumPy 独立完成，逐通道摘要同产品，1600×1066 取样代理也核对至末行末列。该比较验证构建、参数及像素/方向约定。固定 RawTherapee 5.11 `db575c6690d30ce6428c0e1383bec8b8f1fb8d21` 的内部 dcraw 独立解码该同一原件已实际返回 −2，其共享 LibRaw 的成功不作为独立色准验证。[LibRaw 专用解码](https://github.com/LibRaw/LibRaw/blob/b93f6e45c194f5df9b02a43b1af9a54b4f41f33f/src/decoders/sonycc.cpp) · [白平衡执行](https://github.com/LibRaw/LibRaw/blob/b93f6e45c194f5df9b02a43b1af9a54b4f41f33f/src/postprocessing/postprocessing_utils_dcrdefs.cpp) · [RawTherapee 对照](../../../evidence/validation-closure-20261015/02_INDEPENDENCE_ADDENDUM.md)

## 构建与复跑

两个不同空目录各从同一上游源码归档重建，产物相同。MSVC 14.44.35207 x64、Windows SDK 10.0.26100.0、`/MT /Brepro`，可选外部编解码器、DNG SDK、RawSpeed 与 OpenMP 均未打开。PE 只导入 Windows 自带 KERNEL32、WS2_32。正式包连同 CDDL 1.0、版权说明、准确源归档、适配器源及构建脚本一起分发。受控压缩样片不参与构建；公司测试路径仅作 `KITAO_A7M4_YCC_RAW` 传入。正常 dotnet restore/build/publish 无需 native 工具链或外部下载来获取新 DLL。[重建与随包义务](../../../../src/RAWSelectionAssistant.Core/Native/SonyYcc/README.txt)

```powershell
$env:KITAO_A7M4_YCC_RAW = 'E:\Kitao-IsolatedRuns\company-sony-portrait-20261210\research\company-only\DSC09916.ARW'
$env:KITAO_SONY_UPRIGHT_RAW_FIXTURES = 'E:\Kitao-IsolatedRuns\company-sony-portrait-20261210\research\verified-a7m4'
dotnet test tests/RAWSelectionAssistant.Tests -c Release --filter FullyQualifiedName~SonyYccRawDecoderTests
```
