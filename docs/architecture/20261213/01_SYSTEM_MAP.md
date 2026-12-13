# 光镜业务与技术架构图

基线 `53bdddd1f531220d3b9b6f882f3393492fb2c7a4` 继承家用送选分支。`architecture/guangjing-core-20261213` 上九次产品修改止于 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`，对应 RC4。`ab16fd74`、`206f018b`、`2f2d506b` 分别是前四、六、七次修改后的阶段版本。[交付与回归结果](07_REFACTOR_RESULTS.md)区分了各批构建与实测。

## 1. 产品范围与系统边界

光镜正式本体是 Windows x64 WPF 应用，沿用 `.NET`、SQLite、JSON 工作文件和本地原片。`src/RAWSelectionAssistant/RAWSelectionAssistant.csproj` 目标 `net10.0-windows10.0.19041.0`，自包含、多文件发布，程序集名 `KitaoPhotoSelector`。当前 `global.json` 请求SDK10.0.302并允许 latestFeature；本机实际SDK10.0.401/运行时10.0.12，不能把SDK声明当作实际测量版本。

业务中心应为摄影项目，但当前不是“一个数据库管理全部能力”：主应用项目/档期/任务在主SQLite，素材库有自己的 `.ptlibrary` 数据库和文件，策划/分镜/暗室/选片有各自JSON，在线选片服务及手机档期服务也是独立进程和存储。现有 `IdentityBridgeRepository`、工作项目GUID与冻结回执承担跨域绑定，项目名称和同名照片不承担身份职责。

```mermaid
flowchart LR
  U[摄影师] --> Shell["WPF主壳<br/>MainWindow / MainViewModel"]
  Shell --> Work[工作台 / 项目 / 历史]
  Shell --> Cal[工作日历 / 人员 / 收支]
  Shell --> Plan[策划 / 分镜 / 项目副本]
  Shell --> Lib[素材库 / 灵感 / 自由画布]
  Shell --> Capture[联机拍摄 / 监控目录]
  Shell --> Studio["暗室 / RAW / 仿色<br/>灯箱 / 胶片 / 相框"]
  Shell --> Select[在线选片 / 客户交付]
  Shell --> Tools[归片 / 工具箱 / 发布导出]
  Work --> Project[(主库项目GUID)]
  Cal --> Project
  Plan --> Project
  Capture --> Project
  Capture -->|身份桥 / 可重试交接| Lib
  Plan -->|冻结拍摄上下文| Capture
  Lib -->|LibraryId / AssetId / SourceHash| Studio
  Studio -->|冻结源 / 变体 / 处理版本 / 中间文件回执| Select
  Select -->|确认修订绑定| Studio
  Studio --> Delivery[确认版本成片 / 导出回执]
  Select --> Api[独立客户选片API]
  Api --> Client[客户网页 / 手机客户端]
  Cal --> Schedule[独立手机档期服务]
  Tools --> Engine[任务中心 / 文件安全 / 审计]
  Lib --> Engine
  Capture --> Engine
  Eagle[独立Eagle插件 / 本地接口] -.-> Lib
  Extension[可选网页采集扩展 + NativeHost] -.-> Lib
