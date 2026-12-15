# RC7 公司机第一阶段 · 引擎审计

2026-12-15 以 performance/guangjing-rc6 的回执 4ed2a1eee263026bd9b0167f7ed76dd2997fc707 为父提交，产品基线 6d133e2822490decfa6683c59e8288187ea2ae15。两个远端同仓，重新 fetch 后 RC6 未前移。公司工作分支 color/guangjing-rc7-company 单独检出，保留原工作树和协作服务。基线和候选在独立目录构建，测试工程和发布包分别记录源码版本与二进制摘要。

## 摄影师工作方式

简易模式用右侧线性图层直接编辑。专业模式在照片下方、胶片条上方保留二维有向无环图，右侧编辑被选节点。复杂路由切回简易显示 38 DIP 锁定组。两个模式共享同一变体的处理版本、历史、图与高精度导出。Capture One 是两种模式的显影质量和色彩参考，DaVinci Resolve Color Page 用作专业节点交互参考。入口和实测范围见 [06](06_PROFESSIONAL_NODES.md)。未移用 C1 的曲线或相机配置文件。[外观比较与参考来源](04_C1_BENCHMARK.md)分别记录外观、数值参考与绝对色准的证据。

## 为什么 RC6 不能直接放开并行图

StudioGraphRenderer.Render 把输入当成显示 sRGB，效果由旧工具回调计算，后续复合受该约定约束。高位深描述存储精度，不能决定原色、传递函数或白点。若只放开字符串检查，线性数据会被送入显示域曲线，且同一混合公式会在不同编码中产生不同亮度。原有 DocumentWorkingRendererV2 执行的是线性 D50 文档的有限串行工具，按节点枚举不能表达 base 与 layer 的不同祖先。RC7 保留旧检查，原执行器显式拒绝 PV8。新的执行计划只接收通过版本、域、参数和拓扑校验的图。

| 审查位置 | 核对结论及处理 |
|---|---|
| StudioNodeGraph、ProfessionalRawLocalEdits | 图结构版本与处理版本分开，按有效边拓扑执行。沿用源坐标、方向、裁切和翻转，冻结时完整保存节点、边、强度、空间及蒙版。断路按现有路由规则回源，非法连接拒绝提交。 |
| ProfessionalRawDecoder、LibRawDecoder、SonyYccRawDecoder | 常规 Bayer 与特定 Sony YCbCr 分流。相机白平衡在解码器应用。原生上下文在独立 RGB16 结果创建后释放。特殊竖片只认已有 0.22.2 分流及其实际输出域。[03](03_SONY_RAW.md) |
| ProfessionalRawPipeline、RawWideOutputV1 | 源摘要、解码键与主图绑定。显式宽域 Bayer 从 LibRaw 线性 D65 输出，经精确输入 ICC 到 D50。保留前端整数范围限制。已发布的共享主图只读，新解码的独占缓冲可做有界转换。 |
| RawMatchTiff16ProductPipeline | 历史仿色及 GPU 路径有各自输入条件。新线性变体不借用该路径的 sRGB 像素或 GPU 成绩。[08](08_GTX1650.md) |
| DocumentWorkingRendererV2、LinearRgbColorScience | 先确定几何与线性样本，再执行每像素 DAG，显示及写文件分别从线性文档取值。Bradford、原色和节点约定见 [02](02_WIDE_GAMUT_PIPELINE.md)。 |
| GraphInteractiveCache、LeasedPreviewBufferCache、StudioGlobalResources | 小代理按源与上游依赖寻址。租约保护读取，临时数组先记预算，取消不发布半帧。预算不覆盖进程内所有 WIC、CLR、原生解码或驱动内存，独立监测进程私有字节和系统工作集峰值。 |
| WPF 编辑器、导出与客户冻结记录 | 新建同级变体，拒绝旧显示工具冒充线性工具。胶片条、详情和导出使用确认记录中的身份和配方。冻结与主变体分开验收。 |

## 公司机记录

Windows 10 专业版 10.0.19045，i5-12400F 6 核 12 线程，物理内存 34,189,107,200 字节。显示输出为 GTX 1650 4096 MiB，驱动 32.0.15.7270，NVIDIA 报 572.70。另有未输出画面的虚拟显示适配器。Win32 实际桌面为单屏 3840×2160、60 Hz、144 DPI 即 150%。主屏 DC 的 GetICMProfileW 返回 sRGB Color Space Profile.icm，SHA-256 为 2b3aa1645779a9e634744faf9b01e9102b0c9b88fd6deced7934df86b949af7e。该关联无法证明面板校准或 HDR 输出。构建用工作区 .NET SDK 10.0.302，运行时 10.0.10，PowerShell 7.7.0，Python 3.13.13，Git 2.54.0.windows.1。环境变量仅对验证进程生效。

## 证据边界

按 [开源先行规则](../../color-science/open-source-first/POLICY.md) 先固定 [运算对照](evidence/linear/NODE_COMPARISON.md) 和独立数值结果，再加入新处理版本。ICC 入口另见 [RGB48 实验](evidence/linear/ICC_INPUT.md)。沿用既有二进制的许可和对应源码交付规则。未移入 C1、GPL 研究实现、私人原片或截图。RC6 的恢复、缓存、暗室、GPU、大图库、工作流、测试、发布及 NODES、MIXED、RESOURCES 记录作为基线，历史结果与公司复测分别列示。[回归](09_TEST_RESULTS.md) · [发布](10_RELEASE_RESULTS.md)
