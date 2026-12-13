# 核心身份、数据流与保存恢复

2026-12-13 审计从 `53bdddd1f531220d3b9b6f882f3393492fb2c7a4` 起，九次产品修改止于 RC4 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`。本文按各场实际版本核对模型、代码、隔离数据库与归档。最后两项补上分镜冻结和概览去重。[回归与交付结果](07_REFACTOR_RESULTS.md)提供构建、提交和验证索引。

状态约定：**PASS** 为所列范围内真实验证；**PARTIAL** 为仅部分链路有证据；**FAIL** 为已观察错误；**UNVERIFIED** 为尚未实测。源码有字段或测试文件，不代表用户全流程已经通过。

## 运行根与权威边界

`R` 表示 `Core/Utilities/AppDataPaths.cs` 的当前运行根。普通 `KitaoPhotoSelector.exe` 通常为 `%LocalAppData%/KitaoPhotoSelector`；当前候选快捷入口为独立隔离根。`PIXEL_TART_ISOLATED_RUNTIME=1` 与绝对 `PIXEL_TART_ISOLATED_RUNTIME_ROOT` 才启用普通程序的隔离覆盖；验收版、开发版和旧根各有专门规则。不能仅凭 EXE 名字推定数据根。

`L` 表示用户明确打开的 `.ptlibrary` 目录。`AssetLibraryContainerService` 定义 `library.manifest.json`、`database/asset-library-v16.db`、`assets/managed`、`previews` 等位置；它不是主库内的一张素材表，也不是一个 EXE 旁自动生成的图库。`S` 表示选片 HTTP 服务自己的运行/数据根，与桌面 `R/OnlineSelection` 分离。公开链接凭据和本机受保护配置不能放入审计报告或 Git。

| 数据种类 | 当前权威来源 / 具体入口 | 更新、冲突与关闭重开规则 |
| --- | --- | --- |
| 原始 RAW/JPEG、外置参考文件 | 用户源路径；素材默认引用导入。`AssetItem.SourcePath` / `ImportMode`；`FrozenRawMaster.ValidateSourceAsync` 校验 RAW SHA-256。 | 原片不是预览缓存。移动、离线或摘要改变时应明确缺失/冲突，不按名字找一张替代。显式 ManagedCopy 才由库托管副本，项目拷贝和备份是另外的输出。 |
| 项目及归片来源/选择 | 正常装配下 `R/Data/pixel-tart.db` 的 `Projects`、`ProjectSources`、`SelectionInputs`；`ProjectHistoryService → IProjectRepository → SqliteProjectRepository`。 | `UpsertAsync` 在事务内写项目与子记录，按 GUID 更新；来源相册不允许被另一个相册改绑。`ListAsync` 重建项目，但仍有逐项目读取子表的 N+1 查询。无 repository 时 `R/Projects/projects.json` 是历史兼容实现，不是正常主库的并列权威。 |
| 档期、联系人、人员、附件、提醒 | 主库 `ShootBookings`、相关 booking 表；`SqliteShootBookingRepository`、`SqliteBookingDocumentRepository`、业务/提醒 repository。 | 档期的可选 `ProjectId` 是关联，不是名称查找。业务状态由服务校验，不能将档期标题改名视为新项目。取消/延期/送选/交付并非一个状态字段可随意等价映射。 |
| 策划文档、摘要、参考、档期和当前镜头 | `R/Data/ProjectPlanning/{ProjectId:N}.planning.json`，`PlanningProjectState`、`PlanningDocument.Package`；实现入口 `Core/Services/Projects/PlanningCenter.cs` 的 `PlanningProjectStore`。 | 保存按项目读取最新状态、更新 `Revision`、暂存后替换；正文和 `DocumentId` 属于同一项目。`.planning.json.draft` 保存待恢复编辑；`LoadDraftAsync` 校验项目及分镜身份。`PlanningCopyRecovery` 处理项目副本恢复。单个文件锁不是跨主库、分镜和图片的整体事务。 |
| 分镜清单及镜头参考 | `R/Data/ProjectShots/{ProjectId:N}.shots.json`；`ProjectShotCatalog` / `ProjectShotStore`，定义在 `ProjectShotExecution.cs`。 | `ShotId` 稳定、`ProjectId` 必须一致；按 `Revision` 更新，归档不是改名。与策划参考更新通过 `CommitShotEditAsync` 协调。`a7805501` 改为清理异常时仍释放 writer gate，正式文件和遗留暂存文件分别保留；见后文复现范围。 |
| 策划正文图片、项目参考副本、项目包 | `ProjectPlanning/images/{DocumentId…}`、`project-copies/{ProjectId}/{DocumentId}/…`，具体路径由 `PlanningImageStorage` / `PlanningProjectCopyStorage` 生成；包和 `.package-imports` 日志由 `PlanningCurrentRootImport` 管理。 | 副本带项目、文档、引用身份和内容摘要。外部重连不应删除旧来源或旧副本。包导入有分阶段日志、安装归属与提交恢复，不能用 ZIP 已解压当导入完成。 |
| 联机会话、接收记录及标注 | 主库 `TetherSessions`、`TetherAssets`、标注表；`TetherSessionRecord` / `TetherAssetRecord` / `TetherAnnotationRecord`、tether repositories。 | 稳定检测、预览就绪、项目复制和入库分别有状态；预览成功不代表入库成功。会话保存停止状态，异常与离线保留错误码。标注同时有 `ExpectedLibraryRevision`，不能直接覆盖图库较新的标注。 |
| 联机到素材库交接 | 主库 `TetherAssetLibraryLinks` / `CrossModuleOperations` 加 `L` 的资产记录；`TetherLibraryHandoffService` / `IdentityBridgeRepository`。 | 幂等键 `tether:{TetherAssetId}:{LibraryId}`、独占执行锁、尝试 claim 与内容摘要共同限定操作；失败可重试。跨两个 DB 不是单一事务，库导入可能先成功，重试查回相同 AssetId 并修复链接。2f2d在claim完成后报告LibraryChanges，当前库页合并刷新；通知/刷新失败不逆转已提交导入。冲突不得自动改连。 |
| 素材元数据、星级、颜色、标签、组织关系 | `L/database/asset-library-v16.db`；`SqliteAssetLibraryRepository`、`PhotographerAnnotationStore`、`AssetLibraryIdentityResolver`。 | `(LibraryId, AssetId)` 与可选摘要定位素材；`AnnotationRevision` / `CompareExchangeAsync` 检查标注并发。缩略图、视觉分析不是原片。库关闭不应该把标注写入另一库。 |
| Eagle 素材/自由画布/参考关系 | Eagle 原库由外部软件拥有；光镜保存稳定引用及明确导入的项目副本。画布 `CanvasDocument` / `CanvasDocumentStore` 拥有画布文档，策划 `PlanningCanvasRevision` 保存独立可编辑快照和预览。 | 不把外部 ID 当成本地库 AssetId。画布被继续编辑不应回写历史策划快照；`CaptureCanvas` 序列化分离对象。外部文件缺失与项目副本仍可用应分别报告。 |
| 暗室编辑版本目录 | `R/Data/StudioVersions/{SHA256(identity)}.json`；`StudioVersionRepository`、`StudioVersionCatalog`、`StudioEditVersion`。 | OS 文件锁 + `Revision` 检查；同修订内容才保存，不同修订同内容可幂等返回。冲突保留 recovery JSON，用户选择加载/合并；跨库副本分配新版本 GUID 并记录 `OriginIdentity/OriginVersionId`。一个 source 上只有一个未归档主版本，主版本不是客户确认版本的替身。 |
| 暗室工作文件与会话恢复 | 用户所选路径，`ColorStudioSessionDocument`；`ColorStudioSessionStore.SaveCheckedAsync` / `LoadAsync`，以及 `ReferenceColorWorkspaceViewModel.Versions.cs`。 | 包含目标 ID、源路径/摘要、嵌入版本、目录修订、活动版本、选择与布局。`SaveCheckedAsync` 用 `.session.lock` 与预期文件指纹阻止其他实例覆盖；基础 `SaveAsync` 自身不是 CAS。`EmbeddedVersionsAuthoritative` 是显式会话策略，载入时需与目录修订冲突检查，不存在永远单向覆盖的规则。 |
| 本地选片相册、规则、资源、已确认回执 | `R/OnlineSelection/workspace.json`；`SelectionWorkspaceSnapshot`、`JsonSelectionWorkspaceStore`。 | 临时文件写完 flush、检查取消后替换；本轮目录失败释放锁，仅清理自己创建的临时文件。store的gate属实例内；上层 `MergeAndSaveAsync/GetStoreWriteGate` 对JSON路径另有进程内读改写门，能串行同进程相同规范路径的合并，不是跨进程CAS或整体revision。其他直接调用store及跨进程写者仍须独立审查。 |
| 服务上传确认、公开发布与客户确认 | `S` 的服务 repository 和签发配置，HTTP provider 负责协议；桌面保留本地代理、remote ID 和最终回执副本。 | 本地代理成功不等于服务确认上传；客户确认必须核对相册、图片一对一集合、SelectionVersion、Revision 和 locked。本轮 `RefreshCustomerResultsAsync` 先保存再发布 UI，写盘失败保留旧结果可重试。未用浏览器显示页面，HTTP 成功不能替代客户页面视觉验收。 |
| 送选冻结画面及客户交付绑定 | `R/OnlineSelection/Prepared/{WorkflowProjectId}/{BatchId}/{StudioTargetId}/…` 的 TIFF/回执；工作文件内 `StudioConfirmedVersionBinding` 和客户相册身份。 | `CopyPreparedStudioTargetsAsync` 先核回执和输出摘要再复制；`VerifyPreparedReceipt`、`PlanStudioSelection` 核项目/目标/源/版本。工作文件绑定独立的 `StudioEditVersion` 快照，摄影师以后改主版不会自动改写客户确认。缺冻结回执、错误源或摘要不符时阻止导出，不退到当前主版。 |
| 导出成品与任务恢复 | `StudioExportReceipt` / `StudioExportReceiptStore`、`ManagedExportFiles`、`ExportRecovery`；用户导出目录及管理任务目录。 | `ExportId`、输出摘要、版本、处理版本和完成状态绑定；拒绝覆盖已存在输出/回执。`Encoded → OutputCommitPending → Completed` 等阶段用于崩溃恢复；图像存在而回执未完成不能宣布交付成功。 |
| 摄影收支 | 主库 Finance 业务表，`FinanceTransaction` / `SqliteBusinessRepositories` / `FinanceService`。 | 金额采用 `AmountMinor`、币种和精度，可选 `BookingId/ProjectId`；不是按客户名/项目名追溯。未填写关联的历史收支不能自动推定属于某项目。附件文件仍有独立缺失风险。 |
| 索引、预览、设置、授权及日志 | `R/Indexes`、`R/Cache`、`R/settings.json`、`R/License`、`R/Logs`，各服务各自拥有；`Tasks/TaskSteps/OperationItems/UndoJournals` 管理任务和撤销状态。 | 索引/预览一般可重新生成，但任务暂存、冻结送选产物和已确认回执不能当缓存删。设置/授权不是图库记录，不应复制到 Git 作为复跑输入。日志需脱敏；任务排队或发取消不等于事务提交/结束。 |

## 13 个业务概念映射

以下按仓库实际类型映射，不新增一套总表或给所有对象强行改名。

| 概念 | 实际模型/字段与作用域 | 关系与边界 |
| --- | --- | --- |
| `ProjectId` | `PhotoProjectRecord.Id` / 主库 `Projects.Id`，`PlanningProjectState.ProjectId`、`TetherSessionRecord.ProjectId` 等引用。 | 摄影工作流的业务中心；`SelectionProject.Id` 是相册项目 ID，不能直接当它。`WorkflowProjectId` 负责桥接。 |
| `BookingId` | `ShootBooking.Id`，`PlanningProjectState.BookingId`、`FinanceTransaction.BookingId`、执行上下文 BookingId。 | 一个档期可关联项目，策划需明确 `LinkBookingAsync`；标题和日期相同不能代替 GUID。 |
| `PlanningDocumentId` | `PlanningDocument.Package.DocumentId` / `PlanningDocumentPackage.DocumentId`；`PlanningCenterViewModel.PlanningDocumentId` 投影。 | 属于 Package.ProjectId；文档图片、项目副本、DOCX 回写和画布快照都需校验文档身份。 |
| `ShotId` | `ProjectShot.ShotId`，`PlanningProjectState.CurrentShotId`，`ShotCaptureRelation.ShotId`。 | 镜头属于明确项目；“清单有一个镜头”不等于当前拍摄镜头已选中，更不代表接收照片已按镜头归位。 |
| `CaptureSessionId` | 当前实际字段 `TetherSessionRecord.Id`、`TetherAssetRecord.SessionId`。 | 会话与接收资产分别拥有 ID，可选 ProjectId；没有统一命名为 CaptureSessionId 的正式总模型。 |
| `AssetId` | 素材库 `AssetItem.AssetId` 与 `LibraryId` 成对；`TetherAssetRecord.Id` 和 `SelectionAsset.Id` 是另外两个域的资产/图片 ID。 | `TetherAssetLibraryLinks` 连接联机 ID 与库 ID；`StudioTargetId` 连接暗室与冻结送选；任何 GUID 相等都不能当成跨域默认映射。 |
| `PhotoId` | 正式模型中没有统一的全局 `PhotoId` 属性；照片在图库、联机、暗室、选片分别由 AssetId、TetherAssetId、target.Id、SelectionFinalItem.ImageId 表示。 | 不创建第二个无归属照片 ID。代码没有这个名称不代表没有照片身份；关键是持久桥接与源验证。 |
| `SourceIdentity` | `StudioVersionRepository.Identity(library,asset,hash)`：有库为 `library:{LibraryId}:{AssetId}:{sha256}`，外部源为 `external-sha256:{sha256}`；`FrozenRawMaster.SourceSha256`。 | `MatchTransformV4.SourceIdentity` 是特定算法/缓存契约，`ViewingSourceLease.Stamp` 是句柄/文件变化身份，不能把三者视为可互换字符串。相同外部内容可能共享版本域；库内独立资产则含 LibraryId/AssetId。 |
| `VariantId` | `StudioEditVersion.Id` / target.ActiveEditVersionId；显影阶段 `DevelopedStageProjection.VariantId/SourceVariantId`。 | 可见名称、是否主版及版本 ID 分离。跨库复制建立新 GUID 记录来源；归档版本不能继续成为活动主版。 |
| `RecipeVersion` | 实际存在多个版本维度：`StudioEditVersion.ProcessingVersion`（RawDefinition/Stack）、`DevelopedStageProjection.RecipeVersion/RecipeSha256`、工作文件 `Version`。 | SelectionVersion 是发布/确认版本，catalog.Revision 是并发修订，二者都不是像素算法版本。导出同时存 `EditVersionId`、`ProcessingVersion`、Recipe/RecipeSnapshot，不能混成一个 int。 |
| `AlbumId` | 当前 `SelectionProject.Id` / `SelectionFinalResult.SelectionProjectId`；`PhotoProjectRecord.SourceOnlineSelectionProjectId`、工作文件 `ConfirmedCustomerAlbumId`。 | PublicId 是公开入口身份，不是项目外键；公开 token/version 也不是数据库关联键。相册通过 `WorkflowProjectId` 回到摄影项目。 |
| `SelectionRevision` | `SelectionFinalResult.Revision`（long）与 `SelectionVersion`（int）、`IsLocked`；HTTP expected version。 | 刷新拒绝退后的 revision、错误相册、重复/未知图片；旧相册版本不能悄悄改用摄影师新主版。工作区尚无跨进程修订 CAS。 |
| `ExportJobId` | `StudioExportReceipt.ExportId`、`ManagedTaskId`，以及任务引擎中的 task.Id。 | ExportId 绑定成品和 recovery ownership；普通 UI 任务与导出管理任务需依实际回执关联，不以文件名或“最后导出”推定。 |

## 从拍摄到交付的数据图

```mermaid
flowchart LR
  P[主库 Projects / ProjectId] --> B[ShootBookings / BookingId]
  P --> D[策划 JSON / DocumentId]
  D --> H[分镜 JSON / ShotId]
  B --> C[冻结拍摄上下文]
  H --> C
  P --> T[联机会话与接收记录]
  C --> T
  T --> X[稳定检测 / 项目复制]
  X --> I[IdentityBridge 幂等交接]
  I --> L[独立素材库 LibraryId + AssetId]
  I --> R[ShotCaptureRelation]
  L --> W[暗室目标 / 源摘要]
  F[外部原片] --> W
  W --> V[版本目录与工作文件]
  V --> E[送选导出 TIFF + 冻结回执]
  E --> A[本地相册 / ImageId]
  A --> S[HTTP服务 / 客户确认 v 与 r]
  S --> Q[本地持久化且校验后的 locked 回执]
  Q --> K[客户版本绑定写入工作文件]
  K --> O[导出冻结确认版本 + 成品回执]
  V --> M[摄影师当前主版导出]
  Q --> P
