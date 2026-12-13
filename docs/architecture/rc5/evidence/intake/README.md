# 普通窗口收片异常补验

当前交付为第五包 `70b59411`。先看[七项安全场景及两次关窗重试](RELEASE05-SAFETY-SUMMARY.json)和[首次中断](RELEASE05-COPY-RETRY01.json)、[部分完成后中断](RELEASE05-COPY-RETRY02.json)。进程异常退出在[独立试验](../interruption/RESULT.json)中仍有未自动恢复的情况。下文按时间保留各版结果。

独立新建摄影项目、监控目录、图库和策划，不继承或修改此前任何验收/用户项目。输入1张640×480合成JPEG，不是真实RAW；工作bench原有工具生成。产品通过正常UI入口操作，Windows私有非输入desktop，不切换用户桌面，不打开浏览器/资源管理器，不使用Computer Use。不改产品或正式tests。

中间版 `root/panel01/app` 实跑5个阶段全部通过，绑定EXE SHA `3f27627a4ec2bc474b3794c5c55e8cdbb5bf153685e87cd74bf1b53f9255ed04`。原始case为全新 `root/intake-probe01`，脱敏核验见 [PROBE01_VERIFIED.json](PROBE01_VERIFIED.json)。

**第一包历史记录**：源码 `3e16dd8c5065de0ae24c9664cbb08f8d80af23b5`，EXE SHA `be0d51a2795b8fab876eff868d7ed59a30b7c7a9651ca09ce695ac4961213e62`，产品版本自带相同提交；Core SHA `960fdb64dc8adaeed2ce1cac130ef7e656456d54a5a92aa6c99c3b0d53475c16`。新case `root/intake-final01`，同样5/5普通UI阶段、12/12持久化检查通过，见 [FINAL01_VERIFIED.json](FINAL01_VERIFIED.json)，与当时首包发布 EXE 摘要匹配。

1. 普通入口创建项目、索引、保存；不打开图库、不建策划或分镜。
2. 选择该项目启动看守，复制新合成JPEG到新watch目录；收片核验显示“收到1、已入库0、待入库1、未分配1”，图库离线说明和重试禁用均实际检查。
3. 停止watch，普通入口新建IntakeQA图库，回核验单张重试；变为“已入库1、未分配1”，重试随后禁用。
4. 新建同项目策划及1个分镜，核验中手动指定；变为“未分配0”，重复刷新后未增加照片，重试仍禁用。
5. 普通关闭按钮退出，exit0，无强制结束。

只读SQLite/JSON核验12/12：1项目、1receipt、1Ready bridge、1Ready idempotent operation、1library asset；bridge/asset/source SHA一致，原合成源未变；冻结收片context的CurrentShotId和DiscoveryLibraryId始终null，手调另增唯一correction从PreviousShotId=null→后建ShotId，保持原始历史。中央库和图库integrity/foreign key检查通过。没有为了通过直接写库或给产品隐藏业务命令。

`WindowCapture` observer仅复制普通窗口渲染截图，业务动作通过UIA可见控件；截图目视核对项目、状态、分镜和说明完整，无截断/遮挡。原截图含本机隔离case路径仅保留artifacts，不复制到Git；未上传真实照片。检测依据不限截图，而是可见状态断言及真实持久化计数。没有测不同步磁盘、源丢失、权限故障、多张并发、真实RAW或真正重复点击入库，因为已入库retry正常被禁用；“无重复”覆盖这一单张重试/刷新/手调链路。

## 正式包看守运行中正常关闭及重启

另建完全独立case `root/intake-watch-final01`，同一正式包5/5普通UI阶段、11/11核对通过，见 [WATCH_FINAL01_VERIFIED.json](WATCH_FINAL01_VERIFIED.json)。无图库、无策划分镜，watcher已收到一张稳定合成JPEG，核验1待入库/1未分配；**不按停止看守**，通过普通关闭按钮退出，实测3378.4002ms、exit0。随后启动同一正式EXE，UI选择该隔离项目，刷新仍显示1待入库/1未分配、retry禁用；再普通关闭exit0。

只读核库：仅1会话且Stopped/StoppedAtUtc已保存，1项目/1收片；冻结shot/library仍null；0bridge/0operation/无图库目录，未自动导入或遗失记录；源SHA不变、数据库完整性通过。两次不同PID、相同EXE摘要，记录两次正常launch。不是强杀或崩溃重启；**关闭时照片已稳定收到、watcher仍运行，未覆盖大文件写入或入库事务中途关闭**。无需“模拟完成”替代实际退出。