```

图表示源码接线和数据边界，虚线表示外部可选集成，不能解读为本轮全部入口端到端通过。具体24项能力、入口、存储、恢复与完成度见 [功能矩阵](02_FEATURE_MATRIX.md)。HTML演示不在本任务范围，浏览器/UI预览/CDP未启用；客户HTTP接口通过不替代网页实际显示。

## 2. 源码分层与13个产品项目

[解决方案成员和构建来源](evidence/release-build.json)按 `dotnet sln RAWSelectionAssistant.sln list` 与 `git ls-files` 分开核对。主解决方案显式列 12 项，其中 8 项位于 src、4 个测试工程。Release 构建沿项目引用另带入浏览器采集协议和 DX12 两项。独立发布选片服务，另以隔离产物目录分别编译档期服务和原生消息桥，共 13 个 src 工程均有实际构建输出。两个额外服务组件未启动或注册，不属于本轮桌面加选片服务 ZIP 的默认内容。

基线Roslyn与Git扫描见 [inventory.json](evidence/audit/inventory.json)、[files.tsv](evidence/audit/files.tsv)、[扫描源码](evidence/audit/Program.cs)。`src` 有13个项目、958个Git跟踪文件，其中886个选定源码文件、121204物理行；784个C#、95个XAML及少量JS/CSS/HTML/C++。类/接口/record/方法计数分别1024/169/811/7153，属于语法声明计数，partial可能重复，不是运行时对象/真实类型数量。扫描没有发现项目引用环，不等于业务回调和数据流没有循环。RC3 2f2d扫描见 [rc3 inventory](evidence/audit/rc3/inventory.json)、[rc3逐文件](evidence/audit/rc3/files.tsv)、[rc3候选问题](evidence/audit/rc3/review.tsv)：13项目、959跟踪文件、887源码文件、121389物理行（785个C#、112011行），1025类/169接口/811 records/7158方法声明。[RC4 清单](evidence/audit/rc4/inventory.json)中仍有 13 个产品项目、959 个跟踪文件和 887 个选定源码文件，现为 121595 行，其中 C# 785 个文件、112217 行，1025 项 class、169 项 interface、811 项 record、7168 项方法声明。项目引用环为 0。

| 项目 | 职责 | 项目引用 |
| --- | --- | --- |
| `RAWSelectionAssistant` | WPF主壳、装配、ViewModel、WIC/桌面适配、模块工作区 | Core、Kernel、三个模块、DX12、SelectionApi.Contracts、BrowserCapture.Contracts |
| `RAWSelectionAssistant.Core` | 业务模型、Repository、文件/数据库安全、任务、图像及版本合同 | 无仓内项目引用；仍依赖NuGet/原生库 |
| `PixelTart.Kernel` | 模块清单、能力/路由/导航/任务/设置注册及生命周期 | 无 |
| `PixelTart.Modules.AssetLibrary` | 素材库UI、容器、自由画布等模块工作区 | Kernel、Core |
| `PixelTart.Modules.RawTool` | RAW工具模块注册与接线 | Kernel、Core |
| `PixelTart.Modules.OnlineSelection` | 在线选片模块注册与接线 | Kernel |
| `PixelTart.MatchV4.Dx12` | Windows DX12/ComputeSharp仿色后端 | Core |
| `PixelTart.SelectionApi.Contracts` | 选片API协议 | 无 |
| `PixelTart.SelectionApi.Server` | 客户选片服务实现 | SelectionApi.Contracts |
| `PixelTart.SelectionApi.Skeleton` | 协议/服务骨架，须区分于正式运行Server | SelectionApi.Contracts |
| `Guangjing.Schedule.Server` | 独立手机档期服务 | Core |
| `PixelTart.BrowserCapture.Contracts` | 网页采集消息与身份协议 | 无 |
| `Guangjing.BrowserCapture.NativeHost` | 扩展至桌面的原生消息桥 | BrowserCapture.Contracts |

```mermaid
flowchart TD
  App[RAWSelectionAssistant / WPF] --> Core[RAWSelectionAssistant.Core]
  App --> Kernel[PixelTart.Kernel]
  App --> Asset[Modules.AssetLibrary]
  App --> Raw[Modules.RawTool]
  App --> Online[Modules.OnlineSelection]
  App --> DX[MatchV4.Dx12]
  App --> SC[SelectionApi.Contracts]
  App --> BC[BrowserCapture.Contracts]
  Asset --> Kernel
  Asset --> Core
  Raw --> Kernel
  Raw --> Core
  Online --> Kernel
  DX --> Core
  Server[SelectionApi.Server] --> SC
  Skeleton[SelectionApi.Skeleton] --> SC
  Schedule[Schedule.Server] --> Core
  Native[BrowserCapture.NativeHost] --> BC