```

图中的箭头表达代码存在的关系，并非每次使用都会经过全部节点。外部RAW可以不经过素材库；首轮与RC3工作台均未选择CurrentShotId，因此没有生成按镜头的ShotCaptureRelation。RC3工作台保存的暗室目标仍为外部源，不能拼接成“从库打开同一照片一路完成客户浏览器确认”。不要把模块连通图当作本轮所有箭头均已跑通。

## 十项业务关系调查

| 调查项 | 实际结论与源码证据 | 本轮验证与剩余范围 |
| --- | --- | --- |
| 1. 不同模块是否重复创建同一项目 | `MainViewModel.AcceptOnlineSelectionWorkflowAsync` 优先按 `WorkflowProjectId`、否则按 `SourceOnlineSelectionProjectId` 找现有记录；找不到才创建。`SqliteProjectRepository.UpsertAsync` 检查相册归属；策划可单独创建项目，不能仅按同名自动合并。 | **PASS（合成工作台同项目链、选片回传链）**，不代表所有策划分支与旧数据都没有重复项目。历史同名项目需人工身份核对，禁止自动归并。 |
| 2. 不同目录同名照片是否错连 | prepared 每个 target 子目录防文件名碰撞，冻结回执限制 StudioTargetId、项目和源摘要；外部直导按完整路径；旧式 RAW 匹配仍是名称/数字索引，会给多候选 Conflict。 | **PASS（两张同名 FRAME.ARW 的选片/三种导出）**；**PARTIAL（旧 RAW 回配 NotFound）**。不能用“取第一个同名 RAW”清除错误提示。 |
| 3. 同一照片不同编辑版本是否串联 | `StudioEditVersion.Id` 与源身份、目录 revision 分开；`StudioConfirmedVersionBinding` 冻结 Version。`PlanStudioSelection` 全部验证后才 `CommitStudioSelection`。 | **PASS（客户亮 B 与后来暗主版 B 均能重开后独立导出）**。所有胶片/局部堆栈及跨库冲突未通过该两张 RAW 样本穷尽。 |
| 4. 原片移动后能否重新定位 | 库 `AssetLibraryIdentityResolver` 使用稳定引用/摘要，策划有显式重连与项目副本；外部工作文件仍含绝对 path，`FrozenRawMaster` 要重新读该路径并验证 hash。 | **PARTIAL（有正式恢复入口）**；本轮没有真实离线盘插拔、全量移动或所有外部暗室路径的自动重定位实测，不保证自动跟踪任意移动。 |
| 5. 项目改名是否丢失关系 | 核心主库/JSON文件按 GUID 命名，booking、shot、session、album 关联均用 ID，不以项目名作为外键。送选准备期间还检查当前项目/名称变化并拒绝过期准备。 | **PARTIAL（静态与同项目保存重开）**；本轮未对全部模块执行重命名前后全字段比较。名称含导出模板与外部路径时仍应分别检查。 |
| 6. 客户确认是否独立于摄影师后改 | `StudioExportReceipt.SelectionVersion`、`EditVersionId`、`ProcessingVersion`、`SourceHash`、`OutputHash`，以及工作文件内 ConfirmedCustomerVersion 共同绑定。旧回执缺冻结版本时拒绝导出。 | **PASS（after01及RC3分别验证：客户+1.25EV，后来主版-1.50EV；重开导出客户亮版/摄影师暗版/手选A）**。`customerBrowserDisplayed=false`，浏览器显示与真实手机仍 **UNVERIFIED**。 |
| 7. 星级、标记、编辑历史重启是否完整 | 库标注有 revision/CAS，联机标注独立；外部暗室 SessionRating/ColorLabel、EditVersions、ActiveEditVersionId 与布局在工作文件保存，载入与目录冲突会进入显式处理。 | **PASS（after01及RC3所用星级、版本保存重开）**；全部 metadata、所有撤销栈并非都持久化，不能把“工作文件恢复版本”说成重启后恢复每一步 UI undo。 |
| 8. 日历、策划、联机、归片是否正确关联 | 项目→档期、策划 BookingId、session ProjectId 和库 ProjectAssetLink 均有代码。冻结 `ShootExecutionContext` 只有选择了当前镜头才可绑定镜头与 booking 资产。 | **PASS（packed01及RC3项目/档期/策划/联机/素材库项目关系；RC3另核库页实际显示）**；**PASS（RC4 双分镜项目）**，选择乙、切甲后两张照片按各自镜头冻结，具有两条同档期关联。没有选择镜头时仍未分配。 |
| 9. 收支能否追溯原拍摄项目 | `FinanceTransaction` 带可选 BookingId/ProjectId，FinanceQuery 可按两者过滤，金额 minor-unit；当前关系不是按名称恢复。 | **PARTIAL（模型/业务服务与自动测试入口）**；本轮普通窗口工作台链未录入/重开一笔关联收支，不将字段存在当成真机通过。 |
| 10. 单模块异常是否影响其他模块 | `LIBRARY_OFFLINE` 可保留联机预览与项目副本，失败 claim 可重试；但 WPF 同进程、共享主库、App 装配/退出仍是公共故障域。项目/策划JSON清理失败导致gate不释放的已复现缺陷由a780修复；其他锁/IO故障仍需具体证明。 | **PASS（首轮不开库仍接收预览；另建已开库项目交接Ready；RC3库页显示与DB同一素材）**，**PARTIAL（隔离而非进程级故障隔离）**。UI线程异常、资源耗尽或退出同步等待仍可能影响全软件。 |

## 旧式 RAW 匹配 `NotFound` 的实际原因

**不是“FRAME.tif 与 FRAME.ARW 扩展名不同导致正常器不识别”**。`FileNameNormalizer.Normalize` 会移除扩展名，并处理副本后缀和末尾编号。更早一步，候选集合已经被过滤为空：

1. 暗室送选先输出带冻结版本回执的 TIFF。`MainViewModel.CopyPreparedStudioTargetsAsync` 把 TIFF 和 `.kitao-export.json` 拷到 `Prepared/{project}/{batch}/{target}/FRAME.tif`。
2. `OnlineSelectionProjectViewModel.SyncResultsAsync` 调 `_syncService.SynchronizeAsync(receipt, assets.Select(a => a.LocalSourcePath), …)`。此处各 LocalSourcePath 指向 Prepared TIFF，传入的并非原 RAW 源目录清单。
3. `SelectionResultSyncService.SynchronizeAsync` 先保留存在且扩展名属于 `DefaultRawExtensions` 的文件；TIFF 全部被排除。之后名称索引没有 RAW，选中的 B 得 `NotFound`，未选 A 得 `NotSelected`，状态为 `NeedsAttention`。
4. 接下来若回执 locked，`WorkflowHandoff` 仍执行项目/暗室冻结绑定校验；这条交付路径使用 GUID、源摘要与冻结版本，不依赖旧式 RAW 名称索引成功。状态文字会明确“RAW 匹配仍需确认，未执行复制”。

```mermaid
flowchart TD
  R[两份不同目录同名 RAW] --> D[暗室分别生成冻结 TIFF]
  D --> P[Prepared TIFF + 版本回执]
  P --> A[相册资源 LocalSourcePath]
  A --> Y[旧式 SynchronizeAsync RAW 扩展过滤]
  Y --> Z[RAW候选0 / B NotFound]
  Z --> N[归档 NeedsAttention]
  A --> H[locked 回执交给 WorkflowHandoff]
  H --> V[核 ProjectId / TargetId / SourceHash / EditVersion]
  V --> B[保存客户确认冻结版本]
  B --> E[重开后导出客户亮B]
