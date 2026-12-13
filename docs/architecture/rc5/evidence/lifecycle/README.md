# RC5 关闭、后台任务与恢复独立审计

> 阶段记录，保留此时的风险判断。后续 `416e95e1`、`147445bc`、`e91ac7c7`、`1dd545ef` 已改动任务取消、退出顺序与半写恢复。最终结论见[身份与恢复](../../02_IDENTITY_AND_RECOVERY.md)。

本目录是任务五的补验，不是普通最终EXE验收。产品修复 `a47a1e40` 仅限 `BookingReminderServices.cs` 和独立新增 `BookingReminderShutdownTests.cs`。未改App、MainWindow、像素或其他正式测试。所有数据库、草稿、临时构建位于全新 `artifacts/gj-rc5/lifecycle`，不用真实用户库，不强杀进程，不启用浏览器或切换输入桌面。

## 已复现并修复

预约提醒 `ProcessRangeAsync` 已进入数据库查询但未返回时，原 `StopAsync` 仅停timer/退订事件就返回，`DisposeAsync` 随即释放 `_gate`，查询返回后finally的Release抛 `ObjectDisposedException`。真实旧候选Core＋受控阻塞repository复现，见 [reminder-before.json](reminder-before.json)。这是服务实际执行，不是仅搜索源码。

现在用生命周期锁把停止标记和进gate原子化，停止后排除晚回调；Stop等待已进入查询退出，Dispose共享单次任务并在drain后才释放gate。取消调用方等待不取消内部清理；Start等待前次停止，startup generation防止停止期间等待的启动查询又安装timer，显式重启仍可用。真实新Core重放见 [reminder-after.json](reminder-after.json)：Stop/Dispose在查询完成前均未完成，放行后无异常。没有改通知触发规则或数据库格式。

