# 光镜本体功能矩阵

基线 `53bdddd1f531220d3b9b6f882f3393492fb2c7a4`，本轮 RC4 源码 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`。总览按业务范围判断，逐模块条目给出入口、数据、服务、联动与恢复依据。文末按实际构建分场记录。详见[全量与补验](evidence/tests/rc4/README.md)和[交付验收](07_REFACTOR_RESULTS.md)。

“已实现”仅指下述明确边界内有产品接线；“部分实现”表示目标的一部分有接线或验收；“实验阶段”表示需要显式选择或研究门禁；“规划阶段”表示没有当前正式接线；“入口缺失”表示当前本体无可定位用户入口；“故障”只用于有具体失败来源的事项。状态可以并列，不能以一个模块的名称覆盖内部差异。

`App`、`Core`、`Lib` 分别简写仓库目录 `src/RAWSelectionAssistant/`、`src/RAWSelectionAssistant.Core/`、`src/PixelTart.Modules.AssetLibrary/`。`R` 是 `Core/Utilities/AppDataPaths.cs` 计算的当前运行根：普通版通常为 `%LocalAppData%/KitaoPhotoSelector`，显式隔离根、历史兼容根和验收根不同。`L` 是用户打开的 `.ptlibrary`。主库 `R/Data/pixel-tart.db`、素材库数据库、暗室工作文件、选片服务数据根及档期服务根分别拥有数据；不能用同名项目或文件名替代 GUID、源摘要和版本绑定。

## 模块总览（24项）

| 编号 | 用户模块 | 当前本体状态 | 主要边界与缺口 |
| --- | --- | --- | --- |
| 01 | 工作台 | 已实现；业务聚合部分实现 | 有导航、最近项目、任务、档期聚合；不是全部子流程已验 |
| 02 | 项目管理 | 已实现；跨模块身份有专项验证 | 项目、预约、策划、暗室并非一个存储对象 |
| 03 | 工作日历 | 已实现；移动端部分实现 | 桌面预约/关联和家用真机编辑往返已有；手机新建未交付 |
| 04 | 策划中心 | 部分实现 | 原生 15 区可定位。RC4 已核对两分镜和素材张数。团队工作台仍在旁支 |
| 05 | 素材库 | 已实现；联机入库后的列表刷新本轮已修复并实测 | RC3、RC4 同库接收图与计数真实可见；多库完整体验仍部分验证，不等于 Eagle 全能力 |
| 06 | Eagle 接入 | 本体入口缺失 | 已有外部独立插件线索；不是本体数据集成成果 |
| 07 | 灵感与自由画布 | 已实现；部分目标规划阶段 | 引用、图层、画笔、收藏、快照和导出已有；PDF/CMYK 等未交付 |
| 08 | 联机拍摄 | WatchFolder/同库交接已实现并有本轮实证；机身 SDK 规划阶段 | RC4 监控目录已按两个分镜收片并联动档期。机身控制未验 |
| 09 | 归片与文件管理 | 已实现；旧式客户 RAW 匹配有场景缺口 | 索引/匹配/安全复制与编辑交接存在，处理图回收不证明原始 RAW 名匹配 |
| 10 | 暗室 Color Studio | 已实现；完整设计及科学验收部分实现 | 双模式、节点、蒙版、变体、工作文件及导出已有；完整物理显示未验 |
| 11 | RAW 图像处理 | 部分实现；有机型实证 | Bayer 和特定 Sony RAW 2 有对应实证，不能泛化所有 RAW |
| 12 | 参考仿色 | Stable 已实现；V4 Beta 实验阶段 | CPU/GPU 特定域比对不等于所有色域、机型和显示输出通过 |
| 13 | 灯箱观片 | 已实现；性能/物理交互部分验证 | 固定变体的中性 sRGB 代理；不改变导出像素，不是原图细节 |
| 14 | 即时胶片 | 已实现；材料及数值门禁部分实现 | 冻结输入、显影新变体及生产桥接存在；模拟不是相机硬件 |
| 15 | 普通胶片及相框 | 内建创意胶片已实现；外部引擎实验/不可用 | 内建后端限定 8 位 sRGB；Spektralab 不可用，IP 资源授权另计 |
| 16 | 在线选片 | 本地/私网 v1 已实现；生产云部分/规划 | 创建、代理、发布、锁定、刷新有接线；多租户、计费等未交付 |
| 17 | 客户交付 | 冻结版本交付已实现且有实导 | 客户 B 亮、主 B 暗、手选 A 已分离；本轮网页绘制/真人确认未验 |
| 18 | 摄影收支 | 部分实现 | 本地金额、类别、关联、附件与 CSV 有接线；不是完整财会系统 |
| 19 | 项目历史 | 已实现 | 继续项目、恢复身份；暗室文件仍需单独保存和校验 |
| 20 | 工具箱 | 已实现；批量水印为 Preview | 整理、RAW 转 JPG、压缩、发布、模板拼图；不把隐藏卡片当正式能力 |
| 21 | 授权与版本 | 部分实现；依赖真实授权配置 | Cryptolens、DPAPI、版本/权益存在；未配置明确不可用，禁止生产 Mock |
| 22 | 设置帮助系统服务 | 已实现；发布门禁未全闭环 | 设置、日志、通知、恢复和生命周期；教程历史代码不等于新用户入口 |
| 23 | 团队协作及同步 | 移动档期部分实现；策划协作不在本体基线 | 旁支已做 LAN 团队试点但未集成；没有通用全产品云同步 |
| 24 | 仓库其他正式能力 | 浏览器采集等已实现；若干研究能力未正式化 | Native Messaging、发布配方、视觉检索等分别列证据；不混入研究通过 |

## 01 工作台

- **入口与业务：** `App/MainWindow.xaml` 主侧栏工作台；`App/ViewModels/MainViewModel.cs` 的页面状态、项目历史集合及任务入口。读取近期项目、档期、提醒和任务，不自建另一套项目。
- **服务、来源与保存：** `App/Services/ApplicationCompositionRoot.cs::CreateAsync` 装配 `WorkbenchScheduleService`、`ProjectHistoryService`、`TaskEngine`、`NotificationCenter`；预约、项目及任务分别来自主 SQLite，最近页面等写 `settings.json`。
- **联动、重开与错误：** 最近项目进入归片/策划/日历；刷新读取各自仓储，不能将工作台统计作为唯一数据源。数据库迁移失败由组合根明确报错并保留备份，空列表不代表历史数据被删除。
- **证据与缺口：** `docs/validation/product-functional-closure-20261112/FUNCTION_STATUS.md` 的 WB-01 证明历史普通 EXE 冷启动和主导航可见；不是 24 项业务全通过。本轮另跑了新建、档期、策划、联机和历史导航，未覆盖全部工作台交互。

## 02 项目管理

- **入口与业务：** 工作台、归片项目名/新建、项目历史继续、日历关联项目及策划总览。`App/ViewModels/MainViewModel.cs` 的 `SaveCurrentProjectAsync`、`ContinueProjectAsync`；`MainViewModel.OnlineSelection.cs::ResumeWorkflowProjectAsync` 只恢复指定真实项目，不建同名替代。
- **服务、来源与保存：** `Core/Models/ProjectModels.cs::PhotoProjectRecord`、`Core/Services/ProjectHistoryService.cs::UpsertAsync/LoadVisibleAsync/LoadAllAsync`、`Core/Services/Database/SqliteDomainRepositories.cs`。主库项目/来源关系优先，历史 JSON fallback 由服务保留；预约、策划文档、Studio 工作文件各自保存。
- **联动、重开与错误：** `WorkflowProjectId` 桥接归片、暗室及选片；`SourceOnlineSelectionProjectId` 不能指向另一相册。名称必填先于昂贵导出，恢复时项目不存在、工作文件归属不符明确拒绝；不能只改一个 GUID 就视为项目迁移。
- **证据与缺口：** 家用 `home-selection-delivery-20261212/REPORT.md`、公司 `company-selection-target-identity-20261130/REPORT.md` 及 `tests/RAWSelectionAssistant.WpfTests/IndexedStudioPhotosTests.cs`。已有普通重开身份实证，不代表每一种跨库、迁移或并发编辑均已验。

## 03 工作日历

- **入口与业务：** 主侧栏工作日历、工作台档期、预约详情与快速编辑。`App/Views/WorkCalendarView.xaml`、`App/ViewModels/CalendarViewModels.cs`，支持预约时间、状态、缓冲、冲突、关联项目、资料与提醒。
- **服务、来源与保存：** `Core/Services/Bookings/BookingWorkflowService.cs`、`Core/Services/Database/SqliteShootBookingRepository.cs`、`SqliteBookingDocumentRepository.cs`、`SqliteReminderRepository.cs`。主库持久化预约及修订；`src/Guangjing.Schedule.Server/Program.cs` 提供已授权设备读取和 PUT 已有预约，独立 `Schedule:Root` 必须与期望库绑定。
- **联动、重开与错误：** 日历进入同项目策划、资料或收支；提醒 scheduler 在组合根启动。设备授权、ExpectedRevision、MutationId 与请求摘要区分幂等重试和冲突；手机/PC时区不能混用，服务失败保留输入、不假报成功。
- **证据与缺口：** `docs/validation/home-acceptance-20261122/native-final/REPORT.md` 与 `PHONE_BIDIRECTIONAL_FINAL.json` 已有 f84 家用真人手机→PC→手机修订往返，早期 11/16 NeedsLogin 不再是所有环境的当前状态。公司新部署仍有自己的证书/网络条件；手机新建预约没有在当前服务路由中找到实现。`Version220BookingDomainTests`、`BookingCalendarSafetyClosureTests` 为相关测试入口。

## 04 策划中心

- **入口与业务：** 主侧栏策划中心总览，项目历史/预约深链接进入同工作区；`App/ViewModels/PlanningCenterViewModel.cs::LoadAsync/EnterTetherAsync`、`.Overview.cs`、`.Document.cs`、`.Resources.cs`、`.Docx.cs`。原生区域包括概览、文字、镜头、参考图、情绪板、灯位图、服化道、设备、人员、场地、档期、当天时间表、预算、文件、文档内容；不是 15 个独立应用。
- **服务、来源与保存：** `Core/Services/Projects/PlanningCenter.cs::PlanningProjectStore.LoadAsync/SaveAsync`，`PlanningDocument*`、`PlanningImageStorage`、`PlanningProjectCopyStorage`；常规落点 `R/Data/ProjectPlanning/<projectId>.planning.json` 与自有图片/引用副本。镜头、视觉参考、画布快照有各自稳定身份。
- **联动、重开与错误：** `PlanningExecutionContextService.BuildAsync` 连接联机拍摄；`PlanningCanvasSnapshot` 固定引用画布版本，更新要手动；DOCX/PDF 为适用子集。保存/切换先 Flush；源缺失、链接目标失效、占用或格式不支持要保留草稿和旧文件。`PlanningShotLinkLifecycle`、`.ShotLinkRepair.cs` 负责链接恢复。
- **证据与缺口：** `PlanningFoundationWpfTests`、`PlanningProjectPackageWpfTests`、`PlanningDocxAtomicReplacementTests`、`PlanningOwnedCanvasTests`；`docs/validation/home-r55-planning-canvas-20261030/FINAL_REPORT.md` 等是各自来源的历史证据。最新团队布局、共享、交付受众与现场笔记本报告属于策划分叉，**不在 53bdddd1**；见 [分支核对](evidence/product-docs.md)。完整 Word/WPS、所有排版保真及当前基线整段原生15区复验未闭环。
- **本轮增量：** `a7805501` 修复策划/分镜等 writer 在本次临时文件被占用、清理失败时不能释放保存锁的问题，旧版故障复现后 `green-planning` 19/19 通过。RC3 普通窗口新建项目、关联档期、创建策划/一条分镜、导入参考项目副本并保存；只读核对 ProjectId/BookingId/DocumentId/ShotId 与副本 SHA-256。该场未明确当前镜头。RC4 另用两分镜测试，详见下文。

## 05 素材库

- **入口与业务：** 主侧栏素材库，经 `App/App.xaml.cs` 注册 `AssetLibraryModule`；`Lib/AssetLibraryPage.xaml`、`AssetLibraryViewModel.cs::ImportAsync/RefreshAsync`，提供库、项目/文件夹、标签、智能查询、评分收藏、重复管理、检查器与查看器。
- **服务、来源与保存：** `Core/Services/AssetLibrary/AssetLibraryContainerService.cs`、`SqliteAssetLibraryRepository*.cs`、`AssetLibraryIdentityResolver.cs`；`L/database/asset-library-v16.db` 和库配置。Reference 保存源引用，Managed 保存自有副本；摄影师标注由 `PhotographerAnnotationStore` 与身份桥接管理，不借用客户确认字段。
- **联动、重开与错误：** 通过 LibraryId/AssetId/源摘要进入暗室、自由画布、策划和联机交接；初始化/暂停/恢复、旧查询迟到结果受生命周期控制。缺失文件重新定位、库离线/占用、重复冲突和跨库操作分别处理，删除引用不等于删除源照片。
- **证据与缺口：** `AssetLibraryEagleLayoutReconstructionTests`、`CanvasFavoriteAppAcceptanceTests`、`docs/validation/company-r55-collage-favorites-20261109/FINAL_REPORT.md` 及浏览器采集实际入库回执。Eagle 风格布局是参考目标，不能声称全兼容；旧规范中的元数据缺口需以当前仓储回填路径逐项再核，不靠规范的旧状态直接判当前故障。
- **本轮修复与实证：** RC2/RC2b 联机图已进库（AssetItems=1、桥接 Ready），`07d-library.png` 却仍显示 0；这是本轮发现的真实界面刷新缺口，未按“导航通过”掩盖。`2f2d506b` 使交接提交成功后发送 LibraryId 通知，由 `AssetLibraryWorkspaceHost.NotifyLibraryChanged` 合并隐藏期间的刷新请求，回到可见同库后 `RefreshPendingChangesAsync → RefreshForSessionAsync` 重读现有查询。RC3 原窗口创建库、接收后切回，目视截图中 `ARCH_0002.jpg` 640×480 缩略图、侧栏与底栏计数均为1；只读观察器 AssetId 与 DB 一致，主库/库均 integrity=ok、外键0。证据及原截图 SHA 见 [工作台核对](evidence/workbench/verified.json)。这只证明该同库普通路径，不升级所有筛选/跨库/大图库路径为已验。

## 06 Eagle 接入

- **入口与业务：** 在当前 `src` 中没有可定位的 Eagle API/插件连接入口；`Eagle` 命中主要是验收计数和交互参考。`docs/product/eagle-reference/` 定义研究与行为契约，不是产品集成代码。
- **服务、来源与保存：** `docs/architecture/SOURCE_INDEX_20261123.md` 记录过外部 `<外部插件目录>/kitao-visual-indexer/manifest.json`、`index.html`、`core.cjs` 和 `V39_QA_HANDOFF.md`。它是独立 Node/HTML 插件线索，不受当前本体构建、主库或测试自动覆盖；本轮未读取该外部路径。
- **联动、重开与错误：** 未发现当前本体把 Eagle 图库对象映射为 LibraryId/AssetId、执行增量同步和重开恢复的合同。外部插件的运行根、模型任务、错误及图库写入要在其真实版本单独核验。
- **证据与缺口：** 状态为**本体入口缺失/外部集成待核**；既有索引仅声明外部插件测试线索，不能计为本轮通过，也不据此删除或覆盖外部成果。

## 07 灵感与自由画布

- **入口与业务：** 素材库灵感托盘/自由画布及策划画布引用。`Lib/AssetLibraryPage.Canvas.cs`、`Lib/FreeCanvas/FreeCanvasView.cs`、`.Favorites.cs`、`.Usage.cs`；对象、文字、图形、笔触、分组、蒙版、选择、锁定、撤销及画板导出。
- **服务、来源与保存：** `Core/Services/AssetLibrary/InspirationTrayService.cs`、`Core/Services/FreeCanvas/CanvasDocument.cs::CanvasDocumentStore.SaveAsync/LoadAsync`、`CanvasFavoriteStore.cs`；画布保存到库 database 目录下 `canvases/<id>.json`，对象自有资源/引用由 StorageRoot 与身份记录管理。
- **联动、重开与错误：** 暗室主变体进入画布，策划引用固定快照，后续更改显示更新而非偷换；收藏和“已用”是引用/当前文档派生状态。源缺失保留对象位置，保存失败不覆盖旧文件，跨库同 AssetId 不混淆。
- **证据与缺口：** `CanvasWorkflowAcceptanceTests`、`CanvasUsageStateTests`、`CanvasProductClosureWpfTests`；`company-r55-workflow-20261102/FINAL_REPORT.md`、`company-r55-collage-used-20261109/FINAL_REPORT.md`。PNG/JPEG已接线；PDF、CMYK、透视自由变形及物理压感不是当前已交付承诺。

## 08 联机拍摄

- **入口与业务：** 主侧栏联机拍摄，关联项目/当前镜头，设置看守目录并启动。`App/ViewModels/TetherCaptureViewModel.cs::InitializeAsync/StartAsync/StopAsync/ApplyExecutionContextAsync`，代理优先监看、标注、比较、备份和交接。
- **服务、来源与保存：** `Core/Services/Tethering/CameraContracts.cs`、`WatchFolderCameraAdapter.cs`、`TetherSafeCopyService.cs`、`TetherLibraryHandoffService.cs`；主库 TetherSessions/TetherAssets/TetherAnnotations 等，缓存位于 `R/Cache/Tether*`，实际接收目录/可选项目和备份副本另记。
- **联动、重开与错误：** 镜头上下文来自策划，照片进入库/暗室/选片；恢复会话重建关系和状态。文件稳定检测、迟到预览、取消、复制冲突、标注冲突及目标缺失有独立状态，不因“文件事件收到”就宣布复制完成。
- **证据与缺口：** `home-tether-selection-20261123/REPORT.md` 与 `HANDOFF.md` 记录普通 EXE 到片/交接/重开范围；`Version230WatchFolder*Tests` 和 `Version230TetherSafeCopyTests` 是相关测试。None/WatchFolder 不是 USB 机身 SDK；真实快门、对焦、曝光、电池/存储、A7M4 实机掉线重连没有由这些回执补齐。
- **本轮普通 Release：** candidate03 没有打开素材库，实际为 Stable/Preview Ready/Processing PartiallyCompleted、`LIBRARY_OFFLINE`；packed01、RC2/RC2b、RC3 建库后均交接 Ready，保存一个 Reference 资产和项目关联，操作 AttemptCount=2（从1开始，首次领取任务自增，不能据此推断重试）。RC3 已修复入库后的可见列表刷新。这些场次 `CurrentShotId=null`、CapturedAssets=0、BookingAssetLinks=0，故只确认项目/素材库关系，未声称按镜头/档期照片自动分配；看守项目复制和备份选项均未开启，参考图项目副本不是到片备份。

## 09 归片与文件管理

- **入口与业务：** 归片工作区来源→索引→匹配→复制/报告；“筛选编辑”把索引中的 JPEG/RAW 交给暗室。`App/ViewModels/MainViewModel.cs::ScanAsync/MatchAsync/CopyAsync`、`MainViewModel.OnlineSelection.cs::EditIndexedProjectAsync/IndexedStudioPhotos`。
- **服务、来源与保存：** `Core/Services/MediaIndexService.cs`、`RawIndexService.cs::ScanAsync/LoadCacheAsync`、`RawMatchService.cs::MatchAsync`、`RawCopyService.cs`，`Core/Services/FileOperations/` 的规划、校验、执行和撤销日志。主库媒体索引、项目来源及决策优先；旧 Indexes JSON 是兼容层。
- **联动、重开与错误：** `SelectionWorkflowSourcePolicy` 避免客户回收将处理图中间目录替代原来源；新索引编辑上限100张、项目身份不符或另一个暗室批次必须拒绝。复制应经目标冲突、校验、原子提交和任务终态，不能把排队视为落盘。
- **证据与缺口：** `RawIndexServiceTests`、`RawMatchServiceTests`、`Version210RecoveryCoordinatorTests`；公司 JPEG 普通链见 `company-functional-integration-20261116/CURRENT_REPORT.md`，家庭 RAW 编辑/交付见12/12报告。该报告仍记录旧式名称 RAW 匹配 `NotFound`，输入为处理后的 FRAME.tif；这不影响冻结版本暗室交付，却不证明按名复制原始 RAW 已走通。

## 10 暗室 Color Studio

- **入口与业务：** 主侧栏暗室、归片筛选编辑、素材库照片和联机完整仿色。`App/Views/PhotoGradePageView.xaml` 及 `.R53/.R54` 等 partial，`App/ViewModels/ReferenceColorWorkspaceViewModel.cs`；简易/专业共用编辑器、栈、节点、蒙版、变体、裁切、比较与撤销。
- **服务、来源与保存：** `Core/Services/Projects/ColorStudioRenderPipeline.cs::Render`、`ColorStudioToolProcessor.cs`；`ColorStudioSessionStore.cs::SaveCheckedAsync/LoadAsync` 保存 `.ptstudio.json`，`StudioVersionRepository.cs::LoadAsync/SaveAsync` 保存版本目录/修订，含源身份、工作流、配方、冻结客户绑定。
- **联动、重开与错误：** `ReferenceColorWorkspaceViewModel.Session.cs::SaveSessionAsync/LoadSessionAsync`、`.Identity.cs`、`.Versions.cs` 连接库/源摘要/版本。导出、拼贴和送选捕获明确版本；预览采用取消与 revision/最后结果门禁。丢源、并发保存冲突、格式/预算失败不可静默回退成另一照片。
- **证据与缺口：** 公司12/11报告有正常RAW曝光、画面、保存/退出与裁切提示；家用12/12有重开与像素导出。`ColorStudioStateClosureTests`、`WorkspaceSaveRecoveryTests`、`ConfirmedStudioSelectionTests` 为测试入口。历史 R54 综合 WPF 测试在旧新基线均停于同一控件查找，不可记作全通过；完整设计、所有节点、物理拖拽/DPI/屏幕色准未被专项回执覆盖。
- **普通版边界**　`CreateManagedColorVariantAsync` 的实现位于 `WHOLE_APP_DIAGNOSTIC` 内。普通 Release 的 [Display P3 变体测试](evidence/tests/rc4/image-check.json)未进入线性编辑。不能将显式宽域变体记为普通版已完成。
- **本轮普通入口：** packed01 自动化在找“导入”控件时受阻，该失败保留；RC2/RC2b/RC3 通过归片“筛选编辑”载入合成 JPEG。RC2 关闭触发未保存对话框，原 stage 09 为 BLOCKED，随后同进程保存工作文件并正常退出；RC2b/RC3 已把保存加入步骤，15/15 通过且退出码0。工作文件只有一个外部源目标、SourceHash匹配，未把这段 JPEG 操作说成真实 RAW 色彩验收。真实双 RAW 送选/三路导出另由 before01/after01 等证据证明。

## 11 RAW 图像处理

- **入口与业务：** 暗室加载 RAW、索引编辑、灯箱代理、RAW 转 JPG。`Core/Services/RawToJpeg/LibRawDecoder.cs`、`SonyYccRawDecoder.cs`，`Core/Services/Projects/RawMatchTiff16ProductPipeline.cs::DecodeFrozenMasterAsync/DecodeUprightFrozenMasterAsync/ExportAsync`；主图、代理和全幅输出分域。
- **服务、来源与保存：** 普通 Bayer 使用既有 `raw_r.dll`，专门 Sony YCbCr RAW 2 在旧库拒绝后走受身份/编码条件约束的 `KitaoSonyYcc0222.dll`；固定0.22.2源码、接口与许可随 `Core/Native/SonyYcc/`。`AtomicTiffWriter`、`TiffStreamValidator`、`HighPrecisionExportRows` 写 TIFF16 与回执，不修改相机原片。
- **联动、重开与错误：** 工作文件保存 RAW 定义、处理版本、源摘要和旋转；导出重新验证身份。预算/不支持编码/解码失败明确停止，不能用嵌入JPEG当完整RAW。并行影调优化仅点独立 BasicTone 等适用条件，保持16行结果预算和输出顺序。
- **证据与缺口：** `company-raw-darkroom-20261211/decoder/README.md` 及主报告：公司 ILCE-7M4 Lossless Compressed RAW 2，旋正3080×4624、+1EV与独立计算对照。`home-selection-delivery-20261212/REPORT.md` 的家用普通ARW重复字节/像素一致与加速实测；家中25张Sony样片没有特殊编码，混合项目留公司机。`RawMatchTiff16ProductPipelineTests` 等不是全机型、色卡或物理校准证明。

## 12 参考仿色

- **入口与业务：** 暗室参考图/仿色，联机参考模式；旧版工作区高级匹配引擎可显式选 MatchV4Beta。`App/ViewModels/TetherReferenceModeViewModel.cs` 与 `.Graph/.Develop`，`ReferenceColorWorkspaceViewModel.RawExport.cs`。
- **服务、来源与保存：** 稳定参考方案和栈持久化于工作文件/方案；`App/Services/MatchV4BackendResolver.cs`、`Core/Services/Projects/MatchV4ProductSession.cs`、`MatchV4PixelExecutor.cs`、`src/PixelTart.MatchV4.Dx12/Dx12ColorMatchComputeBackend.cs` 连接 Beta CPU/DX12。
- **联动、重开与错误：** 匹配参数、引擎/空间/处理代次和种子随版本冻结；预览/导出走对应合同。GPU不可用、执行/显存异常有CPU回退；域不匹配在GPU前拒绝，而非偷换空间。
- **证据与缺口：** `company-raw-darkroom-20261211/gpu/README.md`：GTX1650、编码16位sRGB主图路径、320×215预览的CPU/GPU最大差1.37e−6及三种注入回退；不是实时全分辨率普遍性能证明。三空间数学对照另见 color/README，HDR/PQ/HLG显示和真实设备丢失未验。`ReferenceMatchV4Tests`、`MatchV4NumericalTests` 等不能将 Beta 升级为默认Stable。

## 13 灯箱观片

- **入口与业务：** 暗室灯箱/观片页，固定所选变体、位置、缩放、旋转、展示光。`App/Views/StudioViewingTableView*.cs`，`ReferenceColorWorkspaceViewModel.ViewingTable.cs::PinSelectedViewingVariants/PrepareViewingTableAsync/SetViewingPlacement`。
- **服务、来源与保存：** `Core/Services/Projects/ViewingTableState.cs`，工作文件的 Layout/ViewTable 保存目标、变体、源和配方摘要、摆放；代理缓存受资源预约和版本身份限制，最长边至多1600，逐渐就绪。
- **联动、重开与错误：** 固定的是特定变体，后改主版不会偷偷更新；中性观片与导出配方分离。目标缺失、源变、预算不足逐项失败并保留其余项目，取消/释放不允许迟到结果发布。
- **证据与缺口：** `company-r55-lighttable-reclaim-20261103/FINAL_REPORT.md`，历史选择保留/工具条和重开回归；相关 `ReferenceColorWorkspaceViewModel.ViewingTable` 与测试能定位。照片页曝光时隐藏光片缩略图触发问题已在公司候选改为仅可见时准备；不能据此称灯箱全部物理输入/DPI已验。

## 14 即时胶片

- **入口与业务：** 暗室左侧即时胶片、相纸选择、右侧参数及显影；`App/Views/InstantV3Editor.xaml`、`InstantDevelopmentView.cs`，`ReferenceColorWorkspaceViewModel.InstantV3.cs/.InstantFilm.cs/.LightPrint.cs`。
- **服务、来源与保存：** `Core/Services/Projects/InstantV3/InstantV3ProductPipeline.cs`、`InstantInputRecipe.cs`、`LegacyRawInstantInput.cs`；输入来源、相纸/边框、随机种子及冻结配方写入新变体/工作文件，显影系统节点锁定。资源权利见 `Core/Resources/InstantColor/RIGHTS.md` 等，不由“定稿”授予许可。
- **联动、重开与错误：** 已调图选择原图/当前输入后冻结；新显影保留旧变体，继续调色和导出采用已保存定义。生成取消、预算、源变或资源缺失不得发布半成品，也不能悄悄把旧版本重新随机。
- **证据与缺口：** `tests/RAWSelectionAssistant.WpfTests/BatchEightInstantFilmProductTests.cs` 和 `ColorToolsFilmWorkflowTests.cs`；12/11公司报告属于实际RAW/交付主线，不涵盖每种相纸显影。历史数值失败、科学准入及第三方IP边框需沿用各自状态；虚拟出片动画不构成硬件验收。

## 15 普通胶片及相框

- **入口与业务：** 暗室胶片资源/相框、创意胶片变体；`App/Views/PhotoGradePageView.FilmResources.cs`、`ReferenceColorWorkspaceViewModel.FilmResources.cs/.FilmBackend.cs/.FramePhotoPreviews.cs`。
- **服务、来源与保存：** `Core/Services/Projects/PixelTartFilm.cs`、`FilmBackendContract.cs::FilmBackendRegistryV1`、`OriginalFrameLibrary.cs`；内建配置、种子、相框身份保存在版本，原创框资源及权利见 `Core/Resources/OriginalFrames/`。
- **联动、重开与错误：** `FilmBackendBindingV1.Validate` 绑定源变体/源摘要/配方摘要、引擎及资源版本；当前可用后端为 `guangjing-existing-film`，8位编码sRGB、D65、保留alpha，不是实测负片/反转片。未知后端或不支持域直接拒绝。
- **证据与缺口：** `FilmResourceClosureTests` 和 `ColorToolsFilmWorkflowTests`；R5.5定稿中的联名框不等于可分发授权。Registry 明确 Spektralab 不可用，GPL/资源/域门禁未完成；不能将研究引擎列为正式可点击胶片能力。

## 16 在线选片

- **入口与业务：** 主侧栏在线选片或暗室发送客户选片；`App/Views/OnlineSelectionView.xaml`、`ViewModels/OnlineSelectionViewModels.cs`、`OnlineSelectionHttpWorkflow.cs`，创建→代理→上传→规则→发布→链接→刷新客户结果→同步归片。
- **服务、来源与保存：** `Core/Services/OnlineSelection/SelectionWorkspaceStores.cs`、`SelectionProxyJpegService.cs`、`SelectionUploadQueue.cs`、`HttpOnlineSelectionWorkflow.cs`；桌面 `R/OnlineSelection/workspace.json` 与代理/Prepared目录，HTTP/凭据在 App 基础设施。`src/PixelTart.SelectionApi.Server/Program.cs` 与 `LocalDevSelectionRepository.cs` 保存独立服务状态、修订、锁定确认和请求日志。
- **联动、重开与错误：** 相册ID、SelectionAssetId/ImageId、WorkflowProjectId与版本/修订分别校验；发布、重试、撤销、过期、锁定不使用同一个状态。`NoneOnlineSelectionProvider` 明确未配置；HTTP成功状态本身不替代响应身份验证，丢响应按同一操作读回恢复。
- **证据与缺口：** 11/22 f84 系统Chrome用户确认+PC原生收回/重开已有；12/12同机HTTP首图下载/解码实测为新测量边界，**没有测网页实际绘制或真人网页勾选**。`OnlineSelectionHttpAppAcceptanceTests`、`OnlineHttpResultGuardTests`、`OnlineSelectionPersistenceWpfTests`；当前LocalDev/私网单摄影师不等于公网多租户、收费、PIN、水印、备注、原图下载已交付。

## 17 客户交付

- **入口与业务：** 暗室导入/导出菜单中客户所选、普通主变体/手工所选；`App/ViewModels/ReferenceColorWorkspaceViewModel.CustomerSelection.cs::ExportCustomerSelectionAsync/ValidateConfirmedExportAsync`，普通所选走既有 `ExportAsync`。
- **服务、来源与保存：** `Core/Services/Projects/StudioConfirmedVersionBinding.cs` 与 `StudioEditVersion` 冻结客户所见版本；`MainViewModel.OnlineSelection.cs::CopyPreparedStudioTargetsAsync/AcceptOnlineSelectionWorkflowAsync` 核对送选侧车、源/输出摘要并持久回写，工作文件保存客户相册与完整目标清单。客户确认不与手工checkbox或当前主变体共用语义。
- **联动、重开与错误：** 客户导出读取冻结快照，主版改暗不覆盖亮版；保存失败、未知素材、相册不符、部分目标缺失或源变立即阻断客户交付，重试保留原请求完整版本。导出回执绑定目标/版本/源/结果，先校验再昂贵处理。
- **证据与缺口：** `home-selection-delivery-20261212/REPORT.md/DELIVERY.json/REPEATS.json`：重开后客户B +1.25EV、主B −1.50EV、手选A，三次18份TIFF逐组字节一致；B为4608×3072，A3880×2608。`company-raw-darkroom-20261211/bayer/RESULTS.json` 是公司Bayer横竖同名源的独立证据。**特殊SonyRAW2 B与普通Bayer A混合重开三导出**仍需公司机；不能把已验单张特殊RAW与已验Bayer交付拼成该混合项目通过。

## 18 摄影收支

- **入口与业务：** 主侧栏摄影收支及预约收支。`App/Views/FinanceView.xaml`、`ViewModels/FinanceViewModel.cs::RefreshAsync/SaveAsync/DeleteAsync/ExportAsync/OpenForBookingAsync`；收入/支出、类别、付款状态、对方、币种、附件及月摘要。
- **服务、来源与保存：** `Core/Services/Business/BusinessServices.cs::FinanceService`、`Core/Services/Database/SqliteBusinessRepositories.cs::SqliteFinanceRepository`、`BusinessSchemaMigration.cs`；主库 FinanceTransactions/FinanceCategories，金额用最小货币单位，项目/预约存稳定关联。
- **联动、重开与错误：** 预约进入关联收支，过滤及摘要从库刷新；非法金额/币种/分类、丢失附件、导出路径错误须独立反馈，不能以界面总额代替会计账本或跨币种核算。
- **证据与缺口：** `Version230Rc3BusinessCoreTests` 及11/12 FUNCTION_STATUS 的FIN-01仅自动检查范围；当前基线原生增删、附件、导出与独立重开整段未在本轮验。税务、发票、银行对账和多用户财务不在已实现范围。

## 19 项目历史

- **入口与业务：** 主侧栏项目历史/继续处理，工作台最近项目。`App/ViewModels/MainViewModel.cs`、`Core/Services/ProjectHistoryService.cs::LoadVisibleAsync/LoadAllAsync/UpsertAsync`；项目记录、来源、选择输入、摘要和继续点。
- **服务、来源与保存：** 主库 Projects/ProjectSources及关联，旧 `R/Projects/projects.json` 为服务兼容回退。`settings.json` 最近名称/页面不是项目数据库；Studio工作文件及版本库也不由一条历史记录包办。
- **联动、重开与错误：** 继续同一项目后按保存的工作文件恢复暗室，客户关联保持。历史隐藏/归档、项目缺失、损坏工作文件、最近页面失效需要有效恢复入口且保留原文件，不新建替身制造恢复成功。须注意JSON兼容读取在IO/权限/JSON错误时实际记录日志并返回空历史；空列表不能证明真实无数据，也不是完整可见错误反馈已实现。
- **证据与缺口：** 11/22 f84 和12/12普通进程完整关闭重开已有对应项目/输出实证；11/12 HIST-01只证明当时基础历史，不能覆盖后续所有导出。全量旧版本历史、迁移数据和跨设备恢复未被本轮静态阅读证明。
- **本轮增量：** 五次工作台场次均可在历史页定位同一合成项目，并由落盘主库核对其档期、策划、联机会话归属。RC3 还保存独立暗室工作文件后退出；这不等于项目历史自动保存全部暗室状态，也没有完成全部历史格式的恢复回归。

## 20 工具箱

- **入口与业务：** 唯一工具箱及至多四个固定工具。`Core/Models/ProductToolboxPolicy.cs::Catalog/ProductionCatalog/Normalize`、`ProductQuickToolLayout.cs` 明确正式与Preview；正式整理图片、RAW转JPG、批量压缩、发布导出、模板拼图，参考仿色被一级页策略过滤时不重复卡片。
- **服务、来源与保存：** `OrganizeService`、`Core/Services/RawToJpeg/`、`BatchCompression/`、`Publishing/PublishingExportService.cs`、`ExportRecipes.cs`；组合根装配相应 TaskCoordinator，任务/请求/配方分别保存，输出与源路径分开。
- **联动、重开与错误：** 任务中心跟踪计划、执行、取消和恢复；输出文件冲突编号/原子写入、失败摘要、源安全和重试由对应服务执行。工具固定布局保存在设置/快捷工具仓储，不能把旧路由可查视为新正式卡片。
- **证据与缺口：** `ProductToolboxPolicyTests`、`ProductToolboxWpfTests`、`RawBatchTaskRecoveryClosureTests` 等。`Watermark` 当前 `FeatureAvailability.Preview`，应与发布流程中已实现水印区分；所有工具在当前包下逐项物理操作未在本轮运行。

## 21 授权与版本

- **入口与业务：** 授权与版本页、授权设置/密钥输入及功能权益提示。`Core/Services/LicenseService.cs`、`LicenseProviderFactory.cs::Create`、`ProjectEntitlementService.cs`；版本来自构建属性和实际程序集，不能用报告HEAD替代产品SHA。
- **服务、来源与保存：** `CryptolensLicenseProvider`、`LicenseConfigurationService`、`DpapiLicenseStorageService`；配置及凭据在运行根授权目录，DPAPI属于当前Windows账户；不读取或上报本任务无关凭据。
- **联动、重开与错误：** 免费/专业权益影响来源和业务限制；未配置或配置不全返回 `UnavailableLicenseProvider`，生产默认拒绝Mock。验证失败、离线/过期、DPAPI账户不符不能默认为授权成功。
- **证据与缺口：** `LicenseProviderFactory` 的显式防Mock分支可静态证明；公司报告含免费第二来源拒绝。真实收费/许可证后台、所有激活/离线/续费路径及本轮真实许可证验收没有凭此完成，不自动使用测试许可证提高产品状态。

## 22 设置、帮助与系统服务

- **入口与业务：** 设置、帮助、版本、任务中心、通知；`MainViewModel.cs` 设置模态及Help命令，`Core/Services/SettingsService.cs`、`App/Views/HelpWindow.xaml`。主题、最近页面、路径、快捷工具与模块偏好分别保存。
- **服务、来源与保存：** `ApplicationCompositionRoot.CreateAsync` 负责数据库迁移/备份、`TaskRecoveryService`、`RecoveryCoordinator`、审计/通知及scheduler；`App/App.xaml.cs`、`MainWindow.xaml.cs` 负责实例/关闭生命周期。日志、缓存、备份在R对应子目录，不能与运行材料或用户原件混为可清理目录。
- **联动、重开与错误：** 关闭要等待当前作用域任务、保存revision并处理取消/失败；临时Unloaded与最终Dispose不同，单实例以确切运行根与所有权判定，不枚举杀同名进程。设置损坏、数据库迁移失败、恢复冲突必须可解释且保留旧数据。
- **证据与缺口：** `root-cause-fixes-20261117/HANDOFF.md`、11/22关闭取消/双根共存报告及12/12正常进程/入口退出。教程存在历史源码，既有交接要求保留教程退役，不据此重开强制教程。发布安装器、所有DPI/无障碍、全关闭边界仍非本轮通过。
- **本轮增量：** `206f018b` 修复联机工作区偏好目录无效或写入中断后的保存可重试（`green-tether` 14/14），不是所有设置后端已统一治理。RC3 正常关闭为 PASS；RC2 最初未保存模态阻塞与后续补充保存退出分开保留。退出同步等待、所有后台负载退出及共享资源最终所有权仍列架构风险。

## 23 团队协作及同步

- **入口与业务：** 当前基线有移动档期服务、在线选片和本地跨模块同步；`Core/Services/Sync/SyncSemantics.cs` 是语义/合同，不是一个可用的全产品云同步实现。策划四席评审、可编辑LAN工作台、共享到团队属于独立分支。
- **服务、来源与保存：** 当前档期服务用主库预约revision及设备授权；客户服务独立相册状态；本地身份桥接/标注CAS各有存储。当前基线缺少 `App/Services/Planning/PlanningTeamShareClient.cs`、`PlanningCenterViewModel.TeamShare.cs` 等策划旁支新增文件，不能为它们填当前本体保存路径。
- **联动、重开与错误：** 当前已实现部分按GUID、revision、operationId幂等；没有把全部策划/画布/暗室/收支自动跨机合并的统一通道。策划旁支第一阶段线上改动未回写原生文档，实体第二设备证书/路由与用户本人修改仍有边界。
- **证据与缺口：** [谱系核对](evidence/product-docs.md) 给出 merge-base及提交差。`origin/feature/planning-share-to-team-20261127` 报告有同实体机A普通EXE→B独立Chrome→重开同房间；12/10 laptop报告仍待真实B本人加入、触控板修改与A读回，普通Edge默认信任有实测证书错误。这些是**旁支已做/部分故障与待验**，不是当前基线已集成或可直接全树合并。

## 24 仓库其他正式能力与研究边界

| 能力、用户入口 | 产品实现与数据归属 | 联动、重开、错误与证据/缺口 |
| --- | --- | --- |
| Chrome右键/批量侧栏采集 | `extensions/`、`src/Guangjing.BrowserCapture.NativeHost/`、`src/PixelTart.BrowserCapture.Contracts/`；`Lib/AssetLibraryViewModel.BrowserCapture.cs`、`Core/Services/AssetLibrary/BrowserCaptureJournal.cs`；Native Messaging→当前用户专用管道→素材库，待处理IndexedDB与桌面journal分别持有 | CaptureId/源摘要/实际AssetId幂等；原图403不偷采缩略，跨项目重复仅新增关联；`docs/validation/chrome-batch-r2-real-chrome-20261111/FINAL_REPORT.md` 与11/10五项报告为历史真实Chrome证据。本轮未调用浏览器、注册插件或重验 |
| 发布配方与多配方导出 | `Core/Services/Publishing/ExportRecipes.cs`、`PublishingPresetStore.cs`、`App/ViewModels/PublishingExportViewModel.cs`；配方与请求持久化，任务引擎执行asset×recipe计划 | 文件夹/命名冲突/取消/进度复用既有安全链；ICC/EXIF及TIFF能力按各编码路径限制，不能由“发布”名称推断完整印刷流程 |
| 素材视觉分析、颜色检索、重复查找 | `Core/Services/AssetLibrary/VisualAnalysis/`、`Duplicates/DuplicateFinder.cs`、`Lib/AssetLibraryViewModel.P3QueryComposer.cs`；特征和引用写库，源图只读 | 组织/智能查询/重复引用保护；不等同AI语义模型、自动人脸精修或Eagle插件接入；特征版本与失效需要各自测试核对 |
| LUT、SDR显示ICC、第二显示器监看 | `Core/Services/Tethering/LutServices.cs`、`Core/Services/Tethering/DisplayMonitorServices.cs`、`App/Views/ClientMonitorWindow.xaml`、`PhotoGradePageView.ColorManagement.cs` | LUT/监看偏好、参考缩放与显示设置独立；已有历史双屏报告不覆盖当前设备。12/11 GPU报告只确认SDR ICC接线，无独立PQ/HLG/HDR交换链实证 |
| 3D色彩、Face Lock、Rapid Compare及其他设想 | 当前有 `App/Views/ColorSpace3DViewport.cs`、比较/几何/采样合同和部分VM；旧家用交接同时记载多项PARTIAL | 不以类存在证明完整原生渲染、生产人脸检测或全部冠军标注持久化；Pocket/通用云、AI剔片、Skin Studio、Look DNA等只见规划/基础合同的范围，不列正式完成 |

## 首轮至 RC3 的历史验收

本轮各段保留实际产品版本，不将后来版本的截图冒充早期版本通过。工作台 RC3 实际 EXE 版本为 `2.3.0+2f2d506b2a826087a6f5076669fa7aeb203a5108`；它补齐“联机入库后在素材库真实看见照片”，没有覆盖本报告中仍标未验的浏览器客户页面、机身 SDK、跨机协作、财务整段及物理色准。

| 场次/链路 | 实际结果 | 验证边界 |
| --- | --- | --- |
| candidate03 工作台 | 10/10 操作 PASS；29项落盘一致性检查 PASS。 | 未开素材库，接收到片预览成功、入库 PartiallyCompleted/LIBRARY_OFFLINE，不能记入库通过。 |
| packed01 工作台 | 13 PASS、1 BLOCKED；39项一致性检查 PASS。 | 开库交接 Ready；暗室自动控件定位受阻，保留原结果。 |
| RC2 工作台 | 13 PASS、1 BLOCKED；42项一致性检查 PASS。 | stage09 关闭被未保存对话框阻塞；同 PID 后续保存、校验工作文件 SHA 和 exit0 单独补验。素材库原截图仍0，界面显示 FAIL。 |
| RC2b 工作台 | 15/15 操作 PASS；41项一致性检查 PASS。 | 已先保存再正常退出；DB有1张但原截图仍0，界面刷新 FAIL，不因操作数通过改写。 |
| RC3 工作台 | 15/15 操作 PASS；43项一致性/观察绑定检查 PASS；列表目视 PASS。 | 与库中同一 AssetId 的缩略图与计数1真实可见；该阶段截图 SHA=`1d8437aa05f3ab8719b8c73ffaa052f88858d551c7a1083eaf5625742679480a`。仍未选择当前分镜、未打开到片备份。 |
| 本轮同名双 RAW 交付 | 客户确认亮B、后改暗主版B、另手选A，退出重开后的对应导出有图像/像素证据。 | 与上述合成 JPEG 工作台分场次；旧式 RAW 名匹配 NotFound 保留，客户浏览器实际显示/真实手机未验。 |

`evidence/workbench/verify.py` 只读既有 JSON/SQLite（URI mode=ro），校验身份、源/看守/项目副本摘要和完整性；它不启动产品、不将 DB Ready 当界面刷新证明。RC3 的原 PNG 另行实际查看，目视结论绑定原图 SHA 并记录在 `verified.json`。已逐张查看所附截图。RC3、RC4 的图库图顶栏含本机路径，未上传，保留原始 PNG 和 SHA 对账。

全量自动测试与专项结果分别保留在 [测试清单](evidence/tests/README.md)。本次另直接只读核对已落盘的 `full-rc3` 六份 TRX：**3762通过、168失败、91跳过（4021）**；`extra-rc3` 17份 TRX 合计 **53通过、20失败、1跳过（74）**。这些是执行记录，失败没有因独立补验或截图通过而抹去；测试总表已保留 RC2 和 RC3 的实际差异，不能把旧全量改名为 RC3 全仓通过。24个模块中未在本轮普通入口验证的行为，仍按上述模块条目保留 PARTIAL/UNVERIFIED，不因一段演示通过整体升级。

## RC3 的补充实测

- 08、22 已实测[保持监控直接关闭](evidence/workbench/WATCH_CLOSE.md)，接收与入库已完成时正常退出，仍需覆盖复制、备份、解码在途的关闭。
- 10、11 在正式 EXE 的可见“评分筛选”中选择 5 星，仅余 B，重置后两张均可见。方向键连续切换 32 次，A、B 顺序和采样正确。曝光滑杆 6 次拖动，两次重新启动后，B 的曝光与变体、A 的零曝光及两图星级均保留。见[补测记录](evidence/stress/README.md)。
- 16 从[受控 503 故障恢复](evidence/retry/README.md)后用正常重试按钮上传，服务只保留一份素材。在线选片页未找到主动取消上传的按钮，准备阶段和上传阶段分开记录。17 的 HTTP 下载、确认与重开导出按[独立交付项目](evidence/rc3-DELIVERY.json)核准。未启用浏览器或手机。

## RC4 实际功能与限制

| 关联模块 | 普通 Windows x64 入口与结果 | 状态与边界 |
| --- | --- | --- |
| 01–05、08–10、16、19、22 | [全新项目](evidence/workbench/RC4.json)完成工作台创建、档期、策划、参考图、图库、到片、历史、已索引照片进暗室、保存、选片页、回库、切页及关闭。15/15 操作通过，43/43 一致性检查通过。[库页观察与原图哈希](evidence/workbench/RC4.json)真实显示同一素材、文件名、640×480 与计数 1 | PASS 于该范围。未指定当前分镜，未启用备份，选片此页未连服务 |
| 03–05、08 | [另建双分镜项目](evidence/shot-workbench/RC4-RESULT.json)，从乙开始收 B，点击上一个回到甲收 A，返回策划打开概览。12/12 阶段、14/14 核对项通过，退出 0 | PASS。两个同档期资产关联，两个 Ready 身份桥，概览显示 2 张，未自动勾成已拍完。首场观察过早及退出观察异常[单列](evidence/shot-workbench/RC4-first-attempt.json) |
| 09–11、16、17、19 | [两个目录同名 RAW](evidence/rc4-DELIVERY.json)有独立的客户确认、主版调整、关窗重开和 6 份 TIFF16，选片服务返回的两张 JPEG 均已真实下载解码 | 冻结版本 PASS。旧 RAW 归档匹配仍 FAIL。浏览器实显、真人签收、整项目归档恢复 UNVERIFIED |
| 11、20 | [工具箱 RAW 转 JPG](evidence/rawbatch/RC4.json)，A330 和 A550 各三份独立副本，原尺寸、质量 90，6/6 成功，退出 0 | PASS 于两种输入。多机型、长队列仍 PARTIAL |
| 16、22 | [准备送选的主动取消](evidence/cancel/README.md)在恢复布局未找到可操作的旧版入口，两个进程正常退出。RC3 的 503 重试另有证据 | 普通入口 BLOCKED。[组件补验](evidence/cancel-command/README.md)通过，首张准备后停止，清理并重新交接两张。组件使用观察桩，未向网络提交 |

RC4 六个测试工程合计 3770 通过、166 失败、91 跳过。[非通过逐项表](evidence/tests/rc4/final01/candidate-failures.tsv)同时包含失败与未执行。普通窗口、组件测试和静态审计分别限定，未将多场实测拼为一次完整客户项目。

## 复核规则与本次结论

1. 每条运行结论保持其产品源码、机器、输入与证据层级；源码祖先进入基线证明代码谱系，不证明历史EXE就是当前EXE，也不证明所有路径本轮已验。
2. 11/12“42子流程”是历史总表，不覆盖后续11/22手机闭环、公司RAW2或12/12冻结客户交付；同样后续专项通过也不将该旧总表全部升级。
3. R5.5设计定稿是目标与交互合同，标为“后续/研究中/需授权”的内容不能被文档标题变成产品能力。策划分叉已有可审查成果，当前缺的是安全集成与同源码验收，不能简单判定“没做过”。
4. 当前最明确的本体成果是摄影工作流与身份/版本安全、已有素材库/画布/原生策划、WatchFolder、选片v1、可追溯RAW及三类交付；最明确的缺口是独立策划协作线未进入基线、Eagle本体接入无入口、机身SDK/通用云/部分科学与实机门禁未闭环。
