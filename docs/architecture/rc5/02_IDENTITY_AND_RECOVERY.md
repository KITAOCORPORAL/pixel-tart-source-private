# 摄影项目、原片身份与异常恢复

## 同一个项目如何认回同一张照片

日历、策划、联机、素材库、归片、暗室和相册有各自的记录。**项目连接业务，照片按来源和摘要追溯，交付按客户锁定的修订追溯。** 项目名、照片名、当前选中的分镜都不能代替身份。沿用已有 SQLite、工作文件及策划目录，本轮没有新增身份库或数据库迁移。

```mermaid
flowchart LR
    P[Projects.Id] --> B[ShootBookings.Id]
    P --> Plan[PlanningProjectState]
    B --> Plan
    Plan --> Shot[ProjectShot.ShotId]
    P --> Session[TetherSessions.Id]
    Shot --> Context[首次通知上下文]
    Session --> R[TetherAssets.Id]
    Context --> R
    R --> Link[原始分镜记录]
    R --> Change[归属纠正序列]
    R --> Operation[跨模块操作及图库关联]
    Operation --> Library[LibraryId 和 AssetId]
    P --> Index[归片原片索引]
    Index --> Studio[暗室目标及编辑版本]
    Library -.来源摘要复核.-> Studio
    Studio --> TIFF[送选 TIFF 和冻结回执]
    TIFF --> Album[相册和 ImageId]
    Album --> Lock[客户确认版本及修订]
    Lock --> Locate[按源摘要核验 RAW]
    Index --> Locate
    Locate --> Copy[隔离复制及历史凭据]
    Lock --> Delivery[按确认版本导出]
```

虚线表示可以核对的关系。正式验收中的暗室目标来自归片索引，未带图库 ID，不把摘要相同的素材强行合并。用户可以对同一原片建立多个版本，确认后修改主版和手工勾选均不改客户版本。项目历史是汇总视图，没有另一份确认状态。

| 数据及权威来源 | 何时写、如何读取 | 冲突与恢复 |
|---|---|---|
| `Projects.Id`、`ShootBookings.Id` | `SqliteProjectRepository`、日历仓储和策划的 `BookingId`。历史读取在一个快照里批量获取主记录、来源及输入 | 改名不按名称换项目。在线相册行逐张计数，本地归片用既有数字和规范名去重。无可靠本地计数的在线行显示横杠 |
| 当前分镜和原始来源 | `WatchFolderCameraAdapter` 在收到首次文件通知时取 `DiscoverySnapshot`，使用 `TetherCaptureContextStore` 保存项目、档期、分镜、当时图库或无库。按收片 ID 查原始 `ShotCaptureRelation` | 文件写稳前切镜不改原来源。旧记录缺可靠关系时不借用今日的当前分镜。拍摄时间与电脑首次看见文件的时间可能不同 |
| 现在应归到哪一镜 | `PlanningProjectStore.CorrectCaptureAsync` 锁定分镜目录，确认目标未归档且属于本项目，比较上次分镜与修订，追加 `CaptureCorrections` | 首次手分配可从空开始。甲改乙再改甲保留两次历史。旧界面覆盖新修改会被拒绝，刷新后再决定。原始收片、已写历史均保留 |
| 原件、收片与图库 | `TetherAssets` 和会话记录源路径及已完成项目副本。`TetherLibraryHandoffService.TransferAsync` 先核冻结目标，使用已成功提交的项目副本或源文件，读句柄核 SHA-256。`IdentityBridgeRepository` 记录 `CrossModuleOperations`、`TetherAssetLibraryLinks` | 按收片 ID 和图库 ID 串行认领、重查操作及来源，已就绪不再导入。换库拒绝重定向，未开库时显式选目标重试。标记冲突另行处理，不把界面刷新错误当成新照片 |
| 送选素材、原始 RAW | `SelectionAsset.LocalSourcePath` 可指向冻结 TIFF。`RawSource` 及导出旁的 `.kitao-export.json` 指明项目、目标、可选图库关联、源摘要、编辑版本、处理版本和输出摘要 | 相册或目标不一致、画面被替换或缺少可信回执时停止。普通导出仍允许导入，不伪造 RAW 身份。源路径属于本机提示，不能单独作为匹配依据 |
| 客户确认及交付 | `SelectionFinalResult` 是锁定依据。复制结束后 `OnlineSelectionRawWorkflow` 取工作区写锁，重读相册、版本、修订、已选 ImageId 集合，再将 `SelectionRawCopyReceipt` 去重追加到 `RawCopies` | 老 JSON 缺字段按空处理。复制记录只含身份、选择集合和时间，不存交付路径。写回失败保留文件并提示重试，修订不匹配不挂旧记录。项目历史只读匹配的确认记录 |

