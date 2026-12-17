# 工作域、显影与外部依据

本轮从 [RC8.2](../rc82-home/03_COLOR_SCIENCE.md) 的三线性域、五曲线和范围限定器继续。黑位、白平衡、传感器饱和和后续显影映射依据 LibRaw `dcraw_process.cpp` 分开核查。只对显影后的亮度做调整无法恢复原始传感器已经丢失的通道。无可信 C1 同片对照，不能判断相机标定或人像质量等效。

[本次实际取回的官方源码及许可摘要](evidence/references.json)固定版本和文件摘要。darktable `highlights.c` / `rgbcurve.c`（C、GPLv3 系列）和 RawTherapee `curves.cc` / `iccstore.cc`（C++、GPLv3 系列）用于核对重建和工作域。ART `ImProcCoordinator::updatePreviewImage`（C++、GPLv3 系列）用于定位视口更新范围。RapidRAW `rm_eval`（WGSL、AGPLv3）用于检查限定器边界。以上仅研究，不移植代码。vkdt `graph_wait_gpu`（C/Vulkan、BSD-2）用于检查设备释放时机。OpenColorIO `BaseLut1DRenderer`（C++、BSD-3）与 LittleCMS `cmsCreateTransform`（C、MIT）用于核对 LUT 和 ICC 边界，未替换已有依赖。LibRaw（LGPL-2.1 / CDDL 双许可）不新增分发版本。任何新增分发另核许可、版权和源码义务。

[Capture One 肤色说明](https://support.captureone.com/hc/en-us/articles/360002596077-Color-Editor-Skin-Tone)以要保留的颜色作为吸管目标，调整范围内的均匀度。[Resolve 调色](https://www.blackmagicdesign.com/products/davinciresolve/color)公开界面资料可核节点编辑器，页面传输未完整结束。只参考公开交互，不引入专有源码、模型或配置。上述检索不等同新像素版本数值准入。

## 高光探针

首候选在 A550 的 800×533 代理上按旧处理版本 2、单一高光节点执行 CPU 路径。参数 0、10、30、50、70 的整幅摘要各异。相邻档改变的通道数为 10974、18478、17539、16606，原有 15 个采样通道完全一样。旧探针会漏掉图像变化。单次 CPU 约 16 至 42 毫秒，交互绘制另见[性能报告](06_DARKROOM_PERFORMANCE.md)。本次没有用显示域高光调节替代传感器饱和通道重建，也没有改变相机输入配置、肤色标定或默认基础曲线。

## 第四候选准入范围

[第四包肤色对照](02_SKIN_ENGINE_V2.md)与[计算验证](04_GPU_PHASE2.md)分别检验编码域及三个场景线性工作域。旧处理版本、标定、Bradford 方向、五曲线和输出 ICC 沿用原实现。新增的是选择性纹理保护和部分线性调色的执行方式。此次未引入新的传感器通道重建、独立肩部压缩、三套新相机风格或人像色卡标定。单通道原始饱和、显影后的高光压缩和交付空间裁切仍应分别判断。缺少 A7M4、A7S3 和同片 C1 参考，不声明色彩等效。

## 输出方向与 ICC 补充

[八种方向](evidence/tests/orientation04.json)使用正式界面从 A330 导出的同一份 3880×2608 JPEG。方向 1 为未改动的导出，2 至 8 只在隔离副本中写入 EXIF 方向，压缩图像数据与 3144 字节 ICC 保持不变。八次原生解码与 ICC 阶段的各自摘要一致。原 WPF 测试逐字节比对实际画布 V3 会话后，再用独立的 Pillow 转置对照 ICC 后的像素排列，包括镜像与转置组合。8/8 逐字节相同，1 至 4 为 1940×1304，5 至 8 为 1304×1940。此项覆盖单图的八种标记，不代表八台相机、不同 ICC 或不同真实拍摄的验证。原全量未提供该输入，保留失败行。