```

职责已分层，但大部分业务模块仍由同一个WPF项目和 `App.OnStartup` 接线。`PixelTartModuleRegistry` 实际注册素材库、RAW工具和在线选片三个模块，不能把工作日历、策划、联机、收支、暗室都称为已经独立插件化。模块发现为显式 `Register`，不是反射自动扫描所有ViewModel。

`tests` 7个项目中6个为测试工程，另一个为ProcessProbe支持程序；`docs`内的22个项目、`tools`内53个项目和历史验证驱动不计作13个产品项目。`src`也含条件编译验收驱动与诊断代码，文件所在src不能自动视为普通Release可达；历史版本、生成文件、第三方原生库、工具及原型应按清单分类，不删名称看似无用的代码。

## 3. 数据所有权与跨模块联动

| 权威数据域 | 当前读写入口 | 跨模块关系与恢复 |
| --- | --- | --- |
| 运行根 `R` 与设置 | `Core/Utilities/AppDataPaths.cs`、`SettingsService` | 普通运行通常 `%LocalAppData%/KitaoPhotoSelector`；显式隔离根、验收根和旧兼容根有独立规则；设置控制上次页面和库路径，不代表完整项目内容 |
| 主库 `R/Data/pixel-tart.db` | `PixelTartDatabase`、`SqliteProjectRepository`、档期/人员/收支/任务/联机Repository | 共享ProjectId/BookingId；WAL/事务/备份迁移，服务按需开连接；不能据此推断JSON与主库跨文件原子 |
| 用户素材库 `.ptlibrary` | `AssetLibraryContainerService`、`SqliteAssetLibraryRepository`、WorkspaceHost | LibraryId/AssetId/内容摘要；支持外置库与失联后恢复；联机交接通过身份桥，不以文件名推断同一素材 |
| 策划/分镜/联机上下文 | `PlanningProjectStore`、项目镜头执行与 `TetherCaptureContextStore` | `ProjectPlanning`、`ProjectShots`等JSON及冻结拍摄上下文；关联项目与档期，保留来源/副本区别 |
| 暗室会话/工作文件/变体 | `ColorStudioSessionStore`、Studio工作文件和版本目录、`ReferenceColorWorkspaceViewModel`各partial | 源摘要、版本ID、处理版本、DecodeKey；重开恢复配方，不写坏原片；客户确认绑定独立于主版本继续修改 |
| 本地选片工作区 | `JsonSelectionWorkspaceStore`、OnlineSelection各ViewModel | 本地相册GUID、资源ID、确认修订和准备回执；本轮修复跨await归属、持久化失败重试、一对一回执及回读索引 |
| 在线服务与手机档期 | 独立Server、协议与客户端 | 网络会失败，服务版本/认证/冲突由对应域负责；API成功不等于页面已显示，不能宣称统一云同步 |
| 缓存/预览 | 原片索引、缩略图、联机代理、暗室HQ/detail等服务 | 只可重建的派生物方可淘汰；工作文件、确认回执、原片、策划副本与客户确认成片不能当缓存删除 |

首轮合成工作台（ab16）已操作到项目、档期、策划分镜、监控目录收片与历史；当时未打开图库，联机照片可预览但交接报告 `LIBRARY_OFFLINE`。随后RC2（206f）开库测试在两次WPF截图中显示0项，而只读DB已有1项：这是已提交入库后页面未刷新，与首轮离线库是两个问题。第七次提交2f2d在交接完成后通知当前库，隐藏时合并失效、可见时后台刷新；`library-check` Core30项和WPF1项通过。RC3 解压版的同一素材库窗口、主库及库文件三方均核对为1项，见[运行记录](evidence/workbench/verified.json)。两张同名 RAW 的来源、变体及客户确认版本另见 [RC4 交付验证](evidence/rc4-DELIVERY.json)。完整身份映射与旧式RAW匹配 `NotFound` 归因见 [数据流](03_DATA_FLOW.md)。

## 4. 当前启动顺序与实际成本

`src/RAWSelectionAssistant/App.xaml.cs` 基线931行，`OnStartup`从62行起400行；RC3 2f2d因库刷新接线为940行/409行。RC4 共享收片身份仓库后为 942 行，OnStartup 从第 62 行起占 411 行。`Services/ApplicationCompositionRoot.cs` 174行，负责主库迁移与任务/文件/档期/联机基础服务，却没有统一异步释放接口。`MainViewModel.cs` 2987行，暗室工作区主文件1140行、联机参考编辑器主文件1362行，另有较多partial；按文件拆分本身不改变职责耦合。

```mermaid
sequenceDiagram
  participant A as App.OnStartup / UI
  participant C as CompositionRoot
  participant K as ModuleRegistry
  participant V as MainViewModel
  participant W as MainWindow
  A->>A: 校验隔离模式 / 兼容迁移 / 日志 / 单实例
  A->>A: 显示启动进度窗口
  A->>C: CreateAsync
  C->>C: 主库备份迁移 / JSON迁移
  C->>C: 任务引擎 / 文件安全 / 中断恢复 / 任务中心
  C-->>A: 基础服务图
  A->>K: Register → Initialize → Activate
  A->>A: 授权初始化 / 设置 / 主题 / 天气与桌面适配
  A->>V: 构建日历、联机、收支、选片、暗室、策划
  A->>V: InitializeAsync
  V->>V: 再读设置 / 索引 / 历史 / 预设 / 日历 / 联机
  A->>A: 恢复命令行项目与会话 / 初始化提醒
  A->>W: 创建、应用窗口位置、Show
  W-->>A: ContentRendered → 结束启动窗口
  A->>A: 启动采集桥与档期提醒调度器