```

真实早期记录：`before01/archive/*.json` 与 `after01/archive/*.json` 均为 `[NotFound, NotSelected]`。本次另直接只读RC3 解压运行根 `rc3/unpacked/rc3/archive/selection-7cb5190567fb4851ad498ebe1487e378-20261213095917.json`，相册ID `7cb51905-67fb-4851-ad49-8ebe1487e378`、状态仍为 `[NotFound, NotSelected]`；文件SHA-256 `757eb83fe046810dc6dd88044b840d0b9c3a64f95f265af37568a22007ffd757`。因此RC3 2f2d没有修复旧式RAW回配，不能因其他链路成功隐藏此问题。

[RC3交付记录](evidence/rc3-DELIVERY.json) 为另一份真实RAW流程：摄影项目 `c05dcb51-c3a2-4577-bf81-448f99a065fb`，该相册v1/r5 locked，客户B+1.25EV，主版B-1.50EV；确认版本ID `3c97b657…`、后改主版 `9501be2f…`。退出重开后客户/主版/手选三路共6输出核对文件与原生RGB16，均与旧基线同名输出一致；B客户版像素前缀455ec26720e6、暗主版ad50141ac644、A为f4248d7540e3。记录中A/B的AssetId/LibraryId为null，即外部RAW目标，不把这条交付测试拼成工作台图库资产的同一连续流程。客户图片HTTP下载解码成立，但customerBrowserDisplayed=false、realPhone=false。

影响：旧式“按客户文件名回找 RAW”的自动匹配/归片仍需处理，用户会看到需确认提示；**不等于本轮冻结客户版导出失败**，也不等于所有旧相册都安全。旧回执缺少冻结版本时本来就应阻止交付。简单把原 RAW 塞回名称索引仍不充分，两份 `FRAME.ARW` 必须报告 Conflict，不可默认选中某一张。后续应将旧匹配与冻结交付明确分路，并用已验证 source/target 映射生成候选，而不是降低校验或隐藏 NotFound。

## 工作台五次运行与RC3：数据库、页面及来源分开

统一脱敏核验见 [workbench/verified.json](evidence/workbench/verified.json)，可复核脚本为 [verify.py](evidence/workbench/verify.py)。读取已有隔离DB时用SQLite URI mode=ro，未创建/改写用户库；`integrity_check=ok`与外键0行只证明该库当前状态，不是截图当时的事务快照，也不替代跨文件业务/视觉验收。核验器PASS计数是产物一致性检查，不是该数量的用户功能全部通过。

| 运行 / 产品版本 | 工作关系和数据库 | 库页面与关闭实证 | 剩余边界 |
| --- | --- | --- | --- |
| candidate03 / ab16 | 项目96757655…、档期b3613029…、策划同项目；1镜头、策划revision4/分镜revision1；接收Stable、预览Ready，处理PartiallyCompleted、LIBRARY_OFFLINE；无桥接/库导入 | 10阶段记录PASS，正常退出0；库显示UNVERIFIED；产物检查29项通过 | 未开素材库，不能称已入库；未分配镜头 |
| packed01 / ab16 | 项目e9b20e31…；开新图库后1素材、1项目关系，桥接/操作Ready、AttemptCount2；主库和库完整性ok/外键0 | 13阶段PASS、1 BLOCKED；暗室导航找不到“导入”控件，未有独立工作文件；正常退出0；库显示未独立验证；产物39项通过 | Ready为最终状态，不能仅按AttemptCount推断重试；不能替代后续暗室/视觉实证 |
| rc2 / 206f | 项目c5833ebc…、DB1素材/1项目关系、桥接Ready、AttemptCount2；有同项目工作文件1外部目标 | 库截图显示0项，保留FAIL；首次关闭BLOCKED，后来同进程明确保存对话框后退出0，分开记录；产物42项检查通过不抹掉UI失败 | 导航/数据库成功不等于库页刷新成功 |
| rc2b / 206f | 项目d2ca5a0c…、DB同样1素材/1关系、桥接Ready；同项目工作文件1外部目标 | 15阶段PASS，正常退出0；第二次库截图仍0项、保留FAIL；产物41项通过 | 两次窗口0项对照DB1项，促成第七次产品修复 |
| rc3 / 2f2d | 项目952dfe67…、档期da6667aa…；主库Project/Booking/Session/TetherAsset各1、同ProjectId；接收和预览Ready，无错误；库1素材/1项目关系，桥接/操作Ready、AttemptCount2 | 15阶段PASS、正常退出0；43项一致性检查PASS；只读观察器count=1、allAssetsCount=1，AssetId与DB一致；已有独立截图复核显示ARCH_0002.jpg 640×480，侧栏和页脚均1项，库显示PASS | 整体productAcceptanceStatus仍PARTIAL；镜头未选、Reference导入、不是图库→RAW客户交付的一次连续演示 |

RC3已再次直接只读核对主库和图库：完整性均ok，外键违规0；ProjectId `952dfe67-864c-4048-a9e4-925596e8e2ea`，BookingId `da6667aa-21f0-474e-a876-af888c698edf`；会话 `1b9f7d85…` 已Stopped，接收ID `0df3e0cb…`；图库 `54611743…`、素材 `5a806bb9…`，IdentityBridge与项目资产关系一致。源/监控副本摘要同为 `c6e4eafe…`、15952字节，素材ImportMode=Reference，**不拥有/复制原图**。

RC3策划revision4/分镜revision1、一个镜头，CurrentShotId=null、CapturedAssets=0、BookingAssetLinks=0。策划保存的项目参考副本有摘要和字节校验，但该副本不等于联机项目备份：测试配置中tetherProjectCopyEnabled=false、tetherBackupCopyEnabled=false，也没有对应联机项目/备份副本。不能把“项目里有参考副本”宣传成拍摄照片已经双份备份或已按镜头/档期归位。

RC3暗室工作文件存在，1个外部源目标、WorkflowProjectId同工作台项目，工作文件SHA `1c5e0b2c3b1674e50191e5991b3058613558ca76502357d482590ff5029b61a7`。库页截图原件SHA `1d8437aa05f3ab8719b8c73ffaa052f88858d551c7a1083eaf5625742679480a`；本文引用已存在视觉复核，不以JSON计数冒充本次重新查看截图。

最终刷新数据流是 `TetherLibraryHandoffService.HandoffAsync` 完成claim后报告LibraryId → App的UI上下文Progress → `AssetLibraryWorkspaceHost.NotifyLibraryChanged`。隐藏期只保留当前库失效，返回可见时后台刷新；切库清空旧通知，其他库/已释放页面不刷新，刷新失败显示可重试错误。通知失败不能把已经提交的库导入改成失败。`library-check` Core30+WPF1专项通过，普通RC3库页面显示另有上述实证，两者分别成立。

五次工作台运行和独立RC3两RAW交付只能证明所列几段链路；所有记录 `endToEndSingleContinuousWorkflow=false`。真实浏览器显示、物理相机连拍、镜头分配、联机双副本和图库同一资产贯穿客户交付仍保持PARTIAL/UNVERIFIED，不能用独立测试拼成全目标一次验收通过。

## 本轮九项修改对数据流的具体改变

| 提交 | 保存/交接合同的改变 | 验证及保留边界 |
| --- | --- | --- |
| aafc277a | JsonSelectionWorkspaceStore目录创建纳入取得门后的try；只清理本次拥有tmp；替换前查取消；失败仍释放门 | green-store42项；故障后可重试，不提供跨进程CAS |
| fd970a86 | SyncResultsAsync跨await固定原相册/回执/规则/资源，完成后持久化原目标，只更新仍相同页面 | green-switch18项；受控页面复用复现，不声称已发生真实客户误交付 |
| a1a2702b | RefreshCustomerResultsAsync按GUID一对一消费远端图片，核项目/版本/修订/锁定，采用本地名字；先落盘再发布UI | green-ids21项；重复/未知身份拒绝，写盘失败保留旧结果可重试 |
| ab16fd74 | ApplyFinalResultCore一次索引回读资源，保留旧重复ID取第一条及缺项清空语义 | green-index32项；优化读图层映射，不更改确认记录或像素 |
| a7805501 | 八个策划/分镜/方案/画布等writer共用StagedWriteCleanup，清理失败不遮蔽原取消或漏掉Release | green-planning19项；正式文件/未提交修订不变，遗留本次tmp延后，不通配清理 |
| 206f018b | TetherWorkspacePreferenceStore先解析合法路径、每次GUID tmp、CreateNew/flush/提交前查取消、双层finally释放门 | green-tether14项；偏好失败不封死联机工作区，不改变照片/偏好格式 |
| 2f2d506b | 入库claim提交成功后发库失效通知，隐藏时合并、当前库可见时刷新，切库/释放不应用旧通知 | library-check Core30+WPF1，以及RC3库页显示与DB同AssetId；刷新失败不回滚已入库素材 |
| fa749e6e | 看守启动和恢复前先装入实际会话的项目。分镜持久化成功后整份发布，收片按发现时刻的上下文冻结 | green-shot-final 53 项。旧资产重放仍归原分镜。保存失败期间不借上个镜头 |
| 03f2d050 | 概览刷新时重读关联，仅按本项目 Ready 桥将已经计入的库副本扣除 | green-count 31 项。保留原始历史，外部包等无法核对时明确待核对 |

以上专项存在重复覆盖，不合计成唯一新增测试数；全量失败、独立补验与最终运行证据分别见04、06、07和tests清单。更新规则由各权威域负责，九项修复不改变数据库schema、像素处理版本，也没有创建第二份照片身份权威。

## 一致性、取消、异常退出与恢复风险

```mermaid
stateDiagram-v2
  [*] --> Preflight
  Preflight --> Offline: 未打开素材库，尚未建立交接操作
  Offline --> Preflight: 开库后再次触发
  Preflight --> Pending: 稳定文件与库已就绪，创建新操作
  Pending --> Running: 独占锁与claim
  Running --> Ready: 库导入校验/关系与claim完成
  Running --> Failed: 已领取后出现IO失败或取消
  Running --> Pending: 取得独占锁并核对旧代次后恢复
  Preflight --> Conflict: 同一幂等键对应不同来源或摘要
  Failed --> Pending: 明确核对后重试
  Conflict --> Conflict: 保留证据不自动改连
  Ready --> Ready: 同一幂等操作再验证
```

`Preflight` 和 `Offline` 表示服务返回前的判断，不是数据库枚举。`TetherLibraryHandoffService.HandoffAsync` 在 `BeginOperationAsync` 之前检查库和文件，未开库直接返回 `LIBRARY_OFFLINE`。`IdentityBridgeRepository.cs` 新建 Pending 时 AttemptCount=1，`IdentityBridgeRepository.Recovery.cs::TryClaimOperationAsync` 第一次领取即加到2。`RetryOperationAsync` 会再次加一并回到 Pending。它用于保护尝试身份，不能解释成同一张照片已导入两次。独立关闭场次同样观察到一个库资产和一个项目关系。

1. **主库与迁移。** `PixelTartDatabase` 每次连接设置 foreign_keys、busy_timeout=5000，读写路径启用 WAL / synchronous=NORMAL。`DatabaseMigrator` 拒绝不连续迁移，旧库先 quick_check、备份，然后每个 migration 独立事务与校验；高版本/损坏进入只读恢复。不是全部 migration 在一个事务内，也不是保证突然断电后最新写入零丢失。`DatabaseBackupService` checkpoint 并用 SQLite BackupDatabase 复制；恢复暂存校验后替换并保留 pre-restore.bak。生产恢复仍必须协调活跃连接、WAL 和服务，不应拿本轮审计随意覆盖用户库。
2. **跨存储一致性。** 主库、库数据库、planning JSON、shots JSON、暗室版本目录、工作文件、HTTP服务和导出目录各有提交点。单次 await 成功不代表其他存储也提交。现有 bridge、planning import journal、pending export receipt 和客户导出阻止原因，是恢复的依据；不自动删除“看起来旧”的 journal/lock/temporary。
3. **并发冲突。** 素材标注CAS、StudioVersionCatalog revision和SaveCheckedAsync文件指纹可拒绝部分覆盖。策划/分镜Gates是进程内路径门；选片store的_gate是实例门，上层MergeAndSaveAsync另用GetStoreWriteGate按JSON路径串行进程内读改写。不能漏掉这层保护，也不能称其跨进程CAS；同相册并发新修订、其他直接store调用仍需审查，本轮跨相册捕获修复不是完整工作区修订协议。
4. **暂存文件清理导致 writer 不释放：已复现并修复。** 原先 `PlanningProjectStore.UpdateAsync` / `ProjectShotStore.UpdateAsync` 等的 `finally { if (File.Exists(temporary)) File.Delete(temporary); gate.Release(); }` 在 Windows 暂存文件被占用时，Delete 抛异常跳过 gate.Release，同文件后续保存会一直等待。`PlanningWriteRecoveryTests.LockedStageAtCancellationPreservesDocumentAndDoesNotBlockNextSave` 用真实文件共享锁占住本次暂存文件并取消提交：`red-planning` 旧版 0通过/1失败，后续保存等到3秒截止仍未拿到 gate；`a7805501` 新增 `Core/Services/StagedWriteCleanup.cs`，仅处理本次临时路径，IO/权限清理失败延后并记录 Trace，`finally` 总是释放 gate。8处 writer 接入（策划、分镜、镜头链接、画布、视觉参考、ReferenceLook、暗室方案、发布预设），不删通配符、不动正式文件。`green-planning` **19/19 PASS、0失败/跳过**；新用例验证原正式字节不变、下一次保存成功、Revision=2、未追加被取消画布版本且保留原取消异常。专项明确验证策划复现和相关回归，并非已对8个入口逐一注入同一占用故障，也不保证磁盘故障下所有持久化都已解决。
5. **磁盘不足、占用与取消。** 原子替换前取消检查只能保护到该提交点；调用方收到取消不代表此前阶段已回滚。复制/输出通过新路径和 ownership 限定清理，冲突保留原文件；导出“已移动图像、回执未写”应走 ExportRecovery，不把存在的 TIFF 当作已完成交付。全磁盘/突然断电/网络盘掉线尚未做实机故障注入。
6. **原片和客户版本。** 原片、项目副本、版本目录、工作文件及客户冻结产物均有不同恢复价值。回滚程序代码时不回滚真实用户数据库或删除高版本工作文件；旧程序无法支持新 schema 时应只读/拒绝。已确认客户结果不能用当前主版重建替代，更不能以文件同名强行绑定来制造成功。
7. **关闭与后台任务。** 保存 UI 状态、停联机/提醒/HTTP服务和等在途工作是不同阶段。`App.OnExit` 的同步等待、共享资源所有权和单 try 串行停止仍需治理；本轮三进程正常退出不代表任何后台负载下都无死锁。服务退出应验证运行根、PID与启动身份，不能结束其他工作区同名进程。
8. **数据最小化。** Git 只保存可重放工具和脱敏结果；真实 RAW、用户库、联系方式、DPAPI配置和签发 token 留在本机授权范围。`SelectionResultSyncService.WriteArchiveAsync` 保存安全文件名与客户结果，不暴露 RAW 完整路径；客户备注依然是业务数据，需要按权限保管。

## 后续数据治理顺序

九次修改没有新增表或迁移。未验证网络中断、断电后的全部恢复组合。进程间写冲突、外部源重定位与旧式 RAW 回配仍须独立实现和验证。

## RC4 从当前镜头到素材张数

```mermaid
sequenceDiagram
  participant P as 策划与分镜存储
  participant T as 联机页
  participant W as 监控目录
  participant B as 主库与素材库
  P->>T: 持久 CurrentShotId 乙与档期
  W->>T: 工作线程启动前准备实际会话项目
  T->>P: 只读当前状态与有效分镜
  T-->>W: 发布完整快照乙
  W->>B: B 按发现时快照乙落盘并交给图库
  T->>P: 上一个分镜，提交甲并重读
  T-->>W: 发布完整快照甲
  W->>B: A 按甲落盘，旧 B 保留乙
  P->>B: 概览按项目读取 Ready 关系
  B-->>P: 两对联机 ID 与库、素材 ID
  Note over P: 保留四条关系，显示两张照片
```

[程序集复现和回归](evidence/shot-switch/README.md)走甲到乙，重放甲的旧资产不改变其身份。[普通窗口](evidence/shot-workbench/README.md)走乙到甲，两张不同 JPEG 的监控副本与原始摘要相同，两个图库素材与两条档期关联相符。到片数量和分镜完成度是两个独立事实，概览 2 张时仍为 0/2 完成。未选、已归档、项目不符和状态读取失败时不借用第一条参考。混合来源缺少可验证的桥接时不猜张数。

[RC4 送选项目](evidence/rc4-DELIVERY.json)为 `06c1a445…`，相册 `ea30c2a9…`，选择版本 1、修订 5。客户版 `51f0720a…` 与改暗后的主版 `a62320a3…` 不同。重开后两份客户成片文件摘要相同，另核对主版及手选 A。[同相册归档摘要](evidence/rc4-archive.json)仍为 `NotFound` 和 `NotSelected`。受影响的是旧式 RAW 定位和复制，未因此丢失客户冻结的亮版。不能将 TIFF 当 RAW 或用同名文件猜一个原片。

## 主库及图库恢复抽查

[RC4 双镜头合成库](evidence/database/README.md)已用原包 SQLite 驱动，只读打开来源、备份到内存、再从备份恢复至新内存库。主库迁移表为 9，图库为 7。两库共六项完整性检查均通过，外键违规 0，原文件摘要不变。恢复的两张照片对应两条 Ready 与两个同档期素材关联。通过的全量测试还包括 `Version210DatabaseTests.FailedMigration_RollsBackAndKeepsOriginal`、`IdentityBridgeFoundationTests.FailedVersionSevenMigrationRollsBackTablesAndSchemaVersion` 和 `AssetLibraryP3MigrationBackupTests.V6UpgradeCreatesAndValidatesACompleteExternalSqliteBackup`。这些是受控数据与指定版本路径的证据，未迁移真实项目，未模拟现场断电后连同 WAL 整体恢复。