截图仅留本机artifacts，没有复制入Git。已实际查看正式`intake-final01/04-manual-assigned.png`和`intake-watch-final01/watch-reopened-pending.png`，确认说明、项目、状态、手调历史完整可见。可同时核`intake-final01/02-no-library.png`、`03-retry-filed.png`。UI本机截图时间依运行机时区，JSON启动时间保留UTC，不能将截图时刻换算为产品构建日期。

复跑：`run.ps1 -Case <从未存在的新隔离根> -Product <普通EXE>`；看守关闭重启加`-WatchClose`。新建同名`-tools`兄弟目录，TEMP及全部构建写新工具根；复用既有只读workbench/desktop/Keys/observer源。完成后 `python verify.py --case <新根> --output <脱敏结果JSON>`，看守分支加`--watch-close`。中间回执不覆盖、正式两次新case，src/tests全程只读。

## 追加：JPEG尚在写入时正常关闭

新增独立 `DelayedWrite.cs`，`run.ps1 -DelayedWrite` 使用全新case。合成15952字节JPEG以1024字节块间隔150ms写到7976字节，Flush(true)且保持写句柄打开；不是把完整JPEG预先写好后假称处理中。产品FileStabilityProbe无法在写句柄存续时判稳定，普通收片面板实际断言“处理中1、已入库0”。根关闭正常退出后才写余下7976字节并核原源/成品全字节SHA一致。

正式case02及03已实际验证半文件＋Processing→正常关闭（2858.0815/2521.8258ms、exit0）→源完成且SHA不变→新PID普通重启→旧收片显示失败1/未分配1、重试禁用。case04再次观察相同问题，关闭2530.1167ms。数据库旧receipt保留Probing/Pending、ReadyAtUtc=null，源没有被删除或截短。**恢复缺口已告知主代理：旧不稳定收片没有自动重新探测，CaptureReview.Editable要求Stable导致该张Retry禁用。** 源码提示Stopped会话不会由默认Start复用，但默认Start后旧receipt是否恢复未完成UI验收，不能把这个推断当实测。

前置工具失败全部留独立根：case01把仅会话中可见的“文件处理”工具组误设为启动页必需，写文件前就BLOCKED；case02高级“导入启动前已有文件”在启动页不显示；case03多余重新选已恢复目录时原生picker超时。它们不覆盖已通过回执、不当产品失败。对自有PID的后续清理均先核launch PID/创建时刻/EXE摘要/非输入desktop，只请求普通关闭；case02/03都有应用退出日志。没有强杀、移动用户文件、直接改DB或开启浏览器。

高级ImportExisting/检查器/顶层核对能否在同项目恢复旧receipt尚未完成，不据默认路径失败断言“所有途径都无法恢复”。没有添加产品修复，也没有测关闭取消后编辑。初次自建`__pycache__/verify.cpython-312.pyc`已单文件移动到本机 `root/intake-pyc-owned`，其他文件未动，后续Python使用-B。

case04默认Start控件的UIA可见匹配也BLOCKED，保留其阶段原文而非冒称实际完成；[DELAYED_OLD02_VERIFIED.json](DELAYED_OLD02_VERIFIED.json)与[DELAYED_OLD04_VERIFIED.json](DELAYED_OLD04_VERIFIED.json)分别记录安全/源字节验证和已确认的核验恢复FAIL，整体PARTIAL。原driver退出观察超时而退出回执为false，后续对身份匹配PID仅普通关闭，case01~04均已不存在；case02~04应用日志各有“应用程序已退出”。不根据进程不存在单独伪造exit0。

## 第二版正式包复验结果

源码 `1dd545efeae61ab9dc510e135d193922a65b6c48`，EXE SHA `9887decc432e3e39febbc958e14be420a04cb8be3986ae71cc73a29ed2dc6611`；清单为当前package.json，第一版清单另存first-build/package.json。旧第一版结果均保留原SHA，不挪作新版通过。

| 第二版独立case | 普通UI阶段 | 脱敏实测结果 |
| --- | --- | --- |
| `intake-repair-release02-02` | 8/8 PASS | [RELEASE02_REPAIR02_VERIFIED.json](RELEASE02_REPAIR02_VERIFIED.json)，20/20核对PASS |
| `intake-normal-release02-01` | 5/5 PASS | [RELEASE02_NORMAL01_VERIFIED.json](RELEASE02_NORMAL01_VERIFIED.json)，13/13核对PASS |
| `intake-watch-release02-01` | 5/5 PASS | [RELEASE02_WATCH01_VERIFIED.json](RELEASE02_WATCH01_VERIFIED.json)，11/11核对PASS |