```

具体观察：

- `ApplicationCompositionRoot.CreateAsync` 先迁移主库及旧JSON，再构建Audit/Notification/TaskEngine与文件操作器；重启时 `TaskRecoveryService.RecoverInterruptedAsync` 将意外活跃任务记为Interrupted，等待用户继续/重试/放弃，不自动宣称已完成。
- `App.OnStartup` 通过await等待很多前置能力，部分同步迁移、构造、元信息/设置处理仍发生在UI路径。`async void` 是WPF框架事件形式；不能仅凭它判定卡顿已修。首次窗口出现之前的串行依赖仍多。
- `App` 加载一次设置用于装配，`MainViewModel.InitializeAsync` 再次读取设置；存在可审查的重复读与快照一致性问题，但不能无证据删除旧兼容恢复路径。
- 启动阶段标号实际并非顺序：04/05之后才03 Settings，08/09之后才07 MainWindow。诊断能定位阶段，却不宜拿阶段号码当实际执行先后或耗时。
- `App.CreateModuleRegistry` 的素材库页面采用factory，读取 `_mainViewModel` 当前设置；这种延迟绑定是有意解决主壳尚未构建的关系，不宜简单提前实例化成多个库/多个服务。
- 正式启动的 `StartBrowserCaptureBridge` 是源码已有本地采集消息桥，不代表本轮自动打开了浏览器、网页或扩展；本轮没有使用浏览器做验收。

本机普通EXE基线/阶段候选“进程至首控件清单”分别3356.0/3687.2ms，只有各一轮，不是冷启动多轮分布；不能声称启动提速。阶段日志、程序二进制和资源观察可从 [基线资源](evidence/before01.resources.json)、[候选资源](evidence/after01.resources.json)、[候选普通运行测量](evidence/after01-MEASUREMENT.json) 核对。

## 5. 正常关闭已有协调，以及尚未收口的生命期

当前普通窗口已有可靠性改造，必须继承：`MainWindow.xaml.cs::OnClosing` 先让所有同步订阅者表态，再同步取消本次Close并通过Dispatcher排队异步关闭；`CoordinateCloseAsync` 按原目标/版本协调。不要将旧报告“全部在OnExit死等”当成当前全部行为。

```mermaid
stateDiagram-v2
  [*] --> Open
  Open --> Preparing: 用户关闭 / 同步订阅者未取消
  Preparing --> Open: 编辑器取消、保存失败或目标变更
  Preparing --> Releasing: 画布、策划、暗室保存成功且revision一致
  Releasing --> Closed: 联机、素材库、模块停止完成 / 最终Close
  Releasing --> Faulted: 清理失败或最终Close再次被取消
  Faulted --> [*]: 保留已保存文件、明确错误、人工重开
  Closed --> Exit: App.OnExit补充清理
  Exit --> [*]
