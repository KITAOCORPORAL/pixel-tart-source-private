# 图像引擎、色彩管线与资源预算

RC4 产品源码 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`，基线 `53bdddd1f531220d3b9b6f882f3393492fb2c7a4`。九次产品修改集中在选片、保存恢复、联机入库与分镜，没有更改解码、像素算法、位深、预览尺寸或导出画质。图像行基准使用历史 8b11，真实 RAW 早期实测为基线重建包和 ab16，解压 RC4 的结果另列在第 8 节。见[最终源码扫描](evidence/audit/rc4/inventory.json)。

## 1. 必须先区分的输入域

仓库没有一条能代表全部暗室功能的统一 RAW 管线。`HighBitDepthImageBuffer` 的类型名称也不能证明内容是场景线性光：其 `WorkingColorSpace`、处理定义和源合同共同确定像素含义。

| 路径 | 产品入口与实现 | 工作像素及白点 | 边界 |
| --- | --- | --- | --- |
| 兼容 RAW / 稳定调色栈 | `ReferenceColorWorkspaceViewModel.RawExport.cs::ExportFrozenRawAsync` → `RawMatchTiff16ProductPipeline` → `LibRawDecoder` | LibRaw 开发为三通道 RGB16 sRGB，再归一化为每通道 float；显示参照、非线性 sRGB，名义 D65 | 不可将该 float 当作传感器 RAW 或无限高光数据；旧编辑历史需保留此结果 |
| 显式专业 RAW PV4 | `ReferenceColorWorkspaceViewModel.ProfessionalRaw.cs` → `ProfessionalRawDecoder` → `ProfessionalRawPipeline` | LibRaw RGB16、线性 gamma 1、LibRaw 自有 ProPhoto D65 定义，再转 float；不是标准 ProPhoto D50 的直接别名 | 仅已定义三色 Bayer，AHD；解码器 uint16 裁切已发生，转 float 不能恢复丢失信号；DecodeKey 不符会拒绝 |
| 已渲染照片及兼容编辑输入 | `ProfessionalRawDefinition` 的 PV5 / PV6、`DocumentColorWorkflowV1` | 已渲染 sRGB 或显式 ICC 工作域；拒绝重复 RAW 增益、曝光及显示转换 | JPEG/PNG/TIFF 不自动拥有 RAW 的场景光语义；历史配方与源版本仍需保存 |
| 显式色彩文档 / RAW 宽域研究变体 | `DocumentColorWorkflowV1`、`DocumentWorkingRendererV2`、`RawWideOutputV1` | V1 编码 sRGB；V2 可为线性 ProPhoto D50；输入、工作、输出 ICC 各有身份 | 依赖显式变体及版本校验；RAW 宽域命令仍称“研究变体”，不升级为已完成物理色彩标定 |
| 参考仿色 V4 Beta | `MatchV4BackendResolver` → `MatchV4ProductExecutor` | 不可变源与已解析 transform；CPU / DX12 的执行缝隙 | 用户显式选择的实验引擎；不支持的完整调整组合拒绝，稳定 V3 保留 |

新像素行为仍受仓库 `AGENTS.md` 和 `docs/color-science/open-source-first/POLICY.md` 的成熟实现对照、版本和预览/保存重开/导出门禁约束。PV7 与合成 ICC 解析研究不因本次架构审计转为默认产品算法。

## 2. 实际处理链路

```mermaid
flowchart TD
  S[原片只读路径与源摘要] --> D{编辑定义}
  D -->|历史 RAW 栈| L["LibRaw / 条件 Sony YCC<br/>RGB16 sRGB"]
  D -->|专业 PV4| P["LibRaw 0.21.1 x64<br/>线性 ProPhoto D65 RGB16"]
  D -->|已渲染照片| W[WIC / 显式 LCMS 输入转换]
  L --> F["FrozenRawMaster<br/>源摘要与解码代次"]
  P --> M["ProfessionalRawMaster<br/>DecodeKey 与 RAW 合同"]
  W --> M
  F --> C["影调 / 颜色 / 图层 / 蒙版<br/>按历史 ProcessingVersion"]
  M --> R["曝光 / 场景局部 / 几何 / 即时胶片<br/>按 ProfessionalRawDefinition"]
  C --> V[代理预览与可见细节]
  R --> V
  C --> E[冻结配方导出]
  R --> E
  E --> I[ICC / 方向 / 位深合同]
  I --> T["同目录临时文件<br/>刷新 / 结构与像素校验 / 原子提交"]
  T --> O[TIFF16 / JPEG8 / PNG16 与导出回执]
  T --> Q[送选 TIFF 中间文件 + 版本回执]
  Q --> J[在线 JPEG 代理 → 服务客户尺寸]