先实际下载并核对[微软Timer.DisposeAsync文档](https://learn.microsoft.com/en-us/dotnet/api/system.threading.timer.disposeasync)。异步timer callback的同步返回并不能证明其fire-and-forget Task结束，所以只改成DisposeAsync不够，本修改按产品查询gate等待实际临界区。HTTP快照摘要在 [regression.json](regression.json)，没有复制第三方代码。

## 根关闭与任务所有权

以下路径均为仓库相对路径；VM指 `src/RAWSelectionAssistant/ViewModels`，Core指 `src/RAWSelectionAssistant.Core/Services`。

| 对象/拥有者 | 启动条件与业务入口 | 取消、完成状态、释放顺序 | 审计结论 |
| --- | --- | --- | --- |
| 根MainWindow.CoordinateCloseAsync | 普通Closing：同步收集其他subscriber取消，再Dispatcher后台排队唯一close task | smart-folder和档期编辑确认→disable root→canvas准备→Planning.Flush→R53.Flush→复核目标/revision→Releasing→Tether.DisposeAsync→图库Host.DisposeAsync→App.PrepareNormalShutdownAsync→window state→最终Close；准备失败恢复Open/IsEnabled，释放失败Faulted | 正常保存失败不释放工作区；最终释放后取消不能继续编辑，明确提示重开。不能将独立服务结果替代此整段窗口验证 |
| 策划VM自动保存 | `PlanningCenterViewModel.Document.cs` 编辑revision＋450ms debounce；`FlushAsync` | cancel debounce，saveGate等前次写，先durable draft→shot文件→document文件；成功才清pending和draft，异常false留草稿；MainWindow await返回false则不进Releasing | 锁文件/恢复有真实服务和既有WPF证据。尚未在普通root中精确卡住策划写入后点关闭 |
| 任务中心/CompositionRoot.TaskEngine | `ApplicationCompositionRoot.CreateAsync` 注册file bridge/RAW/batch/publishing；RunOperation/工具开始任务 | 每任务CTS；Cancel只置Cancelling和发token，WaitForCompletion才等handler和terminal持久化。没有全局Stop/Dispose/拒绝新enqueue接口 | **P1未闭合**：普通根关闭未统一cancel＋drain，Registry Shutdown不能覆盖这些独立业务实例；见tasks.json。可能退出后记录Interrupted并待恢复，不保证正常关闭每个在途文件任务已停止 |
| 文件复制/TaskOperationBridge/FileOperationExecutor | MainVM.RunOperationAsync或工具写目标目录 | linked task/operation token；每项safe boundary，CopyCreateNew分块token，校验和undo journal；取消清自身未完成输出、已完成留存；RecoveryCoordinator按OperationItems继续/回滚 | 实际文件恢复现有tests通过；普通根在copy中关闭UNVERIFIED；不把任务Cancelled与数据已提交混淆 |
| 联机TetherCaptureVM/WatchFolderRuntime | 开始联机/监控目录 | 根先await VM Dispose：lifetime取消/adapter新发现上下文禁用→session退订event、complete channel、stop watcher、cancel、await两个worker＋manual reconcile＋scheduled snapshot→Stopped记录/快照→dispose事件源/gates→VM后台任务→ReferenceMode等资源 | 本轮他线78bd2bb6与92705c39负责收片关闭修复；本目录只核源码，不重复claim其普通验收 |
| RAW解码LibRawDecoder/调用者 | 暗室load、工具RAW转换、代理RAW分支 | 调用级token及LibRaw本地句柄作用域；正在native解码只能按实际检查点响应。工具由TaskEngine持有，暗室由VM activation/preview CTS持有 | 没有全应用统一RAW owner；本目录未在native解码中关闭root。先前真实RAW/TIFF probe只证明服务取消与输出 |
| TIFF导出/ReferenceColorWorkspaceVM | 暗室ExportAsync持有_exportCancellation，栈和冻结源 | `FlushR53BeforeCloseAsync` Targets非空且IsLoading/IsExporting/IsInstantGenerating则false，保持根打开；Dispose仅发取消，由导出finally释放其CTS。TIFF pipeline临时写与commit检查token | 正常产品设计为等待导出完成后再退出，不是根自动取消TIFF。性能目录验证真实行级取消/无残片/重试，不等于此root交互通过 |
| 送选准备OnlineSelectionViewModels | 创建选片/导入→GenerateProxyAsync→本地proxy→Save | 单调用token，临时文件自行清理/原片不动；部分重试入口CancellationToken.None；未发现该VM根级Dispose/drain，OnlineSelectionModule是注册占位，不持有业务VM | **P1未闭合**：没有普通关闭统一准备任务ownership。真实代理取消见perf，但任务准备中关闭root UNVERIFIED |
| 图库AssetLibraryViewModel/Host | library打开、查询、导入、分析、分页 | shared Dispose→拒绝新操作/IsReady false→lifetime/query/batch取消→DrainP3Operations→initializationGate→repository及inspirationTray→连接池/图库写租约 | 既有WPF5项含并发Dispose drain/失败保持live lease，通过；窗口包完整索引中关闭未测 |
| 旧归片索引MainVM/MediaIndexService | RunOperationAsync scan→Task.Run枚举/JPEG metadata→ReplaceAsync | token每目录/文件、SQLite事务删除插入同事务取消回滚；JSON fallback fixed tmp＋Move，取消直接抛，无finally清tmp | 主路径SQLite取消回滚已测；JSON fixed tmp存在并发冲突及取消残tmp风险，**P2未改**。根未await MainVM operation completion，归入TaskEngine缺口 |
| 预约提醒CompositionRoot.BookingReminderScheduler | 应用启动Start；timer及BookingChanged触发查询 | 本次修复停止新回调→等待active query→Dispose gate；具体查询未强制取消而是排空，以保事务/通知一致 | 服务race已修复。App.OnExit仍同步GetResult等待，现有订阅用Post但未普通UI卡回调实测；慢DB可拖延退出，宜迁入活Dispatcher async准备阶段 |
| App、模块Registry和数据库 | 根PrepareNormalShutdown缓存task，Registry逆拓扑shutdown | 正常await registry，检查Failed；OnExit capture pipe→reminder stop→settings save→tether再dispose→singleton/VM订阅/Reminder dispose→http/appearance→registry再次shutdown；中央PixelTartDatabase每次connection await using但Pooling=true | Registry只关闭模块实例；RawTool/OnlineSelection/AssetLibrary模块没有对应业务engine drain。库repository清pool在自身owner排空后；中央库无全局Dispose，有池化句柄不等于连接泄漏。未制造断电/磁盘满 |

```mermaid
flowchart TD
  C[普通Closing同步退栈] --> P[准备并保存当前目标]
  P -->|取消或保存失败| O[Open并继续编辑]
  P -->|成功及revision复核| R[Releasing]
  R --> T[联机停止并排空]
  T --> L[图库取消并排空后释放仓库与租约]
  L --> M[Registry逆序关闭]
  M --> W[最终Close与App.OnExit]
  R -. 尚缺统一接入 .-> E[任务中心文件/RAW/批量与送选准备]
  W --> B[提醒停止排空后释放gate]
```

## 实际运行与边界

| 要求场景 | 证据与结果 | 不能声称的部分 |
| --- | --- | --- |
| 正在保存策划时关闭 | 本轮PlanningWriteRecoveryTests PASS；store锁目标失败→原字节不变→新store读draft→重试/clear PASS；WPF ShellFlush captures pending row、invalid/IO failure recovery PASS | 服务与受控WPF，未实际普通root在途保存关闭 |
| 正在收照片时关闭 | 他线既有专项与收片修复，本目录核drain源码 | 本目录无新增普通收片窗口成绩 |
| 正在复制文件时关闭 | TaskEngine取消≠完成probe、真实RawCopyServiceTests与RecoveryCoordinator PASS | 未普通root中止copy；复制异常与取消由实际现有测试验证 |
| 正在导出TIFF时关闭 | R53 flush busy明确false；perf真实TIFF取消2.531→1.233ms无commit/tmp且重试同SHA | 该计时不是根关闭；未点击普通关闭按钮 |
| 正在生成选片预览时关闭 | perf真实TIFF代理取消83.813→80.557ms，0commit/tmp并可重试 | 根级owner/drain仍未接入，不能宣布关闭安全通过 |
| 正在索引图库时关闭 | WPF ConcurrentPageAndHostDisposal共享task并await真实tracked操作PASS；SQLite Replace中插入后取消整体回滚PASS | 阻塞tracked delegate非真实5000图索引；普通根索引关闭仍UNVERIFIED |
| 取消关闭后继续编辑 | 既有WPF ExistingSaveConfirmationRejectsCloseUntilWriteRecovery PASS | component保存确认，不等同普通根取消按钮验收 |
| 保存失败后重试 | WPF FailedHostCloseNeverReturnsFalseSuccessAndCanRetryAfterSave PASS；独立store锁文件failure/retry PASS | 最终普通包未绑定 |
| 强制中断模拟后重启恢复 | 隔离SQLite故意存Running＋TaskSteps，新repository TaskRecoveryService→Interrupted且checkpoint原表保留PASS；RawBatchTaskRecoveryClosure PASS | 没有结束进程、强杀、断电。RawBatch用确定性假encoder/service，不能称真实RAW导出崩溃重启通过；TaskRuntimeState Get本身不回填Checkpoint，应核TaskSteps/专用recovery store |

本次实际测试三份TRX摘要在 [regression.json](regression.json)：**专项100 PASS；补恢复18 PASS、1 FAIL；独立已有WPF DLL 5 PASS，共123 PASS/1 FAIL/0 SKIP**。失败为策划copy的符号链接测试缺Windows创建symlink特权，保留Failed；不启用管理员/开发者模式、不削弱断言。新增Reminder3项属于100内，不重复相加。WPF5项通过私有非输入Windows desktop执行，未用CUA、不切换用户桌面，不是鼠标普通窗口。

`Program.cs` 独立临时探针真实引用编译Core（修复后SHA `28a52889…152fd6b`），受控repository/handler只提供阻塞与故障边界，不模拟像素。见 [tasks.json](tasks.json) / [planning.json](planning.json)。probe根full01先误认为repository.Get会回填checkpoint，full02漏捕锁文件的UnauthorizedAccess而退出；修正探针后新根full03真实通过，旧失败根保留，不记产品回归。最初after-build probe缺平铺native sqlite依赖导致构建错误，新隔离bundle修复，非产品缺DLL。

复跑：构建 `LifecycleStudy.csproj -p:ProductDir=<含Core和SQLite平铺依赖目录>`，将artifacts输出及TEMP均设到新根；执行 `LifecycleStudy.exe <从未存在的case-root> <label>`。before回执使用旧版短探针（仅提醒段），后续代码增加任务/策划不会覆盖旧记录。运行 `summarize.py <lifecycle-runtime-root> <既有WPF DLL>` 生成脱敏TRX摘要。没有性能优化指标或关闭总耗时承诺。

## 未闭合事项与建议顺序

1. P1：先为CompositionRoot任务engine增加拒绝新任务→取消/按政策继续→await每项terminal持久化的统一shutdown，再接正常根async准备。对copy/RAW/批量/发布分别验证，不把CancelAsync返回当完成。
2. P1：给OnlineSelection创建/代理准备明确session拥有者与closing token/await，并阻止晚结果保存/导航；正常关闭重试和确认客户版本保持原身份。
3. P1：将提醒Stop及设置保存移到活Dispatcher异步准备，OnExit只消费已完成结果；本次限Scheduler修复不跨文件改App。
4. P2：JSON索引fallback改唯一临时文件＋finally清自身文件（先补真实取消测试）；不改权威SQLite格式。
5. 普通最终包按上表逐项再做关闭、取消关闭、保存失败重试。大图/RAW独立服务PASS无法替代窗口与重启实际验收。