```

普通关闭具体链路为：智能文件夹未存保护→档期编辑器关闭→画布准备快照→策划 `FlushAsync`→暗室 `FlushR53BeforeCloseAsync`→暂停画布→复核暗室revision及画布/页面/VM身份→联机 `DisposeAsync`→素材库Host/Page `DisposeAsync`→`App.PrepareNormalShutdownAsync` 异步关闭模块→捕获窗口位置→最终Close。准备失败可保持编辑；释放阶段失败标Faulted并提示工作区已停止，不能假装还能继续编辑。`_normalShutdown` 缓存同一次关闭任务，模块注册器按依赖逆序停止并记录失败。

仍需按实际调用核实的风险：

| 位置 | 源码事实与影响 | 本轮状态 |
| --- | --- | --- |
| `App.OnExit` 基线483–485，RC3 492–494，RC4 494–496 | 提醒Stop、保存设置、联机Dispose同步GetResult且同一个try；第一项失败会跳过后两项，错误日志统一“保存设置失败”也可能误导 | 风险已定位，普通关闭联机已提前异步释放；无本轮真实死锁复现，不能标“必死锁” |
| `App.OnExit` 基线501、531，RC3 510、540，RC4 512、542 | 提醒调度器Dispose和模块Shutdown仍同步等待，普通分支缺局部保护；异常/提前Shutdown可能没有走完整MainWindow协调 | 候选普通关闭实测退出0，只覆盖相应正常路径 |
| `ApplicationCompositionRoot` | 大量资源与服务由root创建并外露，但root没有统一Stop/Dispose；数据库、授权HTTP client、TaskEngine等所有权分散 | P1/P2生命期收口候选，尚未大规模改写 |
| `TaskEngine.CancelAsync/WaitForCompletionAsync` | Cancel只改状态与发取消，等待完成是另一个API；引擎缺应用级StopAccepting/CancelAll/Drain合同 | 后台任务关机需专项证据；不把“Cancel返回”当全部任务已停 |
| `PixelTartModuleRegistry.InitializeAsync/ActivateAllAsync` | 模块异常被记为Failed，主壳可继续；能力与模块存在不等于其依赖实际Active，部分失败需要更清晰传播 | 有生命周期诊断，未证明每个模块失败都完全隔离 |
| `MainViewModel.AttachPlanningPage`、App事件lambda | 事件与委托连接各模块，单例使用通常到进程结束；未来重复装配/换页需要一致解绑与拥有者 | 无证据不称当前重复订阅Bug，亦不凭名称删回调 |

`ConservativeTaskScheduler` 对无写标记任务最多两个并行读，对 `write-root/write-source` 规范化并排序加路径锁；这减少同域竞争，却不是全局图像优先级调度器，也不能用字符串键直接证明所有目录祖先/子目录冲突都被隔离。图像HeavyWork与缓存pin/retain为另一套资源规则，见 [图像管线](05_IMAGE_PIPELINE.md)。

ab16阶段普通候选快捷方式已实际从Windows Shell打开两次，复用同一应用/服务，窗口正常退出0；启动器主动结束其拥有的隔离服务退出1，不能称服务自然优雅退出。见 [快捷入口回执](evidence/shortcut.json)。该证据绑定阶段候选ab16。另已核对[RC3快捷入口](evidence/rc3-shortcut.json)，两次打开复用同进程，应用退出0，配套启动器结束自身隔离服务返回1。这个旧演示入口带 2 GiB 回归保护。本机体验请使用[光镜 1213 RC4 工作台](evidence/workbench-entry/README.md)，独立持久目录已验，未接入旧数据。

## 6. 装配模块化评估与建议实施边界

适合按业务模块抽取装配，但当前证据不支持引入第二个容器或一次重写。可保留显式构造与WPF、Core接口，将配置/拥有者/依赖由一处定义，每组提供初始化与逆序停止，避免同一Repository/解码器/事件桥被无意重复创建。

| 拟收口边界 | 复用现有服务 | 先满足的验证合同 |
| --- | --- | --- |
| 持久化与安全基础 | PixelTartDatabase、备份/迁移、文件规划/执行/校验、Audit/Notification | 迁移失败保原件、隔离副本升级/恢复、调用方能处理失败 |
| 任务与后台工作 | TaskEngine、RecoveryCoordinator、TaskCenter、保守scheduler | 禁止接新任务→取消/安全边界→等待在途→持久化终态→释放；崩溃重启恢复独立验证 |
| 项目/档期/策划/收支 | 项目Repository、Booking服务、PlanningStore、Finance | 同一ProjectId不重复建档；项目改名不丢链接；初始化快照一致 |
| 拍摄与素材库 | WatchFolderAdapter、Tether库/标注、IdentityBridge、WorkspaceHost | 文件稳定/复制/入库各状态独立；离线库可重试、冲突可见、关闭等待拥有者任务 |
| 暗室与交付 | 解码器、现有VM、版本存储、选片工作区、冻结回执 | 保留历史像素、源摘要与变体绑定；过期await不回写新目标；确认版独立重开导出 |
| 桌面适配与系统服务 | Dialog/Clipboard、Appearance、天气/定位/授权、可选采集桥 | HTTP client/事件/计时器所有权清楚；可选服务失败不毁项目和原片 |

优先顺序是先修可复现的锁泄漏、跨目标写入、持久化失败和回执校验问题，本轮已落地九项（选片四项、保存恢复两项、联机入库刷新、镜头切换与实拍计数各一项）；然后建立关闭任务拥有权与独立回归，再逐组搬装配代码。新抽象必须减少具体重复与不确定生命期，不以文件数、DI框架使用率或类名统一为成果。正常窗口已有关闭合同、源身份及冻结交付逻辑必须保留。

## 7. 工作区、分支与历史继承

本轮从家用报告 `53bdddd1` 建独立架构工作树和分支，保留原工作区及用户数据；已执行远端fetch核对。初始扫描记录51棵worktree，其中5棵有工作区修改，另有8项其他分支未推送记录；这些是本机盘点，不等于公司/家用两台实体电脑实时磁盘都已远程检查。原始worktree状态保留在本地证据根，含个人绝对路径，不整体上传。

| 来源 | 已核对提交与关系 | 解释 |
| --- | --- | --- |
| 家用送选交付 | 报告 `53bdddd1f531220d3b9b6f882f3393492fb2c7a4`，产品 `8b11c26f1c0bae29ecd91e27576366e4bf979d75` | 本轮基线；两者分别为报告/产品源码，不能混作同一发布二进制 |
| 公司RAW暗室 | `5f58a48bc8a0a573bdf7765ba7a49428f4098162` | 基线祖先，基线比其多8b11行并行与53bd报告两提交 |
| 公司Sony竖片、完整候选 | `83a67409e757fe27574ecc3a1ff1a36403cf836a`、`dd3d24526ec01eeac29e684db7bc2cecbe021a31` | 均为基线祖先；继承代码不等于把不同机器/输入验收拼成一条同源实测 |
| 策划现场笔记本旁支 | `7235e646f61a9027e1cd17b1c6693d020ba58811` | 与基线共同祖先 `baa1de690afb6215c6e25ca3d16880afab4caa1a`，基线/旁支独有83/43提交，未集成 |
| 本轮最终产品 | aafc277a → fd970a86 → a1a2702b → ab16fd74 → a7805501 → 206f018b → 2f2d506b → fa749e6e → 03f2d050 | 九次独立修改。保留策划分叉，未合并主线 |

```mermaid
flowchart LR
  B[baa1de69 共同祖先] --> C["公司整合<br/>dd3d2452 → 83a67409 → 5f58a48b"]
  C --> H["家用8b11c26f产品<br/>53bdddd1报告 / 本轮基线"]
  H --> A["architecture/guangjing-core-20261213<br/>阶段ab16 / RC2 206f"]
  A --> R3[RC3 2f2d506b 库页刷新]
  R3 --> F[fa749e6e 收片冻结当前分镜]
  F --> N[RC4 03f2d050 概览按已收照片计数]
  B --> P["策划协作 / 工作台 / 现场路线<br/>7235e646旁支"]
  P -.->|待独立冲突审查与集成| N