## 收到、已入库和未分镜的区别

`IdentityBridgeRepository.ReadCapturesAsync` 按项目读会话、收片、入库操作和图库关系。`CaptureReviewService.ReadAsync` 合并策划关系和最后一次纠正。工作台、联机拍摄、素材库、策划概览及项目历史共用核验视图。已归档项目可查看既有来源，不能修改归属或入库。

- 收到数以收片记录为单位。已入库、待入库、处理中、失败互斥。**未分镜是独立属性**，不能再加到总数里。已入库表示桥接记录和目标资产已确认，不能保证外置盘现在可读。
- 文件仍在探测且会话运行时为处理中。停拍后仍不稳定则显示失败。图库离线或切换为等待。操作或关联报错、来源歧义或仅有成功操作而缺少目标关联需核查。页面重新显示时可刷新详情，按照片定位原因，按当前会话和图库重试。
- 半写中断后，只有已停止、未归档、没启用项目或备份自动复制、未被其他操作认领且保留发现时文件标识的首次收片可以点 **重新核对写入**。Windows 卷和 128 位文件 ID 识别原文件对象，稳定后在同一只读句柄核对大小及写入时间。`FinishInterruptedProbeAsync` 比较原时间戳、会话、项目、重复来源和桥接状态，原地更新。再核原分镜后按正常入库流程读取内容摘要。
- 文件 ID 无法代替内容摘要。旧介质、断开的盘、重建的同名文件、换库、已产生自动副本或不唯一的来源不自动接管。先恢复原介质，再核对。发现前已经写错或同一对象被原地改写且没有旧摘要时，无法证明发现前内容未变。

[第五包五组现场](evidence/intake/RELEASE05-suite.json)和[切库现场](evidence/intake/RELEASE05-LIBRARY-SWITCH01.json)包含未开库补入、原分镜纠正、监控目录关窗、半写重开、保存失败恢复和 A 库入库后切 B 再回 A。切库结果 A 一份、B 零份。[最终安全回执](evidence/intake/RELEASE05-SAFETY-SUMMARY.json)将 7 项安全场景、2 组关窗重试和 2 组服务取消分别核算。`CaptureReviewTests`、`Version230WatchFolderSessionTests`、`TetherShotContextTests` 覆盖重复通知、延迟写稳、归档、旧修订和错误图库。实际拔盘、相机固件连续写入、任意多进程争用未验证。

## 为何以前客户选中却找不到 RAW

[调查与实现](evidence/raw/README.md)记录了 RC4 的错误入口。暗室送选冻结画面为 TIFF，旧 `SelectionResultSyncService` 只从提供的路径中过滤 RAW，候选被过滤光。已选行因此 `NotFound`，未选行 `NotSelected` 正常。现在锁定场景使用 `SelectionRawIdentityResolver`，未锁定的旧合同仍保留。

1. 核对客户相册与锁定结果，读取准备文件及导出回执，匹配项目、目标和版本，重新算送选画面摘要。已持久化的身份除了手工定位路径外必须一致。
2. 摄影师曾明确指定原片时先复核其 SHA-256。否则合并原路径提示、暗室和索引候选，在本次操作内按规范路径缓存摘要。能验证的路径一条则匹配，零条提示补定位，多条同内容要求人工选择。同名不同内容不会自动选第一份。移动或改名后重新扫描或逐张定位，指向不同内容时拒绝保存。
3. 所有已选行必须先明确，再复制到 `相册ID/v版本-r修订/ImageId/原片名`。同摘要复用，异内容不覆盖。持读句柄、重新计算源摘要，验证临时输出后发布。已完成的单张不因下一张失败被删除。普通归片、交付 RAW 和导出客户调色成片有独立入口和凭据。
4. 选片工作区和历史读取按当前项目及锁定修订验证。复制历史证明当时操作成功，不能证明今天目录仍在线或文件未被人改动。冻结 TIFF 或凭据丢失时不猜历史身份，可另建送选批次并保留旧确认。

[改名、离线、同路径替换、手选与重启边界](evidence/delivery/RELEASE05_WORKFLOW09_BOUNDARY_CORE.json)及[同一项目正式验证](evidence/delivery/RELEASE05_WORKFLOW09.json)分开记录。正式链路中的客户操作走随包服务 HTTP，拍摄端使用 WPF。[两张同名 RAW 的正式输出](evidence/delivery/RELEASE05_WORKFLOW09_DELIVERY.json)逐一对照来源、目标、版本和原生 16 位 RGB 像素。单独移除普通变体后只核验了客户快照和重启状态，未再导出图像。颜色算法、工作空间、位深与既有处理版本均未调整。