专属恢复流程 `-RecoverInterrupted` 已完整执行：半写7976/15952B、实际Processing1→普通关窗2871.1125ms exit0→退出后补完源且SHA一致→同项目新PID普通重启失败1→点击`CaptureReviewRecheck`→1待入库→新建图库→单张retry→总1/已入库1→普通关闭exit0。停止会话没有被重新开启，同冻结context对应的**原receipt GUID**稳定为Stable/Ready，唯一Ready bridge/operation，实际查`asset-library-v16.db`唯一AssetItems资产，bridge/asset/source SHA一致。原片、原收片和未分配历史不改写，没有重复接片。

`verify_delayed.py --repaired` 强制实际唯一图库数据库（.db或.sqlite）；未找到、找到多库、缺AssetItems或行数不为1均不能通过，缺项初值false；同时核中央/图库完整性。新按钮在稳定后会隐藏，脚本只发一次Recheck，等待刷新可用后实际状态，不等待按钮永久存在。普通入库后手调13项再次验证；watch普通关窗3954.1697ms并重启，仍1待入库、Stopped会话，无误入库。

`intake-repair-release02-01` 首次使用旧工具紧接retry发送Refresh，触发UI命令竞争，后续附着工具读ExitCode也出错；虽然补操作后真实库已1asset且日志已退出，阶段和退出回执不完整，保留 [RELEASE02_REPAIR01_BLOCKED.json](RELEASE02_REPAIR01_BLOCKED.json) 为BLOCKED/恢复UNVERIFIED，不列入完整通过。新case02只等counts、不紧接刷新，整段正常取得exit0后才计PASS。工具在Refresh禁用期间的一次ElementNotEnabled日志不等于业务异常，最终实际UI和数据库合同均通过；正式8阶段原回执保留。

已查看新版`intake-repair-release02-02/repair-one-filed.png`与`intake-normal-release02-01/04-manual-assigned.png`：恢复1张素材和手调历史正确，未出现缺图或控件遮挡；截图仅本地，不进Git。其它可查看`slow-processing-before-close.png`、`repair-rechecked-waiting.png`、`intake-watch-release02-01/watch-reopened-pending.png`。边界仍为1张合成JPEG、非RAW/真实大文件/磁盘满/强制中断/取消关闭继续编辑；不推广为所有相机与所有容量已通过。

## 第二版追加：策划未保存与写入失败时的普通关闭

正式相同EXE另外新建两套摄影项目/策划，在独立非输入desktop实跑；不复用以上项目，也不改产品/正式测试。独立`CloseWork.cs`与`run-close.ps1`只复用已有窗口driver和只读截图observer。

| 隔离case | 实际过程 | 结果 |
| --- | --- | --- |
| `close-immediate-release02-02` | 聚焦真实“文档内容”编辑框，owned root同线程消息队列WM_CHAR输入正文后紧跟WM_CLOSE，0.0892ms内入队；经过普通OnClosing保存，exit0；新PID普通重开策划、UI正文和JSON正文一致，再正常关闭 | 4/4阶段、11/11核对PASS，见 [RELEASE02_CLOSE_IMMEDIATE02.json](RELEASE02_CLOSE_IMMEDIATE02.json) |
| `close-locked-release02-01` | driver仅打开新隔离planning.json读句柄、FileShare.Read，允许读但禁止原子替换；改正文后点普通关闭，看到保存失败且窗仍开；原文件字节不变、durable draft存在，继续输入；解除锁→产品“保存/重试”→普通关闭exit0；新PID普通重开UI正文和JSON一致，再正常关闭 | 4/4阶段、11/11核对PASS，见 [RELEASE02_CLOSE_LOCKED01.json](RELEASE02_CLOSE_LOCKED01.json) |

即时关闭0.0892ms为发消息入队耗时，**不是应用退出耗时**；字符与close处于同一个owned窗口队列，焦点实际编辑框接收字符，正文绑定经过产品逻辑。它是原生消息驱动的普通窗口，不是鼠标物理点击或仅service测试；未侵入VM、未直接写JSON。450ms是产品自动保存debounce配置，不能声称测了每次dispatcher调度延迟。重开UI与文件确实保留最后正文，说明该路径没有因为尚未等debounce而丢草稿。

