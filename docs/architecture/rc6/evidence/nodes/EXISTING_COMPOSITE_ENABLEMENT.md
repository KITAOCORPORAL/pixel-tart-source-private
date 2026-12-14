# RC6 既有图层交互开放记录

- 目标：修复普通构建中已存在的强度、五种混合和 LocalMaskV1 交互不能应用的问题。只改变允许用户调用现有算法的范围，不修改算法、像素域、默认值、配方或处理版本。
- 输入/输出：现有显示 sRGB D65、非线性 RGB float；RAW 局部扩展在原 PV4 显示映射之后，不是在 RAW 线性域混合。原源坐标方向、蒙版归一化、位深、ICC、导出和 alpha 由原链承担，未增加色彩转换。
- 版本：Stack2/3、Graph1/2、CompositeVersion1/2（仅原有五种模式）、LocalMaskV1；无旧配方迁移。未改动任何 `StudioLayerComposite`、`StudioLocalMask.Compile`、`ColorStudioToolProcessor` 或 RAW 内核。

两个独立混合参考沿用已经执行的 [R54 数值记录](../../../../validation/r54-node-system-20261028/NODE_COMPARISON.md)：Pillow `bb1d8e8ab8d29048624d96e3ee53cecf7c13d13d` `src/libImaging/Chops.c`（MIT-CMU）；OpenCV `71d3237a093b60a27601c20e9ee6c3e52154e8b1` `modules/core/src/arithm.cpp`（Apache-2.0）。4,000 样本、五模式、四强度实际对照，最大 8bit 差分别约 0.9981/0.7471；参考量化不同，不声称 float 相同。

蒙版沿用 [原参考](../../../../validation/r53-raw-local-closure-20261027/MASK_REFERENCE.md) 与 [差异结果](../../../../validation/r53-raw-local-closure-20261027/MASK_REFERENCE_RESULT.json)：darktable5.2.1 `be9171cf8bb2feab8bd115efd9b96a4ce7103039` `src/develop/masks/brush.c::_brush_falloff`；GIMP3.0.6 `a77e8fd05d3d08a58650531a3700100f6a3216b7` `app/paint/gimppaintcore-loops.cc`/`gimpoperationerase.c`。2026-12-14 再经 GitHub API 读取两份固定源码确认可访问（115187/73683 字节）。均 GPL-3，参考仅隔离本地，没有复制其代码、翻译代码或捆绑。darktable 离散径向实现与本产品连续距离不同，最大覆盖差 0.040000029 明确保留。LocalMaskV1 每笔一次覆盖、流量/密度及擦除公式不变，非压力笔完整引擎。

决定：复用现有 C# 引擎，正式界面仅开放 BasicTone/WhiteBalance/ColorBalance/Levels/Curve/Details/SkinTone/Preset/GraphMix。在 ReadOnly、LinearDocumentEditing、独立 RAW 未启局部状态、其他节点类型不开放。ReferenceMatch/ColorRange/Film/Develop/TransitionBlend 的新混合/蒙版保持不可用。高阶混合不列正式编辑菜单；既有历史配方仍原样渲染。`WHOLE_APP_DIAGNOSTIC` 原诊断范围保留。

本轮没有重新运行外部参考；现有固定对照与局限如上。本轮实际运行的是未修改的产品回归以及新增限制回归：

- `R53RawLocalWorkspaceTests.RawSharedStackMaskUndoCopySaveReopenAndTiffExportStayRaw`：合成只读来源，经真实产品命令、专业 RAW master、局部蒙版、强度、混合、变体、撤销、保存重开、完整 TIFF16 导出与 Inspect；MaximumError=0。不是传感器色准实测。
- `R54WorkflowWpfTests.GraphPreviewSaveReopenExportAndStillsUseActualRoute`：真实预览、保存重开及编码导出相同像素。
- `R54HomeDesignFixTests`：主阶段与独立 testhost 重开分开执行；图/所选节点/像素一致。
- `R54ClosureUiTests`：真实节点缩略图与蒙版/右侧页签、工具类别切换不改节点、简易专业组切换不丢路由。
- `Rc6GraphCommandsTests.OrdinarySrgbCompositeEditsApplyButUnsupportedDomainsAndLocksStayProtected`：参数实际落地、锁/只读/线性域/独立 RAW/旧范围工具拒绝更改，正式高阶模式拒绝。
- 既有 Core 蒙版/合成、Graph2 共享/旁路/序列化和缓存逐浮点相同回归继续运行，详见 tests.json。无新增强制 GC、无改变资源上限。

本批人工决定为用户明确要求的既有显示域交互开放，不升级既有研究色彩算法。CalibrationEligible=false。没有执行真实 Sony/C1/色卡/通用 ICC 对照，不据此宣称相机颜色科学等同 Capture One，亦未开放 scene-linear 并行。最终 EXE 原生鼠标、真实摄影大图长时画笔与五档物理 DPI 由发行阶段分别验收；本专项只有生产控件离屏目视、自动真实命令/保存/导出证明。

回退：逆向本批 LocalMask/通知提交即可恢复原交互限制；不存在数据库迁移。新保存含已有 LocalMaskV1 的工程仍应保留副本，原版本普通界面可能只能显示而不能新画。