## 关窗和退出顺序

```mermaid
flowchart TD
    Start[关窗请求] --> Ready{有输出或未决编辑吗}
    Ready -->|需要处理| Open[提示并留在可编辑阶段]
    Ready -->|可以准备| Save[准备画布并保存策划 暗室 设置]
    Save --> Validate{目标与修订仍一致吗}
    Save -->|失败或取消| Open
    Validate -->|否| Open
    Validate -->|是| Stop[停止任务受理并等待在途任务]
    Stop --> Hosts[释放收片核验 联机和图库]
    Hosts --> Reminder[等候提醒查询并关闭模块注册表]
    Reminder --> Finish[发起最终关闭]
    Hosts -->|释放失败| Fault[保留已存文件和故障日志]
```

| 拥有者 | 启动、取消和结束依据 | 实测或尚存的边界 |
|---|---|---|
| `MainWindow.CoordinateCloseAsync`、编辑器和设置 | 普通关窗先处理智能文件夹和档期编辑，检查在线选片及暗室输出，保存画布、策划、暗室、窗口与设置，等待后重核版本。`Preparing` 失败恢复编辑，`Releasing` 之后不回滚已释放的服务 | [锁文件](evidence/intake/RELEASE05-locked.json)保留草稿和旧字节，解除锁后重试并重开。若已进入释放阶段再失败则报告故障，需重开保存的项目 |
| `TaskOperationBridge`、`TaskEngine` | 等待调度入队、实际执行和终态落库。即使排队取消根本没调用委托，也等引擎结束。`StopAsync` 停受理，等已准入任务注册，取消并等每个实际尝试及回调 | [专项](evidence/targeted.json)含排队取消复现和关闭排空，任务关闭不只依据最后一个同 ID 控制对象。不能据此推断所有外部插件已排空 |
| 收片、目录看守、图库 | 先停普通任务，依次释放核验、联机、图库宿主。手动扫描与停止共享完成边界。等候扫描、取消回调之后再释放访问资源 | [索引中关窗](evidence/intake/RELEASE05-INDEX-CLOSE01.json)与[监控关窗](evidence/intake/RELEASE05-watch.json)正常结束。索引覆盖归片文件扫描，不等于图库所有缩略图队列均已故障注入 |
| `ReferenceColorWorkspaceViewModel`、在线选片和任务处理器 | RAW、压缩等任务由各处理器接收取消。暗室读取、预检、送选代理和 TIFF 输出期间拒绝普通关窗，等结束再关。临时文件与完成凭据分别检查 | [第三包原生忙时验证](evidence/delivery/BUSY_NATIVE_SUPPLEMENT.md)命中两个提示并验证后续输出。弹框后自动继续编辑未走通，属 PARTIAL。硬件解码中强制退出未在窗口实测 |
| `App.PrepareNormalShutdownAsync`、提醒调度及模块注册表 | Dispatcher 仍活着时等在途提醒查询，停止计时器并释放，等待模块关闭并检查失败，普通 `OnExit` 避免重复同步等待 | 旧[提醒提前释放](evidence/lifecycle/reminder-before.json)触发 `ObjectDisposedException`，修复后[完成再释放](evidence/lifecycle/reminder-after.json)。初始化失败和诊断路径仍有同步回退 |

### 文件操作与整批重试

- **已复现的 P0**　旧移动流程先删源再写撤销，迟到取消或记账失败会危及唯一副本。另一处旧复制直接向正式名写入。[第三包关窗](evidence/intake/RELEASE03_COPY_CLOSE03_FAILURE.json)第二张仅写入 3,932,160 / 8,388,608 字节，已被标为取消的文件仍占用正式名。两类故障分别通过故障注入和普通窗口复现。
- `3397551c` 与 `6063c2e2` 使正向复制和逆向移动共用 `VerifiedFilePublication`。只创建目标旁唯一 `.gj-*.tmp`，持源读句柄，写出、刷盘、核验，在取消边界后无覆盖发布。清理仅限自己成功创建的临时文件。单张发布后写撤销及完成记录不被迟到取消打断。移动删除源之前先记撤销并再次校验源和已发布目标。写账失败保留已发布文件，需要人工核对。
- `0b66dbb4` 只对明确标记的正式归片启用整批清单。`MediaCopyService` 先去重、分配输出路径、计算原件 SHA-256，再在原 `TaskSteps` 预留序号 2147483647 保存清单，含任务和项目、每项 ID、大小、修改时间、摘要和目标。计划写入前取消不会产生正式输出，需要重新匹配。新策略需要额外读取整批原片，大批量和慢盘有成本。
- `MatchedCopyRecovery` 通过原任务引擎重试，脱离已失效的页面委托。校验任务、项目、序号、只复制、目标范围、链接、唯一性和已执行项。已完成核输出字节数和 SHA-256，允许原盘这时已离线。未完成核源时间、长度、摘要并要求目标空闲，整批预检后再开始补齐。已有同名异物、缺凭据、已发布但未记完成、手动修改、清单损坏都停止自动恢复。重试只补文件和原任务，不回写已离开的项目页面或虚构导出报告。旧任务及直接调用通用执行器没有这份事后补造的清单。
- [第四包关窗](evidence/intake/RELEASE04_COPY_RETRY01_BLOCKED.json)在临时文件真实增长至 1,310,720 字节时关闭，30 个源未变，正式残件和临时残件均为零。重开后工作台错误地先展示旧扫描与匹配卡片，导致重试不可达。[服务测试](evidence/intake/RELEASE04_COPY_SERVICE01.json)只证明一个已尝试项可恢复。两者各自保留，不能替代后续窗口重试核验。