`close-immediate-release02-01` 首次使用UIA SetValue/Invoke分别返回约2秒，总4.04秒，未满足<450ms前提，虽普通退出exit0也保留为[BLOCKED](RELEASE02_CLOSE_IMMEDIATE01_BLOCKED.json)，不算该场景通过。改用原生队列后新根重跑，旧文件不覆盖。锁文件场景是**关闭因保存失败自动留在Open**，没有额外“取消关闭”按钮；继续编辑已经实际验证，不能改称点击了不存在的取消按钮。锁仅新建隔离文件，不作用用户资料、原照片或已确认交付。

所有源合成JPEG SHA不变；两套中央数据库integrity/foreign key检查通过，独立项目/策划均1个，成功后草稿清除。已目视本机`close-locked-release02-01/locked-close-retained.png`与`close-immediate-release02-02/reopened-planning-content.png`，内容完整、可继续输入，无遮挡；截图只留artifacts。此轮未再扩为图片/富文本/分镜表格/多页策划/断电或磁盘满测试。

复跑：`run-close.ps1 -Case <新根> -Product <普通EXE> -Mode immediate|locked`；`verify_close.py --case <case> --output <脱敏JSON> --mode immediate|locked`。所有退出都通过正常关闭、均未强杀；实际工作目录、PID等只留原始本机回执，不进Git。

## 连续五组重验入口与第三版实测

`run-suite.ps1 -Root <从未存在的套件根> -Product <新包EXE> -Package <新包清单> -SourceCommit <40位源码SHA> -ExeSha256 <64位EXE摘要> -EvidencePrefix <全新结果前缀>`。

启动前核清单/指定源码SHA/实际EXE摘要三者一致，并将清单快照到本机新Root；每项再次核EXE未变化。连续顺序：`repair`→`normal`→`watch`→`immediate`→`locked`，每项独立新子目录和非输入desktop。每项调用现有正式窗口协议，无自动重试或强杀；失败留原case并继续独立下一项，脱敏JSON与最终`<前缀>-suite.json`分别记录runner、validator、实际check数量和结果，不把部分通过汇总为全通过。

三个验证器新增`--package <明确清单快照>`，将实际EXE及ProductVersion内源码提交一致列为强制check；结果目标已存在直接拒绝覆盖。close验证不再硬编码第二版SHA；不重写既有二版/一版回执。

第三版已实际执行全套：新Root `root/release03-intake-suite01`，发布源码 `ef460de5740f22be916b6eda9e546b7580823d39`，EXE `f192386df6c65784937e23dd0b46c4ac768cd2560aa43a97c24a5e73c4e91fb2`。真实manifest快照摘要 `469a07d43945e12450e90e8a65e48651808e271486f0f8c895311c3f1d5b49a5`。总回执 [RELEASE03-INTAKE01-suite.json](RELEASE03-INTAKE01-suite.json) **5/5场景、26/26普通UI阶段、73/73核对PASS**：repair21、normal15、watch13、immediate12、locked12，每组独立新项目/新进程，全部正常退出。增多check来自显式清单与version源码绑定，非放宽旧门限。

半写关闭3181.095ms，正常watch运行关闭2798.2855ms；即时正文输入/close同native queue入队0.1117ms（不是退出耗时）。repair仍原receipt恢复后1bridge/operation/library asset，普通手调未改冻结历史；锁文件阻止关窗后继续编辑、解锁保存、重开正文一致。已目视本地`release03-intake-suite01/repair/repair-one-filed.png`与`locked/locked-close-retained.png`，仅截图读取，无隐式业务命令。

## 第三版额外：实际索引运行中关窗

新case `root/release03-index-close01`，`IndexClose.cs`经普通入口创建项目、选真实source目录，20001个独立路径、同一640×480合成JPEG内容（约304MiB），**不是20001不同照片或RAW**。按真实ScanButton，独立`observe_index.py`只读SQL观察 `扫描照片文件` task=Running后才允许root WM_CLOSE；499.5312ms正常exit0，没有按取消按钮。task终态持久Cancelled/CancelledByUser，无Pending/Preparing/Running/Scanning/Cancelling；MediaFiles0，取消在持久索引提交前，未发布半份索引。中央SQLite完整性/foreign key通过，所有20001源SHA逐一核对一致。2/2UI阶段、10/10核对PASS，见 [RELEASE03_INDEX_CLOSE01.json](RELEASE03_INDEX_CLOSE01.json)。