```

| 节点 | 格式、颜色与方向 | 所有权、执行位置、缓存 | 取消、失败及重复计算 |
| --- | --- | --- | --- |
| 原片读取 | 文件字节；解码前路径规范化，长度/修改时间观察；冻结主片另记 SHA-256 | `FileStream` 只读，源不写回；CPU/磁盘 | `FrozenRawMaster.ValidateSourceAsync` 在导出前重新读源校验摘要；此读盘是身份保护，不能当作可随意删掉的重复 IO |
| RAW 解包/去马赛克 | `LibRawDecoder.DecodeCore/Develop`：`Unpack`、`DcrawProcess`；完整尺寸，`HalfSize=false`，相机矩阵；兼容路径专业模式 `OutputBps=16` | `RawContext` 与 `ProcessedImage` 在 `using` 内；先释放解码器上下文，再消费独立开发缓冲；`Task.Run` CPU 原生运算 | 常规路径在解包/开发边界检查 token；不证明能在一次原生开发中立即停止。缺 DLL、格式、损坏、源改变分别报告。查看代理仍先完整原生开发，不能宣称免全帧解码 |
| 相机输入/白平衡 | 兼容：相机 WB / 自动 WB 二选一，`UseCameraMatrix=true`、输出 sRGB；PV4：显式 `user_mul`，camera/auto WB 两旗均关、无自动提亮、AHD、gamma1 | PV4 验证相机矩阵、黑白电平、实际输出参数、归一化 WB、警告；合同记录源摘要及参数 | PV4 的已应用 WB、未知相机颜色配置、非三色 Bayer 拒绝，不静默降为旧管线；相机白平衡修改会改变 DecodeKey，需要重新解码 |
| 方向/有效画幅 | 兼容 RAW 默认 `UserFlip=0`，保留 EXIF 1–8；upright 专用路径实际转像素；PV4 按源方向与几何求输出范围 | 原生解码尺寸来自 LibRaw；`RawImageOrientation`、`StudioQuickExport.ApplyOrientation` 与专业输出各有边界 | 不能同时转像素又保留旧方向重复旋转；本轮无逐机型有效边缘/黑边标定结论 |
| 工作主片 | RGB float，3 通道、12 字节/像素，无 alpha；可能是非线性 sRGB，也可能线性 ProPhoto D65/D50 | `HighBitDepthImageBuffer.Dispose` 清引用、归还图池/预算租约；`FrozenRawMaster.Image` 由编辑会话持有；共享使用需显式 retain/pin | `GraphPixelAllocation` 只复用精确长度数组，空闲槽也持预算；普通 `new float[]` 不自动被图池核算。不能把 `Freeze` 等同于独占所有权或全部工作结束 |
| 影调/色彩 | `ColorStudioRenderPipeline` 规范化历史栈；专业 `ProfessionalRawPipeline` 在正确域应用曝光，显示肩部/中性轴压色域后编码 sRGB | 稳定栈主要 CPU；每层输出可以创建新缓冲；图路径经 `StudioGraphRenderer` | 部分算子逐行/逐块检查 token；重型完整栈不满足行优化时走全帧，不能假设全局均可流式 |
| 图层/局部/几何 | 栈可含蒙版、混合、不透明度与图；专业局部由 `ProfessionalRawLocalRenderer`、场景扩展和几何处理 | CPU；源、工作、蒙版、前后比较、细节图可能同时存活 | 仅逐点且 identity 合成的兼容栈可用 `HighPrecisionExportRows`；非局部算子、复杂图不擅自分条，避免接缝和结果改变 |
| 显示预览 | 专业总览长边1600，8位显示适配；可见原像素细节512块；普通 WPF 源保留原始精度直到对应渲染边界 | CPU → 冻结独立 `BitmapSource` → WPF 合成；UI 显示不能代表 HDR/宽域监视器已经校准 | 激活/详情 revision + token + 目标/版本检查丢弃过期结果；详情140ms延迟；关闭前仍须核对完整停止链，不将发取消等同于任务已退出 |
| ICC | 常规 WIC 有 profile 时转 sRGB；显式文档由 `LcmsRgbEngine` 做 CPU float 精确转换，LCMS2.12 二进制哈希与版本受限 | ICC 输入/工作/输出摘要独立；transform 保持引擎借用生命期，按块转换 | 文档验证 RGB profile、有限值和身份。`WpfSelectionProxyRenderer.LoadOrdinaryImage` 的 profile 转换异常会静默回退原 frame，存在颜色可信度缺口，尚未修复 |
| JPEG / TIFF16 | 兼容 RAW TIFF 为 RGB48 little-endian，现有量化；专业 TIFF16 / PNG16 / JPEG8，JPEG95 4:4:4；送选代理2560/85，客户实测1600 | CPU/WIC/磁盘；临时文件和正式输出分离；回执记录源、编辑版本、ProcessingVersion 等 | `AtomicTiffWriter` 刷盘/结构校验，行路径比较像素摘要，提交前查取消；专业栅格验尺寸/位深/ICC，正式 Inspect 有误差门限。同步 WIC `Save` 仅前后查取消，非即时中断 |

## 3. 六个重点文件的结论

- `Core/Services/Projects/HighPrecisionExportRows.cs::TryCreate/RenderBatch/RenderStrip`：总输出条带至多16行，单 BasicTone 才分为4条×4行；线程不操作 RAW 解码或 TIFF 文件流。按旧 `ApplyPointEffect` 和相同量化顺序产生每像素结果。无图、全部节点启用后满足 `StudioLayerComposite.Identity` 且只含 BasicTone/Preset 才进入行路径；双 BasicTone 与 Preset 可以行处理但保持单 worker。宽<512、高<16、运行时处理器数<2 不开四 worker。
- `Core/Services/Projects/RawMatchTiff16ProductPipeline.cs`：兼容稳定 RAW 的 RGB16 sRGB 校验、冻结主片、代理与 TIFF16 出口。`DecodeViewingProxyAsync` 只转换采样点为 float，但底层仍完整开发；`Render` 有源分析需求时另外生成 RGB24 分析适配。非行路径可叠加完整 working/output 缓冲，不能用16行说明所有导出恒定内存。
- `Core/Services/RawToJpeg/LibRawDecoder.cs`：原生开发输出持有者按作用域释放，8/16位与三通道、尺寸/字节数、源长度/时间戳校验清晰。专业精度调用不接受嵌入 JPEG 替代；`TryDecodeEmbeddedPreviewAsync` 只是另一个尽力预览入口。
- `Core/Services/RawToJpeg/SonyYccRawDecoder.cs`：Windows64、ARW 且旧 LibRaw OpenFile 的 FileUnsupported 条件才尝试独立库；能识别的特例合同为 Sony ILCE-7M4，有取消回调及 `Close/Free`。不能将候选 ARW 扩展名宣传成所有索尼 RAW 全兼容。本轮真实 A330/A550 不构成这个特例或 ARW2 的新增验证。
- `App/Services/OnlineSelection/WpfSelectionProxyRenderer.cs`：普通 TIFF 用 WIC `BitmapCacheOption.None` 保持读流至编码结束；其他图片 OnLoad。RAW 代理为8位显示出口。ICC/方向/缩放后 JPEG；不支持的 ICC 转换异常回退无用户提示，可能出现“成功上传但颜色未转换”的路径。实际影响需故障 profile 和外部标准对照复现，不能直接断言全部客户照片偏色。
- `App/Services/ColorStudioBitmapRenderer.cs`：低位深输入分配 BGRA、RGB、alpha、处理结果再回填；高精度/float 通路也有全帧颜色与 alpha 适配。大于4×1024²像素的 RGB48/RGBA64、无 clipping、单纯兼容曝光条件才走 `RenderBoundedExposure`；其输出仍为整图。通用复杂层不能据此称为全程分块或零复制。

上表的 `Core` / `App` 分别为 `src/RAWSelectionAssistant.Core` 与 `src/RAWSelectionAssistant`。

## 4. 16行、最多四 worker 的实测适用范围

原优化来自 `8b11c26f1c0bae29ecd91e27576366e4bf979d75`，已在任务基线内；本轮复核其证据，不能列为本轮九次产品提交的新增像素优化。方法及全部原值见 [独立基准说明](evidence/image-rows/README.md)、[稳定受控汇总](evidence/image-rows/SUMMARY-stable.json)，默认分层 JIT 首轮也保留。

同机 i7-14700KF、20核28逻辑、Windows 10.0.26300、.NET10；每格新进程，两版共用不可变合成 float master，各3次交替运行。受控复跑关分层编译；.NET 所见处理器数1/2/4/28是运行时设置，不是四台实际机器，也没有 CPU 亲和绑定。两轮共72个条件结果文件，逐次输出 SHA 相等及预算归零断言。全仓测试并发存在，非独占、非整机性能认证。

| 尺寸/栈，运行时28逻辑 | worker | 优化前中位 ms | 优化后中位 ms | 判断 |
| --- | ---: | ---: | ---: | --- |
| 6000×4000，单 BasicTone | 4 | 4262.52 | 1308.36 | 行算子明显收益，约3.26倍；非整张 RAW 导出收益 |
| 1600×1067，单 BasicTone | 4 | 287.62 | 89.24 | 约3.22倍 |
| 1600×1067，丰富参数的单 BasicTone | 4 | 549.35 | 157.12 | 单层参数丰富仍属逐点，约3.50倍 |
| 1600×1067，双 BasicTone | 1 | 559.57 | 564.04 | 无可靠收益，未并行 |
| 1600×1067，Preset | 1 | 13.73 | 13.97 | 无可靠收益，未并行 |
| 511×47，BasicTone | 1 | 4.08 | 4.41 | 未达到宽度门槛，不能宣称改善 |
| 512×15，BasicTone | 1 | 1.34 | 1.40 | 未达到行数门槛 |
| 512×16，BasicTone | 4 | 1.40 | 0.53 | 门槛两侧验证通过，但绝对耗时很小 |
| 512×47，BasicTone | 4 | 4.12 | 1.82 | 小条带仍有收益，生产机器需进一步复测 |

6000×4000 主源288,000,000字节（274.66MiB）；16行 RGB float 的单层条带像素本体为1,152,000字节（约1.10MiB）。并行各条的输入/输出、池空闲槽会同时占预算，实测该项登记 scratch 峰2,304,000字节；不能把“16行输出”解释为只允许一份16行分配。此指标不包含原生、WIC、完整主源和所有托管对象。

计时包括算子、分块、量化、每行预算采样与 SHA256；排除源 SHA、RAW解码、TIFF容器、文件系统、WIC、ICC、UI和网络。正式 `Parallel.For` 的 worker 上限为4，但遇到多个独立任务与原生库内部线程，仍会竞争。不要按64GB/16GB显存直接提高 worker 数；先为单图延迟、批量吞吐、取消延迟和像素相等做多机验证。

## 5. CPU / GPU 调度、资源所有权与缓存

实际 Windows GPU 接线位于 `App/Services/MatchV4BackendResolver.cs`，注入 `PixelTart.MatchV4.Dx12/Dx12ColorMatchComputeBackend.cs`，检测设备并运行 smoke test。Core 的 `GpuCapabilityDetector` / `GpuColorMatchComputeBackend` 是默认占位，不能用它们单独判定正式 EXE 没有 GPU 后端。GPU 也不承担全部 RAW、WIC、ICC或普通调色栈。

`MatchV4PixelExecutor.ExecuteAsync` 保持 transform 身份，GPU 内存不足或执行异常时回退 CPU，取消继续抛出；回退类型和阶段进入结果。DX12 运算包含上传、GPU计算、读回，部分分类及映射仍在 CPU。存在回退代码及模拟用例不等于本轮进行了物理设备拔除/驱动复位验证；RTX5060Ti 的独立 V4 GPU吞吐、GTX1650 真机和设备丢失恢复均 **UNVERIFIED**。

| 现有约束 | 实现位置 | 能保证什么 / 不能保证什么 |
| --- | --- | --- |
| 专业重工作互斥1 | `ProfessionalRawResourcePolicy.HeavyWork`；解码、专业输出、HQ/细节等调用者 | 限制这些调用者同时做重工作；不是全产品 CPU 优先级调度器，不能约束所有 `Task.Run` 和原生线程 |
| 单 master512MiB、预览64MiB、最大tile4096/4MP | `ProfessionalRawResourcePolicy` | 专业路径的准入与局部限制；超过预算明确拒绝，未缩位深/尺寸。非全产品RSS硬上限 |
| master总1GiB、detail192MiB、登记总2GiB | `StudioGlobalResources.Store/Pin/RetainBuffer` | 登记缓存按时间序淘汰、被pin/在途引用不强行释放；Work不可作为普通缓存淘汰。未登记托管对象、原生/WIC/驱动内存仍可能使RSS超标 |
| 专业HQ预览≤4份/96MiB | `ReferenceColorWorkspaceViewModel.HqPreview.cs` | 缓存key含源摘要、DecodeKey、方向、完整定义、edge和质量；返回克隆带租约。V3即时胶片另路，不套用此缓存命中结论 |
| 可见细节512块/64MiB | `ReferenceColorWorkspaceViewModel.RawPreview.cs` | key含源、完整定义、版本、zoom/DPI/区域/quality；140ms合并请求，超预算区域明确保留代理；revision防旧帧发布 |
| 普通源≤3项/估算128MiB | `ReferenceColorWorkspaceViewModel.cs::LoadSourcePreviewAsync` | 路径、stamp、SourceHash匹配；估算按4B/px，对RGB48/RGBA64/float可能低估，需后续按实际格式核算；保留单幅超预算图片 |
| 分析4项、灯箱100项/64MiB | `ReferenceColorWorkspaceViewModel.Analysis.cs`、`.ViewingTable.cs` | 分析弱引用图片身份；灯箱登记租约并按序淘汰。各模块存在独立策略，尚无统一服务级缓存目录 |

现有取消/版本丢弃值得保留：`ActivateTargetAsync` 的 `_activationRevision`，`EnsurePreparedCurrent` 的目标/定义/版本一致性，`UpdateProfessionalViewportAsync` 的 detail revision，`TetherReferenceModeViewModel` 的渲染 revision 和 CancellationToken。下一步应在这些已存在合同上收口“取消并等待→停止发布→释放”；无需为统一形式重写所有 ViewModel。

按像素数估算硬件预算时，还需同时考虑源RGB16、float master、处理输出、UI显示、WIC/原生临时区，不能只算最终成片：

| 理论像素数 | 单份float RGB MiB | 专业解码28B/原始像素估算 MiB | 对当前策略的意义 |
| --- | ---: | ---: | --- |
| 24MP | 274.66 | 640.87 | 单master可容纳，但同一时刻多个完整副本仍显著占用2GiB进程预算 |
| 42MP | 480.65 | 1121.52 | 单master尚低于512MiB，但28B准入估算已超过1GiB专业解码门槛，可能明确拒绝 |
| 60MP | 686.65 | 1602.17 | 两个专业门槛均不满足；64GB机器也不会自动放行 |

这只是公式计算，实际准入使用相机原始宽高而非标称有效MP。`ProfessionalRawDecoder.Decode` 在 `Unpack` **之后**才核查28B估算；目前不足以证明超大输入在分配原生解包内存之前已被拒绝。低内存/高像素测试应覆盖这一阶段。家用64GB/RTX5060Ti不能消除现有准入限制，公司GTX1650也不能用同一显存上限；后续按实际可用内存、前台/后台任务角色制定生产档位，同时保留现有2GiB回归。

## 6. 本轮真实 RAW、导出与资源证据

本机 RTX5060Ti 16GB/64GB已读硬件清单；本节before01/after01实际测量分别绑定在53bd重新构建的基线包（产品代码继承8b11）与ab16阶段候选，为普通 Windows x64 Release 的两个不同 Sony RAW，复制到不同目录同名 `FRAME.ARW`，兼容管线，非合成 RAW。见 [新版测量](evidence/after01-MEASUREMENT.json)、[交付验证](evidence/after01-DELIVERY.json)、[资源采样](evidence/after01.resources.json) 及旧版对应 `before01-*`。

已验证的范围 **PASS**：两原片读取；B曝光+1.25；送选中间TIFF16与方向/ICC；服务HTTP下载并解码客户JPEG；客户确认v1/r5后摄影师主版改-1.50；重启后客户确认亮B、摄影师暗B与手选A分离导出；真实 TIFF 原生RGB16摘要核对。HTTP下载/解码不是浏览器实际显示，`customerBrowserDisplayed=false`；真实手机也未验。原片、真实成片不纳入Git证据附件。

| 实际场景 | 旧基线 | 新候选版 | 解释 |
| --- | ---: | ---: | --- |
| 首全幅生成 ms | 1254.61 | 1184.60 | 各一轮，不能据此宣称引擎全面提速 |
| 送选至上传可用 ms | 3231.97 | 3153.41 | 包含两个RAW与中间产物、代理；并非单一行算法基准 |
| 调色阶段私有内存中位 MiB | 810.73 | 847.28 | 新版并未证明降低持续内存 |
| 调色私有内存峰 MiB | 972.40 | 976.73 | 两版均在2GiB守卫以内 |
| 调色工作集峰 MiB | 1028.90 | 1014.76 | 取样与OS工作集；不是长期泄漏证明 |
| 调色CPU累计秒 | 100.97 | 101.14 | 阶段长度130.37/127.56秒，不是持续100%CPU |
| 调色读/写 MiB | 2529.46 / 530.24 | 2530.29 / 530.50 | 可用于后续定位重复源摘要/代理/导出读写，不擅自删一致性校验 |

全机GPU采样包含其他应用：新版中位2%、最大91%、显存最大1744MiB；旧版最大58%、3481MiB。不能归因到光镜，也不能当作 GPU 优化前后成绩。候选版真实过程未触发2GiB保护，不等于保证任意多图/大分辨率/复杂图都不会超限。

第七次提交2f2d仅为图库接线增加刷新通知：RC2两次窗口截图曾显示0项，实际DB已有1项，属于提交后视图未刷新，不是RAW解码或像素缓存错误。新增通知在导入claim成功后发出，页面隐藏时合并、返回可见时刷新；Core30+WPF1专项通过。RC3 解压版在同一素材库读到同一 AssetId、1张缩略图与总数1，见[证据](evidence/workbench/verified.json)及[最终记录](07_REFACTOR_RESULTS.md)，首轮未开库的LIBRARY_OFFLINE仍作为旧阶段边界保留。

## 7. 验证边界与后续顺序

1. **P1，资源准入覆盖**：以实际像素格式修正普通源缓存预算；量化图池、WIC、原生主片和UI输出同时存活的情况。先加可观测诊断与压力证据，再决定统一预算接口。维持2GiB回归，不强制GC；64GB机器生产预算可以单独调研，不能直接替换低内存回归合同。
2. **P1，ICC失败可信提示**：为 `WpfSelectionProxyRenderer.LoadOrdinaryImage` 无声回退建立可复现 profile 用例，确定应拒绝送选还是提示待处理。核对 WIC 与 LCMS 标准对照后实施；不能靠关闭色彩转换获取速度。
3. **P1，取消与线程竞争**：连续拖动、切片、批量RAW与送选同时运行，分别采样排队/运算/提交延迟。确认过期帧丢弃后在途任务确实停止且资源租约归零；现有HeavyWork不具交互优先级，后台出口可能阻塞新预览。
4. **P1，真实显卡范围**：对RTX5060Ti与GTX1650分别跑固定transform的CPU/GPU误差、吞吐、显存预算、驱动故障回退；预算应基于可用显存而非型号字符串。当前只读硬件清单及接口合同不能替代这些成绩。
5. **P2，域/生命期合同**：在现有 `WorkingColorSpace`、ProfessionalRawContract、DecodeKey、版本和pin/retain上完善类型边界，逐路径确认代理借用、返回新图、缓冲Dispose责任；不得统一成错误的“所有float均线性”。

**PARTIAL**：两张RAW、重启交付和受控行基准具实证；多张大RAW同时打开、长时间连续滑杆、批量多栈导出与模块高速切换的综合峰值/帧延迟尚未形成完整矩阵。公司机GTX1650、物理显示器ICC、相机/胶片标定、真实浏览器绘制、GPU设备丢失以及跨硬件生产预算均 **UNVERIFIED**。本轮没有以减少画质、缩短功能或放宽像素门限换取优化。

## 8. RC4 输出校验

[旧包对照](evidence/before01-DELIVERY.json)和[RC4 输出记录](evidence/rc4-DELIVERY.json)中的同名 RAW 来自两个不同目录。A 是 3880×2608，B 是 4608×3072。两份 HTTP JPEG 的文件和解码 RGB 摘要与基线一致，B 1600×1067、A 1600×1076。六份 TIFF 的尺寸、方向 1、16 位、嵌入 ICC 摘要、未降位的 RGB16 与文件 SHA-256 均逐项一致。

| 输出 | 画面与身份 | SHA-256 前 12 位，依次为文件、RGB16 |
| --- | --- | --- |
| approved-control、first、second | 客户确认 B +1.25 EV，重开两次导出均等于亮版对照 | `bbebbea13a16` / `455ec26720e6` |
| current-main、reopen-main | 摄影师修改后的主版 B −1.50 EV | `f0ef1aed62f3` / `ad50141ac644` |
| a-control | 手选 A，与同名 B 独立 | `0cb04ac3d83a` / `f4248d7540e3` |

B 的两版显示灰度均值 97.99 和 42.73。均值只作辅助辨认，实际判断依据是版本、源摘要与 RGB16。ICC 摘要相同只证明本次输出所嵌入的配置相同，不能证明显示器校准、所有相机矩阵或绝对色准。独立[工具箱 6 张 RAW 转 JPG](evidence/rawbatch/RC4.json)为两个原始样本各三份，质量 90、原尺寸，6 张输出均匹配 RC3，源摘要未变。该路径没有覆盖复杂局部堆栈的多图 TIFF 批量导出。

## 9. 普通版色彩变体与单独图像测试

[后补 3 项](evidence/tests/rc4/image-check.json)使用原有测试和仓库可分发夹具。16 份输入包含 13 个 JPEG、2 个 TIFF 和 1 个 PNG，有 3 个带配置文件，其中 1 个 EXIF 方向 6。已实际提取并核对源摘要、方向转换后尺寸，另用固定输入记录 PNG、TIFF、JPEG 的独立解码摘要。2 项通过。此次阶段提取不能代替所有色彩数值容差、监视器显示或历史照片对照。

第 3 项 `ColorToolsFilmWorkflowTests.WideToolsMaskUndoVariantResourceDraftFilmAndPublishing` 仍失败。原有 160×112 Display P3 TIFF 夹具未进入 `LinearDocumentEditing`，提示照片无法读取。`ReferenceColorWorkspaceViewModel.ColorManagement.cs:16–33` 的 `CreateManagedColorVariantAsync` 主体位于 `#if WHOLE_APP_DIAGNOSTIC`，`RAWSelectionAssistant.csproj:140` 需要单独显式构建。普通版未启用。不能由这个现象断言所有 TIFF 都不可读，也不能把诊断版转换能力当作本次成品功能。后续应将 P3 导入与受控色彩变体两个步骤分开验收。
