# 全仓代码、身份与数据安全审计

2026-12-13。审计基线 `53bdddd1f531220d3b9b6f882f3393492fb2c7a4`，本轮九次产品修改止于 RC4 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`。[实际修改与回归结果](07_REFACTOR_RESULTS.md)区分 ab16、RC2、RC3、RC4 的证据。行号未标时沿用原扫描，现行定位见 [RC4 逐文件](evidence/audit/rc4/files.tsv)和[逐条问题候选](evidence/audit/rc4/review.tsv)。保留历史数据，未做结构迁移或移植第三方像素实现。

## 1. 证据范围与计数方法

完整清单入口：[基线inventory](evidence/audit/inventory.json)、[基线逐文件](evidence/audit/files.tsv)、[基线候选问题](evidence/audit/review.tsv)，以及 [206f清单](evidence/audit/rc2/inventory.json)、[206f逐文件](evidence/audit/rc2/files.tsv)、[206f候选问题](evidence/audit/rc2/review.tsv)。RC3 2f2d清单为 [rc3 inventory](evidence/audit/rc3/inventory.json)、[rc3逐文件](evidence/audit/rc3/files.tsv)、[rc3候选问题](evidence/audit/rc3/review.tsv)。可重复扫描器见 [Program.cs](evidence/audit/Program.cs)。`candidate/` 为中间ab16扫描，不能覆盖基线、rc2或rc3记录。

RC2 有 887 个源码文件、121330 行、7155 个方法声明。RC3 有 121389 行、7158 个方法声明。下表来自[RC4 实际重扫](evidence/audit/rc4/inventory.json)，增加了分镜状态读取、发布和概览去重。前两版的统计保留在独立文件。

扫描先取Git跟踪文件，按仓库区域分类，再读取`src`下C#/XAML/JS/CSS/HTML/C++。语法问题候选用Roslyn生成，项目依赖取csproj的ProjectReference；其余二进制、图片、许可、配置、生成输出不作为源码行数。完整候选位置在TSV，下面按实际调用核对代表性问题；不是把每个命中项都认定为缺陷。

| 指标 | 基线53bd | RC4 03f2d050 | 准确含义 |
| --- | ---: | ---: | --- |
| src项目 | 13 | 13 | 包含桌面、模块、服务/协议、DX12和骨架，非13个独立用户应用 |
| src跟踪文件 | 958 | 959 | 包含配置、资源、原生/诊断等，不全是正式功能源码 |
| 选定源码文件 | 886 | 887 | C#/XAML及上述扩展名，不含第三方二进制 |
| 物理行数 | 121204 | 121595 | 空行、注释和条件编译未启用文本均计入 |
| C#文件 / 物理行 | 784 / 111826 | 785 / 112217 | 新增一个清理助手；不能当作已执行行覆盖 |
| XAML文件 / 物理行 | 95 / 9117 | 95 / 9117 | 布局及绑定文本，不含BAML生成代码 |
| C# token起始行 | 86927 | 87275 | token所在行的去重计数，不是传统SLOC或复杂度 |
| class / interface / record声明 | 1024 / 169 / 811 | 1025 / 169 / 811 | partial声明可能重复；record单计；不按运行时唯一类型合并 |
| 方法/构造声明 | 7153 | 7168 | BaseMethodDeclaration语法节点，不含全部访问器/local function |
| ≥100行方法候选 | 26 | 26 | 语法跨度，非认知/圈复杂度结论 |
| 精确重复方法体组 | 1组3处 | 1组3处 | ≥12行、token完全相同，未做语义/近似克隆检测 |
| 私有单次名称且XAML无同名候选 | 25 | 25 | 全src词法名计数，不能证明不可达 |
| 项目引用环 | 0 | 0 | 不包含事件回调、运行时对象图或数据库业务环 |

解析器显式提供TRACE/WINDOWS/NET10等通用符号，没有逐个执行MSBuild求得每项目、每配置的完整条件。C#AST忽略未启用分支，物理行仍计入；调试验收、PHOTOGRAPHER_TRIAL、WHOLE_APP_DIAGNOSTIC、UI_REVIEW等配置需分别核对csproj与调用门禁。不能把这份默认语法统计称为所有配置语义分析。扫描器将方法声明用于长方法/克隆分支，`async-void`即使匹配也不会作为独立flag落入清单；因此没有该flag **不等于不存在async void**，App.OnStartup等实际已人工读过。

仓库区域基线另有tests7项目/538个C#（RC4 为 541 个 C#，含 6 个测试工程和进程探针）、docs22项目/35个C#、tools53项目/88个C#，属于测试、历史验证、实验或辅助工程，未混进13个src项目。src本身仍保留验收驱动：不能按目录把2602行P3驱动直接称作用户功能，也不能仅凭名字认定不会进入Release。

## 2. 候选扫描与确认问题的区别

| 语法命中类别 | 基线 → RC4 | 如何解释 |
| --- | ---: | --- |
| wait / GetResult / Sleep | 15 → 15 | 含同步CPU适配、信号量与UI退出等待；需要沿调用方判定 |
| `.Result`成员 | 20 → 20 | 有普通业务Result，也有await WhenAll后已完成Task，不能一律删除 |
| 空catch | 201 → 201 | 含尽力清理/缓存再生等有意恢复，也有ICC无声回退；需分别评估 |
| 同步IO/摘要候选 | 248 → 241 | 特定API模式计数；下降来自清理集中，不等于减少7次实际读写或加快IO |
| 资源所有权候选 | 63 → 63 | 仅匹配若干new类型且未在using内；字段/上层拥有者/共享对象需核对 |
| 循环内Async查询候选 | 83 → 83 | 有迁移逐表、事务逐行与真正N+1；未有SQL耗时，不称83个慢查询 |
| lambda订阅 | 474 → 475 | 事件/委托赋值语法；单例生命周期常合法，不证明重复订阅或泄漏 |
| task所有权候选 | 2 → 2 | 只覆盖特定Task.Run语法形状，遗漏存字段、返回或其他后台任务 |
| 动态回调 | 4 → 4 | GetInvocationList等；提示静态调用图有限，不证明插件不可达 |

活动C#注释扫描及本次src选定文本检索没有TODO/FIXME命中；这不能推出无未完功能，研究门禁、NotSupported、失败报告和路线图才是主要未完证据。全仓docs/tools历史TODO不属于这个零计数。

## 3. 九项已修复问题及证据

以下优先级按触发后的产品影响排序。已观察的故障、受控复现、推断风险分开写，不把受控API重用等同于真实用户已发生误交付。

| 编号 / 级别 | 实际路径、类、方法与调用者 | 已确认故障与影响 | 修复、回归与边界 |
| --- | --- | --- | --- |
| F01 / P1 | `Core/Services/OnlineSelection/SelectionWorkspaceStores.cs::JsonSelectionWorkspaceStore.SaveAsync`；OnlineSelection页面保存/同步调用 | 取得实例门后目录创建在try之外，失败后后续保存永久等待；客户确认无法可靠落盘/重试 | `aafc277a` 将失败范围置于try，明确本次tmp所有权、提交前查取消、始终Release；旧版3秒超时红测，green-store 42条通过。无跨进程CAS承诺 |
| F02 / P0防线，受控复现 | `App/ViewModels/OnlineSelectionViewModels.cs::OnlineSelectionProjectViewModel.SyncResultsAsync` → `WorkflowHandoff` / MainVM交接 | 在await交接后复用页面为另一相册，旧完成结果曾将甲工作项目关联写给乙；影响项目归属。普通UI忙时切换禁用，未证实真实误交付 | `fd970a86` 捕获相册、回执、规则、资源，持久写回捕获相册；只更新仍同目标UI；red-switch复现，green-switch 18通过。更广泛同相册并发修订仍待CAS审查 |
| F03 / P1，高风险输入防线 | `App/ViewModels/OnlineSelectionHttpWorkflow.cs::RefreshCustomerResultsAsync/TryBindLocalNames`；客户结果刷新命令 | 旧Single匹配遇重复本地ID抛异常；未知/重复远端、跨项目和名字绑定需要完整一对一合同；先更新UI后存失败会使画面与磁盘不一致 | `a1a2702b` Guid字典一次消费，核对项目/版本/修订/锁定，采用本地名字，先落盘再发布UI。red-ids 8通过1失败；green-ids 21通过，含锁JSON失败后释放重试。没有伪造服务器确认 |
| F04 / P1性能 | 同 `OnlineSelectionViewModels.cs::ApplyFinalResultCore`；载入/确认回读逐图更新 | 每张资源线性查全部选择，N×M；大相册重复扫描，UI回读更慢 | `ab16fd74` 一次建立Guid索引，保留旧重复ID取第一条及缺项清空语义；green-index 32通过。RC4 与基线交替三组 5000 项中位 18.5731→0.2041 ms；不是整本相册启动或网络性能 |
| F05 / P1保存可恢复 | `Core/Services/Projects/PlanningCenter.cs::PlanningProjectStore.UpdateAsync` 与下表7个同构写入出口 | Windows上取消/写失败后tmp仍被无Delete共享句柄占用，finally先File.Delete抛错，后续gate.Release不执行；覆盖原取消异常并让同项目后续保存挂住 | `a7805501` 新 `Core/Services/StagedWriteCleanup.cs::ReleaseWriter` 将释放放finally，IO/权限清理失败只Trace类型、保留正式文件。red-planning 0/1，green-planning 19/19；检验原文件不变、取消保留、重新构造store也能保存、revision正确。未删除陌生tmp或源文件 |
| F06 / P1 | `App/Services/TetherWorkspacePreferenceStore.cs::SaveAsync`；联机视图偏好生命周期保存 | 非法路径计算曾在取得门后try之前异常，锁不释放；后续读写不可继续。共享固定tmp也缺每次尝试所有权 | `206f018b` 先解析路径、每次GUID临时文件、CreateNew/flush/提交前查取消、双层finally保证解锁；新非法路径3秒回归及已有视图生命周期共green-tether 14/14。未改联机照片或用户偏好格式 |
| F07 / P1 / 实机发现 | `Core/Services/Tethering/TetherLibraryHandoffService.cs:124/136::HandoffAsync` → `App/App.xaml.cs:277::OnStartup` 的Progress通知 → `PixelTart.Modules.AssetLibrary/AssetLibraryWorkspaceHost.cs:102/124::NotifyLibraryChanged/RefreshPendingChangesAsync`（均最终行号） | RC2（206f）两次WPF截图中库页显示0项，而DB已有1项，已完成导入未使已打开的库页失效。与首轮LIBRARY_OFFLINE不同，不是原片未收到或DB未提交 | `2f2d506b` 在CompleteClaim成功后报告当前LibraryId，隐藏期间合并通知、可见时后台刷新，忽略其他库/已释放页面，切库清空旧通知；刷新失败可见报错且不逆转已提交导入。`library-check` Core30/30、WPF1/1通过；最终完整实机复测见07 |
| F08 / P0 关联错误防线 / P1 现场故障 | `Core/Services/Tethering/WatchFolderCameraAdapter.cs:66–69::CreateAndStartAsync` → `App/ViewModels/TetherCaptureViewModel.cs:186,296,495::PrepareCaptureContextAsync` → `TetherShotExecutionViewModel.cs::LoadAsync/EditAsync/Publish` → `Core/Services/Projects/PlanningCenter.cs:131,217::ReadForCaptureAsync/LoadForCaptureAsync` | [旧程序集](evidence/shot-switch/REPRODUCED-extended.json)中选择乙后 UI 和策划是乙，但新照片仍按甲冻结。[旧窗口](evidence/shot-workbench/RC3-start-reset-observation.json)从乙开始看守后，画面又回到第一行。证实关联错误风险，未观察真实客户误交付 | `fa749e6e` 在发现前等待实际会话准备，父页仅读唯一快照。有效分镜和持久的 CurrentShotId 一致才冻结，保存失败不沿用旧镜头。旧测 0/1，定稿 53/53。[新旧资产复核](evidence/shot-switch/RC4.json)和[普通到片](evidence/shot-workbench/README.md)均通过 |
| F09 / P1 / 张数翻倍 | `App/App.xaml.cs:273,362` 共用仓库，`App/ViewModels/PlanningCenterViewModel.Foundation.cs:23–75::SelectContentSafelyAsync/RefreshCaptureSummaryAsync` → `Core/Services/Database/IdentityBridgeRepository.cs:94::ListReadyCaptureLinksAsync` → `PlanningCenterViewModel.cs::CapturedAssetText` | [两图四条历史](evidence/shot-workbench/RC3-two-photo-relations.json)。旧属性直接把关联行数当作素材张数，WPF 断言 2 张实际 4 张。普通旧窗口没有完成概览观察，旧数字以组件红测为据 | `03f2d050` 在打开概览时按项目一次查询已提交关系，以联机 ID 和库、素材二元键去重，未知来源显示待核对，检查项目和编辑代次后显示。旧测 0/1，新测 31/31。普通[概览](evidence/shot-workbench/RC4-11-planning-count.png)显示 2 张，未删任一历史行 |

`Core` / `App` 分别简写 `src/RAWSelectionAssistant.Core` 与 `src/RAWSelectionAssistant`。

F05覆盖的实际写入口如下，调用不同但同属“清理失败不能永久锁写入”合同：

| 文件 | 类/方法 | 用户影响范围 |
| --- | --- | --- |
| `Core/Services/FreeCanvas/CanvasDocument.cs` | `CanvasDocumentStore.SaveAsync` | 自由画布引用文档保存 |
| `Core/Services/Projects/ColorStudioSchemeStore.cs` | `ColorStudioSchemeStore.UpdateAsync` | 暗室方案新增/删除 |
| `Core/Services/Projects/PlanningCenter.cs` | `PlanningProjectStore.UpdateAsync` | 策划文档、画布修订、档期与拍摄关系保存 |
| `Core/Services/Projects/PlanningShotLinkLifecycle.cs` | `PlanningProjectStore.CommitShotEditAsync` | 镜头外链/批准生命周期与分镜提交 |
| `Core/Services/Projects/ProjectShotExecution.cs` | `ProjectShotStore.UpdateAsync` | 分镜保存、批量与执行状态 |
| `Core/Services/Projects/ProjectVisualReferenceStore.cs` | `ProjectVisualReferenceStore.UpdateAsync` | 项目色板/影调参考 |
| `Core/Services/Projects/ReferenceLookStore.cs` | `ReferenceLookStore.UpdateAsync` | 参考仿色方案目录 |
| `Core/Services/Publishing/PublishingPresetStore.cs` | `PublishingPresetStore.SaveAsync` | 发布输出预设 |

这些出口采用实例或进程内路径门；本次统一了失败清理时的Release，不把它宣传成跨文件事务、跨进程锁或全库统一原子保存。清理失败保留本次tmp，后续应在确认拥有者、引用和会话结束后再做回收，不能通配删除。

专项测试源码另含 `IdentityBridgeFoundationTests.cs::StableTetherHandoffReplaysWithoutCopyAndRejectsChangedContent`（成功提交通知、重放不重复、源改变拒绝）和 `EmbeddedAssetLibraryWpfTests.cs::CommittedTetherImportRefreshesOnlyTheAffectedLibraryAndCoalescesWhileHidden`（当前库、隐藏合并、切库与幂等刷新），对应`library-check`。原六项专项源码为 `OnlineSelectionV1Tests.cs`、`OnlineSelectionPersistenceWpfTests.cs`、`OnlineHttpResultGuardTests.cs`、`PlanningWriteRecoveryTests.cs`、`TetherStartupPreferenceTests.cs`。已有前四项及补验清单见 [tests/README.md](evidence/tests/README.md) 和 [逐项结果](evidence/tests/all.tsv)；后两项本机TRX批次为`red-planning/green-planning/green-tether`。专项运行有重复覆盖，不合计为新增唯一用例；最终全仓测试按源与结果独立列于07及tests清单，不从这些专项推算全量数字。

## 4. 尚存P0–P3问题清单

没有本轮实证仍未修复的“原片已经损坏/丢失”的P0结论。P0候选必须先复现并核对权限、正常入口和失败链，不能因一条GetResult就断言死锁或因名字匹配就断言全部照片错交。以下保留明确可核对的风险和范围。

| 编号 / 优先级 / 状态 | 路径、类/方法、调用关系 | 证据与影响 | 后续最小行动 |
| --- | --- | --- | --- |
| R01 / P1 / 确认残留设计风险 | `App/App.xaml.cs::OnExit`，基线483–485、501、531，RC4 494–496、512、542；由窗口关闭/Application.Shutdown进入 | Stop提醒、SaveSettings、Tether.Dispose同try同步GetResult，首项失败跳过后两项；后续Dispose/Shutdown仍有未保护同步等待。普通 `MainWindow.CoordinateCloseAsync` 已提前异步释放联机/素材库/模块，候选正常退出0；未复现真实死锁 | 保留已有协调，把剩余拥有者纳入停止任务及逐项错误汇总，分别验正常关机、启动异常、后台任务及失败重试 |
| R02 / P1 / 确认合同缺口 | `Core/Services/Tasks/TaskEngine.cs::CancelAsync/WaitForCompletionAsync`；App/TaskCenter/各Coordinator | Cancel返回只说明已发取消，等待完成另有API；无应用级停止接收/CancelAll/Drain。服务释放与在途文件写入先后需证明 | 在现有安全边界和终态持久化上增加拥有者等待，不能直接终止未知任务 |
| R03 / P1 / 确认无声回退，实际偏色待复现 | `App/Services/OnlineSelection/WpfSelectionProxyRenderer.cs::LoadOrdinaryImage` → `ColorConvertedBitmap` | profile转换的NotSupported/Argument/InvalidOperation被空catch后用原frame继续，可能“代理成功但未做预期转换”；影响客户图像颜色可信度 | 故障ICC复现、WIC/LCMS标准对照后定拒绝/提示策略；不能关色彩管理换性能 |
| R04 / P1 / 确认预算低估 | `App/ViewModels/ReferenceColorWorkspaceViewModel.cs::LoadSourcePreviewAsync` | 缓存按像素×4估算、最多3项/128MiB并保留一幅；高位深及float格式可能超过估算，多份WIC/alpha/输出共存 | 按实际格式和所有权核算并跑多图压力，不调低位深/分辨率 |
| R05 / P1 / 已复现旧式匹配故障 | `MainViewModel.OnlineSelection.cs::CopyPreparedStudioTargetsAsync` → `SyncResultsAsync` → `SelectionResultSyncService.SynchronizeAsync` | 送选LocalSourcePath为TIFF，中间件仅按RAW扩展过滤，候选0，真实闭环归档为NotFound/NotSelected。冻结成片交付另走GUID/源摘要/版本回执，已验证；旧复制入口仍需确认 | 显式展示旧RAW恢复/定位，复用身份桥；不同目录同名须Conflict，禁止凭同名强配 |
| R06 / P1 / 边界仍需保留 | `Core/Services/Tethering/TetherLibraryHandoffService.cs::HandoffAsync`、`ResolveAnnotationAsync`；WatchFolderCameraAdapter交接 | 首轮ab16未开图库返回LIBRARY_OFFLINE；RC2已开库后另发现DB1项/UI0项，现由F07修复。离线库仍不能假装入库成功，接收/入库/界面刷新是三个状态 | 维持离线提示/失败重试；最终实机接收→入库→界面一致的结果见07，勿沿用旧截图判定新包故障 |
| R07 / P1 / 并发候选 | `JsonSelectionWorkspaceStore` 实例门、`MergeAndSaveAsync`，各JSON Store静态路径门；`ProjectPublishingDefaultStore.SetAsync`无门且固定.tmp | 单实例保护不等于所有进程/Store共享互斥；读改写可能覆盖并发修订。默认发布预设SetAsync源码有明显同路径临时文件竞争，但未实测丢写 | 隔离双实例/双进程确定性复现后选CAS/拥有者租约；不无证据批量改数据格式 |
| R08 / P1 / 数据恢复候选 | `Core/Services/Database/DatabaseServices.cs::DatabaseRecoveryService.RestoreAsync` | 校验staging后File.Replace，未在该服务内形成主库所有连接/写者/WAL停用合同；它要求userConfirmed，但确认不证明连接已停 | 只在隔离副本做含WAL/活跃连接/失败恢复实验，明确restore拥有者；本轮未对日常数据库执行恢复 |
| R09 / P1 / 准入时机候选 | `Core/Services/RawToJpeg/ProfessionalRawDecoder.cs::Decode` | 先Unpack，再判断raw宽高×28是否超1GiB；后续float另512MiB限制。超大输入在原生解包前未由该估算拒绝 | 采原生阶段峰值及超大输入错误；不能把解码后拒绝叫前置防内存爆涨 |
| R10 / P1/P2 / 需量化 | `AssetLibraryViewModel.DuplicateImport.cs::ImportWithDecisionsAsync` | 先全库活跃资源建hash字典，每文件单Import(ComputeContentHash:true)，新增后又按文件名Query500；外层已算SHA，可能重复摘要和多轮查询 | 记录大库/大批SQL与磁盘实耗，优先使用导入返回的稳定AssetId/已有可信摘要合同，保持重复导入决策 |
| R11 / P2 / 确认耦合 | `App.OnStartup`、`Services/ApplicationCompositionRoot`、`MainViewModel`构造与`AttachPlanningPage` | 主壳直接构造大量模块/服务，root无统一异步生命期；同库工厂、HTTP/事件/计时器所有权分散 | 按项目/任务/拍摄/暗室交付逐组收口装配，复用实例；不为形式引入第二个DI容器 |
| R12 / P2 / 确认重复工作 | `App.OnStartup` → SettingsService.LoadAsync；`MainViewModel.InitializeAsync`再LoadAsync | 启动两次读取设置及长串行恢复；首次窗口前有同步迁移、日志清理和构造 | 先分段测量，用同一设置快照逐步替代；不删旧数据兼容或错误恢复 |
| R13 / P2 / 独立故障根因未明 | `PixelTartDatabase.OpenConnectionAsync/ConfigureAsync`；MobileScheduleConcurrency相关测试 | 既有全量曾新增ObjectDisposedException，独立3轮与完整Core重跑恢复；未改SQLite代码，不能直接归罪新选片修改或声称已修 | 保留原失败、按连接生命周期和并发压力复现，见完整失败清单 |
| R14 / P2 / 诊断混入 | `App/Services/ColorStudioAcceptanceFixture.cs`、MainWindow.AutomatedDpiAcceptance及模块验收驱动 | 部分诊断按编译符号排除，ColorStudio fixture本身编入普通src但显式命令行+隔离根门禁；构建配置合同复杂 | 审查正式包命令入口/写入根，保留有用隔离验收；不先删除整片历史工具 |
| R15 / P3 / 确认诊断可读性 | `App.OnStartup/StartupStage`、`OnExit`错误日志 | 阶段04/05后03、08/09后07；退出多类异常统称保存设置失败 | 在对应回归下改善诊断顺序/错误归属；优先级低于保存和交付正确性 |
| R16 / P2 / 关闭时的任务所有权 | `App/ViewModels/TetherShotExecutionViewModel.cs:132::EditAsync` 与 `TetherCaptureViewModel.cs:638::DisposeCoreAsync` | 镜头变更门有 finally 释放，但关闭没有统一等待正在提交的镜头操作。慢盘保存与关窗重叠时的结束顺序待验 | 在独立项目延迟写入，验证停止接单、已提交快照和关闭等待次序。没有实证表明发生永久等待 |
| R17 / P2 / 大库概览 | `App/ViewModels/PlanningCenterViewModel.Foundation.cs:41,60::RefreshCaptureSummaryAsync` | 读取使用不可取消令牌，项目与编辑代次阻止过期结果覆盖，但不终止查询 | 大量接收记录及切项目时测量 SQL、主线程延迟和旧请求存活期，按证据补取消 |

R08不是已发生数据库损坏的证据；R07不是已证明所有JSON会丢写；R13也不因单独重跑通过而删掉全量失败。疑似问题在独立实验前继续保留“候选”。

## 5. 身份、版本与十类业务场景

详细13种概念映射、权威源与流转见 [03_DATA_FLOW.md](03_DATA_FLOW.md)。本次审计结论归纳如下，防止按名称重造ProjectId/PhotoId体系。

| 检查场景 | 当前源码机制、调用与结论 |
| --- | --- |
| 项目重复创建 | 主库SqliteProjectRepository负责项目；工作台/日历/策划传ProjectId；选片另有SelectionProjectId与WorkflowProjectId。二者是不同域，不能把相册GUID直接替换摄影项目GUID。跨域交接F02已修，全部入口去重尚未全动态覆盖 |
| 不同目录同名 | 素材LibraryId/AssetId/SourceHash与暗室TargetId/源身份区分；传统归片文件名/编号只作候选，多项应Conflict；真实A/B同名RAW已用于冻结交付验证 |
| 同图不同编辑版 | `StudioConfirmedVersionBinding`、编辑VersionId、ProcessingVersion和导出回执绑定；主版本后改与客户确认版分离，重开导出已验；不以文件时间戳代表配方版本 |
| 原片移动 | 资产解析/重连验证摘要；`PlanningExternalFile.ResolveVerified`重算类型/大小/SHA后才接受，不猜旧位置。全离线盘移动恢复未全部实测 |
| 项目改名 | GUID是关系主键，名称是显示；JSON按ProjectId；不能把文件夹名字当唯一权威。全部跨模块改名压力未完 |
| 确认版独立 | 服务revision/selectionVersion、锁定回执与本地冻结准备票据；F03先落盘再UI，真实亮B确认后暗主B仍独立。真实浏览器绘制本轮未验 |
| 重启标注/历史 | 素材标注有revision/CAS及版本目录，联机标注/桥接、暗室工作文件各归其域；两RAW星级和版本重开已验，不扩为任意损坏迁移已验 |
| 日历→策划→联机→归片 | BookingId、PlanningDocument/ShotId、CaptureSessionId/TetherAssetId、冻结上下文和IdentityBridge承接；LIBRARY_OFFLINE说明中间态必须可见，不能把预览就绪当入库完毕 |
| 收支追溯 | FinanceRepository/FinanceService与ProjectId/BookingId联动，不从项目显示名推断；本轮全收支修改/撤销流程未同链重跑 |
| 模块故障隔离 | PixelTartModuleRegistry有依赖排序和Failed状态，数据库/核心迁移失败仍影响全壳；普通ViewModel直接事件联动也不具进程隔离。不是所有模块异常都可完全无影响 |

## 6. 数据库、文件与迁移保障及缺口

已存在的安全基础应保留：

- `PixelTartDatabase.OpenConnectionAsync` 每次打开连接设置外键、5秒busy timeout、共享cache/池和WAL/NORMAL，失败Dispose连接。NORMAL不等于断电零丢失；2GiB内存守卫也不保护磁盘一致性。
- `DatabaseMigrator.MigrateAsync` 核对完整性和版本，已存在库升级前备份，每个migration独立事务，外键/完整性验证后写SchemaInfo并提交；失败回滚当前迁移并进入只读恢复。**整串迁移并非一个事务**，前面已提交的版本可保留，恢复依赖备份和版本合同。
- `DatabaseBackupService.BackupAsync` checkpoint + SQLite BackupDatabase，而非裸复制正在运行的主db；`RestoreAsync`要求显式确认并验证staging，仍应补R08的停写/WAL合同。
- `SqliteShootBookingRepository.SaveAggregateInternalAsync` 同一事务保存档期聚合，含MutationId/Hash重放与ExpectedRevision冲突核对；不能为了“减少访问”分散这些一致性检查。
- 策划和分镜文件保留Guid、Revision、Version和JsonExtensionData；旧PlanningFieldsVersion到新字段映射有明确Normalize。历史兼容字段不可因当前UI未引用而删除。
- 文件复制/导出以CreateNew或独立tmp、冲突编号、源摘要与回执验证为防线。`AtomicTiffWriter`提交前查取消，流式TIFF逐行摘要校验；已完成成片保留，失败清理仅本次拥有文件。

仍需专项覆盖：低磁盘、文件占用、进程异常终止、跨进程写同一JSON、迁移中间版本中断、备份恢复含WAL、外置库拔盘、重复导入与取消后的桥接状态。`PlanningProjectStore.WriteDraftAsync`仍有清理异常可能覆盖原错误，但没有持锁到同一finally，不能不加区分套用F05“锁永久占用”结论；`ProjectPublishingDefaultStore.SetAsync`固定tmp且无门属于R07候选。

数据库索引和SQL清单存在于Initial/Calendar/Tether/Business/Identity/Mobile迁移及AssetLibrarySchema；本轮[实际 EXPLAIN](evidence/database/ordered-plan.json)覆盖 R17 的概览查询。其他项目合成 3 万关联时，未收集统计的 SQLite 先查全部 Ready 再按 Id 过滤本项目，内存中位 7.7843 ms。只对内存副本 ANALYZE 后才改走 ProjectId 索引。按项目过滤没有保证查询顺序。尚无全库慢查询分布。83个循环查询命中中很多为事务迁移逐行操作；需先量化R10等真实交互热点。

## 7. 同步阻塞、资源、空catch与重型UI的人工核对

`WorkbenchScheduleService.BuildAsync` 先`await Task.WhenAll(documentsTask,remindersTask,requirementsTask)`，然后读取三个.Result，任务已完成，不是典型UI死等。`MediaCopyService`命中的`entry.Result.Key`是业务匹配结果，不是Task.Result。两例说明语法命中不能直接批量替换。

真实同步等待包括：

| 位置 | 调用关系与影响 |
| --- | --- |
| `Core/Services/FileLogService.cs:18::.ctor` | App在显示启动窗口前创建日志，构造内同步等待LogMaintenance.CleanupAsync；大日志/慢盘可能影响首次反馈，尚无专门延迟测量 |
| `Core/Services/Projects/PlanningExternalReconnect.cs:68::PlanningExternalFile.ResolveVerified` | 同步适配调用异步InspectAsync并做文件头/全SHA验证；若UI调用会停顿，需追规划预览/导出调用者，不能删除身份核验 |
| `Modules.AssetLibrary/FreeCanvas/OwnedPlanningReferenceImage.cs:21/30::ReadBounded/ReadThumbnail` | 同步DecodeGate.Wait保护受控解码；UI途径需用后台拥有者调用/取消，不能只改为无限并发 |
| `PixelTart.MatchV4.Dx12/...:112::Map`、`Core/.../MatchV4ComputeContracts.cs:22::Map` | 同步接口对Async后端适配，需区分CPU分析工作线程与UI调用；不得将这些命中直接称为驱动死锁 |
| `App/Services/Publishing/WpfPublishingRenderer.ManagedColor.cs:29/42`及`.cs:329` | 显式ICC读/写的同步适配，影响发布工作线程或UI取决于调用路径；后续分阶段计时 |
| `App/Services/SecondExposureDecoder.cs:54::ReadLegacy` | 旧二曝解码桥同步等待，历史算法结果兼容必需；需要保持取消/身份和线程归属 |

资源63项中包含持字段Semaphore、HttpClient与UI计时器，不能认定63处泄漏。应先按拥有者闭合：CompositionRoot创建→模块/VM用→关闭等待→释放；`GraphPixelAllocation`、`StudioGlobalResources.Pin/RetainBuffer`需保证在途任务结束后归还。位图Freeze只限制修改，既不证明释放上游decoder也不证明在途任务已完成；相关真实内存边界见 [05_IMAGE_PIPELINE.md](05_IMAGE_PIPELINE.md)。

空catch也有合理恢复：`OwnedPlanningReferenceImage`缓存损坏后仅再生当前已知缓存、`SelectionProxyJpegService`清理本次staging，取消另行抛出。F05/F06新增Trace只写异常类型，不输出源文件/用户路径。相对地R03无声ICC回退会影响用户对颜色的信任，必须单独对待。当前计数不覆盖“非空catch但只返回默认值”的所有异常吞没，例如偏好Load返回默认本属可恢复UI配置；不能推广到业务工作文件也默认覆盖。

## 8. 大型实现、重复与疑似无用代码

| 位置 | 实际规模/职责 | 判断 |
| --- | --- | --- |
| `App.xaml.cs::OnStartup` | 基线400行方法/完整931行；RC4 411/942行（入口62行） | 装配/恢复/系统服务集中，先按生命期收口；不机械切小方法冒充解耦 |
| `AssetLibrarySchema.EnsureAsync` | 292行方法 | 含既有版本迁移，长方法是风险线索；拆分需升级/回滚副本验证 |
| `MainViewModel..ctor` | 176行，主文件2987行 | 页面、导航、业务桥和事件多；构造职责及依赖方向需收口 |
| `SqliteShootBookingRepository.SaveAggregateInternalAsync` | 152行 | 事务聚合含幂等/并发合同，不能为行数将一致性拆散 |
| `PlanningSummaryDocument.Create` / `BookingDocumentWorkflowService.CopyAndAssociateAsync` | 144/133行 | 文档生成与文件/数据库联动需按真实错误边界拆分 |
| `AssetLibraryP3AutomatedAcceptanceDriver` | 2602行文件 | 诊断驱动不是用户业务复杂度，但配置/发布门禁要持续检查 |

精确重复组是`AssetLibraryPage.DisposeAsync`、`AssetLibraryViewModel.DisposeAsync`、`AssetLibraryWorkspaceHost.DisposeAsync`三处（Host基线489行，最终530行；Page166、VM2081未变）。同样的TaskCompletionSource/缓存DisposeTask外壳实现“同一次释放可等待”，各自`CompleteDisposeAsync`清理拥有者不同；当前保留比无证据合并更安全。没有做全仓近似重复/算法等价分析，不能宣称只剩这一组重复。

25个私有单次名称候选完整保留在inventory：例如`AssetLibraryPage.TagFilter_Click/RatingFilter_Click`、`FreeCanvasView.ShowLayers`、`MainWindow.TutorialExitButton_Click`、`ReferenceColorWorkspaceViewModel.EncodeJpeg`、`PhotoGradePageView.RenderFilmFrames/ShowVariants`、`PlanningCenterView.DocumentFormattingToolbar`等。已重新检索C#/XAML名字，目前不足以认定正式可删除：

1. XAML编译与样式/命令绑定、动态生成控件、事件订阅和反射调用不总以静态方法调用出现；扫描虽排除当前XAML文本同名，未做BAML/运行时引用求证。
2. `MainWindow.AutomatedDpiAcceptance`确有GetMethod/GetField/GetProperty访问；反射仅在诊断配置或特定路径时可达，但删除仍需核对全部配置和测试。
3. Kernel当前显式Register模块，不是自动反射发现所有private方法；不应以“可能反射”永久阻止清理，也不应凭单一默认AST自动删除。
4. JsonExtensionData、处理版本、旧Tutorial配置与历史配方是数据兼容合同；即便UI已退役，也应先证明旧数据读取/迁移/回退不依赖。

本轮未删除25项候选、旧解码/旧处理版本、历史验收入口或旁支成果。P3清理应在真实调用图、配置矩阵和历史数据回归完成后独立提交。

### 额外核对两项档期关闭失败

`tests/RAWSelectionAssistant.WpfTests/BookingCalendarSafetyClosureTests.cs` 的两个失败在 `closing.Cancel`。测试通过 `RuntimeHelpers.GetUninitializedObject` 构造未初始化窗口并反射调用 `Window_Closing`。RC4 的 `MainWindow.xaml.cs:217` 保留空处理器，真正的 `OnClosing` 先设置 `e.Cancel = true` 再排队，`CoordinateCloseAsync:233` 通过 `TryCloseBookingEditorVisual:443` 询问是否放弃。`BookingCalendarSafetyContractTests.EditorLifecycle_UsesOneDiscardGateForCancelReplacementAndWindowClose` 还要求出现旧同步取消分支的源码字符串。三个原始失败保留。[独立 WPF 补验](evidence/booking-close/README.md)实际调用 RC4 主窗口 `Close` 并等待 `PendingClose`。两场拒绝放弃各询问一次，窗口仍启用，未存标题或仅文档草稿得以保留，可继续编辑。文档字节和修改时间不变，合成文档服务写操作数为 0。该补验复用测试对话框和编辑器，未采用真实客户数据，不替换原三项失败。

## 9. 验收结论与下一步

九项产品修改逐项提交，新增 15 个测试均在 RC4 全量中通过。原有 165 项连续失败，另有 1 项复杂蒙版首帧预算从通过变为失败，3 轮独立复测均通过。完整 [RC4 失败和跳过清单](evidence/tests/rc4/final01/candidate-failures.tsv)与[基线逐项对照](evidence/tests/rc4/final01/vs-baseline.tsv)保留配置、授权、环境及产品断言的差异。关闭时同步等待、ICC 失败处理、缓存估算和旧 RAW 定位仍应优先跟踪。本次没有以删旧代码、减少验证样本或变更画质门槛消除失败。

产品优先核对收片与 R05 旧归片身份恢复。工程优先复现 R01/R02、R16 关闭中的保存和任务所有权，再处理 R03 色彩失败提示、R04/R09 预算与多 RAW 压力、R07/R08 跨进程读写、R10/R17 大库热点和 R11 模块装配。任何新增像素行为、数据迁移或候选删除都需保持既有版本、隔离回归与可回退证据，不能用降低画质、删除功能或放宽测试换通过。