这是归片MediaIndex真实扫描关闭，未覆盖portable AssetLibrary异步导入/迁移、完成后吞吐、5000RAW、物理磁盘断电；不是把受控delegate当真实扫描。只读observer无写库，无强杀，后台helper有180s自退期限。`run-index-close.ps1`的原生观察helper Hidden启动，不影响用户桌面。未针对工具小图采用画质/功能降级改变产品，源就是隔离合成夹具。

## 第三版额外：看守运行时A→B→A切库

新case `root/release03-library-switch03`，同第三包，5/5普通UI阶段、14/14核对PASS，见 [RELEASE03_SWITCH03_VERIFIED.json](RELEASE03_SWITCH03_VERIFIED.json)。普通入口建SwitchA库→同项目watch接收一张稳定合成JPEG并1已入库→不停止看守，正常当前库菜单新建/切SwitchB→收片仍原1已入库、单张retry禁用→正常菜单打开SwitchA→重复刷新→正常关窗exit0。只读核库：A实际AssetItems1、B0；中央receipt1、Ready bridge1、Ready operation1；bridge保持A资产ID、source/Ahash一致；中央/A/B完整性通过，会话最终Stopped。未因切换当前库把历史已入库收片复制到B，也未生成第二资产。

边界：切库发生在A单张入库完成之后、watcher仍运行；不是入库事务中途切换，不是主动注入重复FileSystemWatcher通知、不含跨项目历史或真实RAW。已查看本机`release03-library-switch03/switch-B-no-second-import.png`，B后台全部素材0、核验原收片1已入库且retry禁用，界面完整。截图只留artifacts。

最初switch01因启动时异步库shell未出现、探针过早分支而BLOCKED；switch02前两阶段通过、建B时原生folder picker工具超时，见 [RELEASE03_SWITCH02_BLOCKED.json](RELEASE03_SWITCH02_BLOCKED.json)，保留BLOCKED不列为产品失败。自有PID/创建时刻/EXE摘要/非输入desktop核实后仅普通关闭owned dialog/window，cleanup normalClose=true、无kill。switch03第二库沿用产品自动给出的隔离父目录，经UI只读核路径，避免多余picker，完整新根通过。

第三版以上成功结果共7个独立场景（五组套件＋索引关闭＋切库），**33个UI阶段、97项核对通过**；额外工具受阻回执分别保留，不与正式通过混算。没有改src/tests，没有推送或提交截图。

## 发布阻断：真实复制取消残留半文件（第三版）

追加普通归片复制中关闭尝试 `release03-copy-close01/02` 均在真正复制前因驱动受阻：01错用步骤文案，02误选右侧筛选输入而非客户选片框，Parse按钮未启用。**普通复制中关窗UNVERIFIED**，不能沿用索引关闭通过。两自有进程均核PID/启动时间/EXE/desktop后只请求普通关闭，cleanup normalClose=true；未强杀。主代理另行负责普通UI补验，本目录不再改其驱动。

随后真实发布Core `77bfb35f…ad24e3` 连续两次服务故障复现，见 [COPY_SERVICE01_FAILURE.json](COPY_SERVICE01_FAILURE.json)、[COPY_SERVICE02_FAILURE.json](COPY_SERVICE02_FAILURE.json)、[COPY_CANCELLATION_AUDIT.json](COPY_CANCELLATION_AUDIT.json)。两份64MiB输入是有效合成JPEG头＋尾部padding的独立文件，不是真实照片容量/画质基准；源不变。

`FileOperationExecutor`目标文件已增长且长度未满时才发cancel；返回OperationCanceled却留下1半文件（01为2359296/67108864字节，02原值另记）。`RecoveryCoordinator.RetryFailedAsync`再试同一持久Cancelled item，返回true只说明恢复流程执行，**最终PartiallyCompleted、item Failed/DestinationNotWritable，半文件仍在且完整性失败**。数据库integrity=ok，两个源摘要一致。原输入未损坏，但取消输出不完整且妨碍重试，有错误交付/恢复受阻风险，已即时通知主代理修复，未自行改产品。

实际根因位置：`Core/Services/FileOperations/FileOperationExecutor.cs::ExecuteItemAsync` 在 `await CopyCreateNewAsync`之后才置`created=true`，CopyToAsync内部取消时catch的`if(created)`为false，未删自身已创建的partial。不能把简单“目标存在就删”当正确修复，CreateNew失败时既有用户文件不属此任务。此轮probe直接引用正式程序集，真实复制和真实取消，不是假executor；监测1ms目标长度，检测到增长才Cancel。重试前仅在隔离数据库把记录标记Interrupted以调用现有恢复入口，**不是进程崩溃重启**。计划两输入但只首项被尝试/落item，未访问第二项不在这次recovery通过要求内；不伪称整个批次已恢复。

