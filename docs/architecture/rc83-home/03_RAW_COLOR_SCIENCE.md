# 工作域、显影与外部依据

本轮从 [RC8.2](../rc82-home/03_COLOR_SCIENCE.md) 的三线性域、五曲线和范围限定器继续。黑位、白平衡、传感器饱和和后续显影映射依据 LibRaw `dcraw_process.cpp` 分开核查。只对显影后的亮度做调整无法恢复原始传感器已经丢失的通道。无可信 C1 同片对照，不能判断相机标定或人像质量等效。

[本次实际取回的官方源码及许可摘要](evidence/references.json)固定版本和文件摘要。darktable `highlights.c` / `rgbcurve.c`（C、GPLv3 系列）和 RawTherapee `curves.cc` / `iccstore.cc`（C++、GPLv3 系列）用于核对重建和工作域。ART `ImProcCoordinator::updatePreviewImage`（C++、GPLv3 系列）用于定位视口更新范围。RapidRAW `rm_eval`（WGSL、AGPLv3）用于检查限定器边界。以上仅研究，不移植代码。vkdt `graph_wait_gpu`（C/Vulkan、BSD-2）用于检查设备释放时机。OpenColorIO `BaseLut1DRenderer`（C++、BSD-3）与 LittleCMS `cmsCreateTransform`（C、MIT）用于核对 LUT 和 ICC 边界，未替换已有依赖。LibRaw（LGPL-2.1 / CDDL 双许可）不新增分发版本。任何新增分发另核许可、版权和源码义务。

[Capture One 肤色说明](https://support.captureone.com/hc/en-us/articles/360002596077-Color-Editor-Skin-Tone)以要保留的颜色作为吸管目标，调整范围内的均匀度。[Resolve 调色](https://www.blackmagicdesign.com/products/davinciresolve/color)公开界面资料可核节点编辑器，页面传输未完整结束。只参考公开交互，不引入专有源码、模型或配置。上述检索不等同新像素版本数值准入。