```

当前主线已有原生策划/画布/镜头上下文；四席共享、Web工作台与现场笔记本细节等旁支成果不是“没有做过”，也没有因为名称出现在报告就自动进入本体。直接用旁支树覆盖会丢当前暗室、Sony解码及客户确认等后来成果。详细文档权威、继承与分叉依据见 [产品文档和谱系索引](evidence/product-docs.md)与[初始盘点及产品推送回读](evidence/baseline-and-git.json)；附件中的分叉数量冻结在基线。交付前已重新 fetch、核对远端家用分支和本轮产品提交。

## 8. 收片、跨库与概览的装配边界

`App.xaml.cs` 在 273–277、360–362 行为联机交接和策划概览提供同一 `IdentityBridgeRepository`，按调用打开连接。镜头和拍摄状态仍由项目文件与会话保存。这里只共享仓库及关联标识，无第二份可写项目状态，也没有新增后台轮询器。监控线程在发现照片前先完成实际会话的项目准备，之后读取一次已发布的拍摄快照。窗口调度只负责交给 UI 的工作。概览只查本项目的 Ready 关系，读取出错或不明确时显示待核对。

[普通窗口实测](evidence/shot-workbench/README.md)中两张图各归入对应镜头，主库两条档期关联和图库两项与之匹配，概览显示 2 张。原四条来源关系均保留。另一个[未指定镜头的工作台场次](evidence/workbench/RC4.json)没有推断首个镜头。后续应测关闭时尚在保存的镜头切换和大库查询取消。

## 9. 审计覆盖和实证边界

正式源码全量语法清单、项目引用和问题候选已形成；这不是对每条业务分支、每个像素算子和所有相机都完成动态覆盖。工作台、普通RAW、同名照片、冻结确认版本、持久化失败/切换与回读专项已有证据；真实浏览器绘制、全设备兼容、所有后台任务同时运行时退出、所有模块长时间压力及旁支团队协作合并仍有缺口。

RC3 2f2d新增接线为 `TetherLibraryHandoffService.cs:124/136::HandoffAsync` 完成claim后报告LibraryChanges → `App.xaml.cs:277`（RC4 行号） 启动UI上下文的Progress → `AssetLibraryWorkspaceHost.cs:102/124::NotifyLibraryChanged/RefreshPendingChangesAsync`。非当前库、已释放页和切库后的旧通知不刷新；通知失败不改变已提交导入结果。

后续应将 [功能矩阵](02_FEATURE_MATRIX.md)、[数据流](03_DATA_FLOW.md)、[代码审计](04_CODE_AUDIT.md)、[性能](06_PERFORMANCE.md)、[实际修改](07_REFACTOR_RESULTS.md) 和 [路线图](08_ROADMAP.md) 一起阅读。单个项目“构建成功”不替代业务、视觉、数据和失败恢复验收；本轮候选可体验不代表已经满足稳定发行条件。