复跑：`run-copy-service.ps1 -Root <全新隔离case> -ProductDir <实际发布平铺依赖目录> -SyntheticJpeg <独立合成JPEG>`。脚本新建`-tools`、独立TEMP/构建，失败保留RESULT；要求目录原有e_sqlite3.dll，不复制/修改正式包。原始首次临时build额外复制不存在runtimes路径报错，但正式包本已平铺native DLL，实际probe原生SQLite正常，不能误记产品缺库。`CopyServiceProbe.csproj`现独立可复跑，0警告0错误。新包修复须新根对照，旧FAIL不得覆盖。

### 第三版普通复制中关窗：已实际复现同一缺陷

此前普通UI未验证边界已由新case `root/release03-copy-close03`补齐，见 [RELEASE03_COPY_CLOSE03_FAILURE.json](RELEASE03_COPY_CLOSE03_FAILURE.json)。脚本先定位同已核主窗内ParseButton（允许disabled），再取其上方最近可见多行Edit，避免错误写入右侧筛选框；实际截图已目视为左侧客户编号输入，30条成功解析。真实JPG索引/匹配完成后缓存主窗HWND及线程desktop归属，在ThreadPool Invoke复制按钮，不经过Click的250ms休眠。

独立只读observer实证copy task=Running、OperationItem=Running、正式目标已增长2621440/8388608B才允许正常WM_CLOSE。323.43ms正常exit0，copy任务PartiallyCompleted/CancelledByUser；1已完成item与1Cancelled item。原30个源完整，中央SQLite完整性正常；输出保留1个完整8MiB，以及**1个正式JPG名半文件3932160B**，因此普通关闭数据安全为FAIL，不能因3UI动作执行完和进程exit0记作功能通过。该实测与64MiB服务连续两次取消故障互证。

输入每份含有效合成JPEG头与8MiB尾部padding，使用30项保持免费版现有限额，没有扩大产品许可或降低画质；它是放慢真实文件复制的隔离夹具，不是30张真实相机大图。原片、客户资料和已确认交付均未触碰。第三版旧半文件/DB/日志全部保留，不手动删半文件制造重试成功。

第四版观察器已准备同时识别同一隔离输出目录下“唯一正在增长的本次`.gj-*.tmp`”或第三版旧正式名；Task/Item Running和`0<size<expected`条件不变，不能用temp存在代替真实增长，也不跨目录枚举用户文件。第四包到达后须同driver新根复跑普通关闭及原64MiB服务probe，此节暂不代表修复通过。

第四版重启补齐工具另加`run-copy-close.ps1 -RetryAfterRestart`（尚未运行）：初次正常关闭后记录完整已发布JPG的相对路径/SHA/大小/LastWriteUtc/CreationUtc；只读observer保存原task、TaskSteps及item快照到本地private文件。新PID普通启动→工作台任务中心**只选“复制已匹配文件”卡片的“重试失败项”**→等待30个唯一正式JPG且全SHA正确/无tmp→正常关闭。禁用或不可见按钮为BLOCKED并保留UI/日志，不私写库/改状态完成恢复。

验证器`verify_copy_close.py --retry`在原关闭安全条件外，强核同task ID达到Completed且30条Completed item；TaskSteps.Name=`归片复制清单`、Sequence=`2147483647`、未改写原Checkpoint；PascalCase FileOperationPlan SchemaVersion1/TaskId/30 source/dest唯一、源大小/修改时间/大写hexSHA内容一致；前次已完成文件creation/lastwrite/hash均不变；所有30源完整。缺清单/少文件/重复文件不默认为通过。原始清单含本机路径仅保留artifacts，Git回执只计数与结果。准备编译0warn/0err、Python/PowerShell语法通过，不启动产品，不表示新包已验收。

## 第四版：半文件修复通过，普通重试入口仍阻断

第四版源码 `0b66dbb410fa6f7751cd007fea1a64e236a963a2`、EXE `98ea4d4efec370d0f3887f7cb945d448e991c3c55e3e35ab833036dec86e4587`，清单SHA `4adfec26b75e8b6abd883a70f4313b93d991cc04ecfd8fd604bbefc1546f57ce`。与第三版旧半文件缺陷独立新根，不覆盖对照。