### 最终包如何恢复归片

工作台右侧任务中心按最近更新时间排列，默认保留进行中任务和两条最近终态。更早的记录在 **更多 → 显示较早任务**，范围为当前加载的最近 200 条。清空已完成任务只移除完成卡片，取消、部分完成和失败保留。历史读取得到旧快照时不覆盖更新的进度。首次载入已有任务时先建命令再处理快照，避免命令为空。重试按钮前移至卡片上方，取消时不再把零个失败编成一张失败。动作遵循现有任务重试次数限制。

[首次中断](evidence/intake/RELEASE05-COPY-RETRY01.json)与[已有完整输出再中断](evidence/intake/RELEASE05-COPY-RETRY02.json)均通过普通 Windows 窗口完成真实扫描、匹配、复制中关窗、重新启动、点击可见按钮、正常退出。第二次观察到 1 张已完成，下一张临时文件增长至 1,572,864 字节。再次启动后在同一任务补齐 30 张。第一张创建时间、写入时间和 SHA-256 未变，全部源文件和清单完整，无额外文件。每组为 30 份同一合成 JPEG 加填充，每份 8 MiB，不能代表 30 份不同的 RAW。两次各 5 个界面阶段及 22 项核对。

### 非正常退出与恢复

[独立进程试验](evidence/interruption/RESULT.json)直接加载最终包 Core。每组由单独的测试进程生成 3 份各 1 MiB 的确定性字节流，文件名后缀为 JPG，不解码。程序在指定边界自行退出，另一进程调用真实 `TaskRecoveryService` 和 `RecoveryCoordinator`，无手写任务状态、用户库或强制结束其他进程。两个数据库均从运行中识别为已中断，原任务重试 1 次。所有源内容和已发布文件保持不变，数据库完整且无外键错误。

| 自退位置 | 重启结果 | 判定 |
|---|---|---|
| 第二张已写临时文件、尚未发布 | 1 张正式文件补到 3 张，三项完成，旧 1 MiB 临时文件仍在 | 恢复 PASS，自动清理 PARTIAL |
| 第二张已发布、尚未记撤销和完成 | 2 张完整文件保留，只有 1 项已记账。重试遇同名输出停在 `CheckpointInvalid`，没有覆盖或虚报完成 | 文件保护 PASS，自动续传 FAIL，需要人工核对 |

试验可通过 [run.ps1](evidence/interruption/run.ps1) 指定全新目录、解压后的 `GuangJing-x64` 和 [package.json](evidence/package.json) 重现。不能用扩展名筛选批量删除旧临时文件。下一步应在创建之前登记本次临时名和所有权，恢复时按任务、文件标识和完整摘要提供明确的核对或清理操作。进程自行退出没有模拟真实硬盘掉电。

### 尚未覆盖的恢复边界

策划使用项目写锁、临时文件和同目录替换。SQLite、图库文件、策划 JSON 和相册工作区之间没有统一的跨文件事务。突然断电可能留下临时文件或造成文件已发布而数据库未记完，需要保留现场、检查来源和目标后再处理。不能从进程内锁推出多台电脑和多进程间互斥。遗留 JSON 索引回退、真实掉电、磁盘写满、硬件断连和在网络共享目录上发布的语义仍需单独测试。未修改旧库结构，不需要迁移或反向迁移。保留 RC4 与测试前数据，回退入口见[发行说明](05_RELEASE_RESULTS.md)。

依据包括[SQLite、WPF、FileSystemWatcher 和文件身份](evidence/sources.json)、[.NET 文件创建、复制、移动及运行库实现](evidence/io-references.json)、[集合排序和通知](evidence/panel-references.json)。使用原框架和 BCL，没有引入外部代码或新增运行时包。