`root/release04-copy-retry01`普通UI扫描30/匹配30，真实Task+Item Running且唯一同目录tmp已增长1310720/8388608B时关窗，320.991ms正常exit0；**0正式JPG/0残留tmp**，30源不变、DB完整性通过；Task=Cancelled/CancelledByUser，清单`归片复制清单`30项存在（序号2147483647）。原半文件安全问题不再复现。见 [RELEASE04_COPY_RETRY01_BLOCKED.json](RELEASE04_COPY_RETRY01_BLOCKED.json)。

但同隔离根新PID正常重启后工作台只显示扫描/匹配两项已完成任务，取消的复制任务未显示，**无法从该界面点击“重试失败项”，补齐30张未验收**。源码只读确认`TaskCenter.VisibleTasks`将全部终态限制Take(2)，加上历史加载插入顺序导致复制被隐藏；CanRetry状态本身允许取消，原错误纯取消信息未设置Retryable=false，不是因为输入损坏或授权限制。截图已目视。该产品入口缺口已报告主代理，不能私改DB调用recovery或清空任务使按钮出现。保留BLOCKED和原失败UI，后续仅核launch PID/启动时间/EXE/desktop身份普通关闭，cleanup normalClose=true、无kill；退出观察回执原false不覆盖。

服务独立`root/release04-copy-service01`按原64MiB两输入probe执行，实际文件增长时Cancel后0输出，再重试首个已落item→1完整输出SHA同源、final Completed、无重复，源不变，**PASS**，见 [RELEASE04_COPY_SERVICE01.json](RELEASE04_COPY_SERVICE01.json)。只证明首个曾执行item恢复；未访问第二输入不计整批恢复。Core SHA `a8e8f583…2fb3c3`与包一致；不是普通root/UI重试验收替代。

第四版既有五组套件已完整重新执行，独立`root/release04-intake-suite01`，[RELEASE04-INTAKE01-suite.json](RELEASE04-INTAKE01-suite.json)为**5/5场景、26/26UI阶段、73/73核对PASS**：repair21、normal15、watch13、immediate12、locked12。半写关窗2900.813ms；watch关窗3162.762ms；原生即时输入/关窗入队0.1404ms（非退出耗时）。另`release04-index-close01`真实扫描关窗458.8991ms，2UI/10PASS；`release04-library-switch01` A收片→watch运行中B→A，A1/B0，5UI/14PASS。七个安全场景合计33UI/97核对通过，但**不能覆盖上述普通复制重启重试BLOCKED**。每项摘要均匹配第四包，不混用第三包PASS。

已查看第四版`copy-retry01`失败工作台截图，确认复制任务未展示；`release04-library-switch01/switch-B-no-second-import.png`确认B0、原receipt已入库1且retry禁用，截图仅本地。所有成功流程正常exit0，受阻copy进程已核身份仅普通关闭并退出。未修改产品/tests、不提交任何本机绝对路径或原图。


### 复制恢复驱动的目标与可见性核对

`CopyClose.cs` 将重试搜索限定为普通工作台的“当前任务列表”，要求唯一“复制已匹配文件”文本、唯一启用的“重试失败项”、只读首次任务快照中唯一可恢复复制任务。WPF 卡片 Border 没有 ControlView 祖先，不能依赖该祖先名称定位；任一目标不唯一时停止。按钮除 `IsOffscreen=false` 外，完整边界还必须处于 ScrollViewer 可见区域内，必要时通过普通 ScrollItem/ScrollPattern 滚动，再截图并 Invoke。没有调用产品恢复方法或修改数据库状态。

保留原始默认关窗条件，追加可选 `run-copy-close.ps1 -RetryAfterRestart -MinCompletedBeforeClose 1`：只读观察器必须同时看到至少一项 Completed 对应的隔离正式文件已达到完整大小、另一复制项 Running 且临时文件实际增长，才请求正常关闭。最终以 `verify_copy_close.py --retry --min-initial-completed 1 --package <本次实际包清单>` 核对非空已完成文件的 hash、创建及修改时间保持不变，并验证原清单、同任务30项、原片身份与数据库完整性。新驱动验收还检查 `copy-retry-selection.json` 的唯一目标及完整可见区记录；历史回执不覆盖，不以临时源码副本充当正式包。


### 第五正式包：最终安全复验

源码 `70b59411ce74b2f0da855d9b1bb18d552c5c412f`，EXE `a7978bde27a23ea1c932331e1719e4b0e5a10e6e64b240471517f2a59c6d86eb`，Core `a97c64880f663f008e0bb33faf3eaf13fa7d405e398fd2231c419c2e437dcfac`。包清单 SHA256 `77997fcf8f617f8fa246aa2a10d7588f5811ead751184ef9655ac95b1ea35b26` 已复制到新的只读核对根 `root/release05-identity01/package.snapshot.json`，853 个实际解包文件的大小与 SHA 全匹配。均使用正式解包 EXE/DLL，没有自定义源码版本或沿用临时预演标签。

[安全汇总](RELEASE05-SAFETY-SUMMARY.json)：7 场景全部 PASS，33 UI 阶段、97 条只读数据检查。5场景 suite（repair / normal / watch / immediate / locked）73 条，加索引关闭10条、运行中切库14条。延迟写入后显式重新核对同一receipt并单次入库；未分配照片可补分镜且原始拍摄上下文保持；看守运行中正常关闭3942.3052ms，重启没有隐式入库；20,001 合成同内容JPEG路径扫描实际 Running 后关闭491.8111ms，数据库无活跃任务；A库接收后切B库，A=1、B=0、bridge保留A身份，重开A无重复。策划输入后1.8718ms排队关窗，早于450ms自动保存等待，重开正文相同；锁定文件时保存失败拒绝关窗、内容可继续编辑且旧文件字节不变，解除占用后保存/重试成功并正常重开。所有最终自有进程正常退出0，未强杀。

普通复制恢复两组均5 UI阶段 / 22检查 PASS：

| 回执 | 观察到的复制中增长 | 正常关闭 | 首次完整输出 | 重启结果 |
|---|---:|---:|---:|---|
| [默认](RELEASE05-COPY-RETRY01.json) | 6,029,312 / 8,388,608 字节临时文件 | 336.4603ms | 0 | 原任务30项Completed、30唯一完整SHA |
| [非空保留](RELEASE05-COPY-RETRY02.json) | 1,572,864 / 8,388,608 字节，另1张已完整 | 611.7456ms | 1 | 原已完成文件creation/lastWrite/hash均不变，原任务补齐30张 |

两组均在工作台首屏目视确认正确复制任务和启用的重试按钮，实际边界完整位于任务列表可见区内；原清单不变、30源/目标身份唯一、源大小/时间/hash保留、输出完整SHA一致，0重复、0临时残留。样本为30张独立有效640×480 JPEG头加8MiB尾padding；不是30真实摄影原片或RAW。

[64MiB service试验01](RELEASE05-COPY-SERVICE01.json) / [02](RELEASE05-COPY-SERVICE02.json) 均PASS。每组2个计划输入，真实文件增长后取消，0已发布输出；恢复**实际尝试且持久记录的1项**后完整SHA匹配、无重复，未访问第2项不算已恢复。这是正式Core服务试验，包含隔离DB设置Interrupted以调用恢复，不冒充崩溃或普通界面验收。

本次实际截图保留于artifacts，以下相对 `artifacts/gj-rc5/`（不将原始数据库、私有绝对路径和截图提交Git）：

- `root/release05-copy-retry01/copy-retry-task-before.png` / `copy-retry-task-completed.png`：首屏重试与完成100%。
- `root/release05-copy-retry02/copy-retry-task-before.png` / `copy-retry-task-completed.png`：部分完成1张与补齐30张。
- `root/release05-intake-suite01/normal/04-manual-assigned.png`：已入库并手动归属分镜，未分配0。
- `root/release05-intake-suite01/repair/repair-one-filed.png`：重新核对后单次入库。
- `root/release05-intake-suite01/watch/watch-reopened-pending.png`：看守关闭重启后保留待入库。
- `root/release05-intake-suite01/immediate/reopened-planning-content.png`：立即关闭后的重开正文。
- `root/release05-intake-suite01/locked/locked-close-retained.png` / `reopened-planning-content.png`：保存受阻保留编辑与重开正文。
- `root/release05-library-switch01/switch-B-no-second-import.png` / `switch-back-A.png`：B库空、原收片不重复导入及回A。

旧第三包半正式文件FAIL、第四包隐藏复制任务BLOCKED、临时副本预演和工具定位受阻原记录全部保留。第五包PASS只覆盖上述真实执行的合成JPEG/策划数据安全范围；不扩大到RAW、物理鼠标、真实相机、磁盘满、强制崩溃、网络断线或生产性能基准。关窗耗时为本机当次观察，部分场景同时运行，不当作优化前后性能对比。本代理未改产品和测试，未触碰真实用户数据。
