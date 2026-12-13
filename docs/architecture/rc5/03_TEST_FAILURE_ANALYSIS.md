# RC5 测试失败治理

当前状态：**PARTIAL**。五轮均完整执行六工程常规全量、完整隔离WPF、原52项与R53补验。最终已验产品和测试 `70b59411ce74b2f0da855d9b1bb18d552c5c412f`；仍有真实失败与未运行项，不能宣称全仓通过。首轮环境错误另记FAIL，所有原成绩保留。

## 第五轮最终结果（final05）

构建回执 `2026-12-13T20:07:06.1490623Z`。普通Windows x64 Release，无诊断功能常量，新大磁盘目录。首次启动在任何测试执行前发现另一个构建短暂生成的WPF临时csproj，dirty门禁正常拒绝；未放宽检查，原空根保留为pre-run-guard。待主树构建全部结束、src/tests clean后，复核本轮程序集SHA并用Run继续。此后完整/专项结束前受测产品与测试保持冻结。

|工程|PASS|FAIL|NotExecuted|
|---|---:|---:|---:|
|DocumentPrototype|1|0|0|
|ModularHarness|14|0|0|
|NativeAcceptance|19|0|1|
|DPI|74|17|0|
|Core|1869|16|24|
|WPF 常规完整|1895|85|66|
|六工程合计|3872|118|91|

4081条，对第四轮只新增7项TaskCenter回归且全部PASS，3865原PASS/118原FAIL/91原未运行全部保持，无新增退步。对RC4是54新增全PASS、49旧FAIL→PASS、117旧FAIL保持、1旧PASS→FAIL（splitter），原用例0缺失。[summary.json](evidence/tests/final05/summary.json)、[vs-final04.tsv](evidence/tests/final05/vs-final04.tsv)、[vs-rc4.tsv](evidence/tests/final05/vs-rc4.tsv)。

隔离完整WPF **1913 PASS /67 FAIL /66 NotExecuted =2046**，与常规WPF多重集合精确一致0漏0多。19普通FAIL→隔离PASS、1普通PASS→隔离FAIL仍为Photographer的a.png清理占用；splitter两套全量仍FAIL。二者新testhost独立原条件2/2 PASS，全量原FAIL不改。67个隔离FAIL与第四版完全同身份/结果，未因新增重试入口修复而增加。

`TaskCenterRecoveryOrderTests` **7/7** 在普通全量、治理main及独立新testhost均PASS，验证终态历史排序、最新取消项重试入口、运行任务排序与操作可达性等原断言。[task-center-independent.tsv](evidence/tests/final05/task-center-independent.tsv)。P0 `FilePublicationSafetyTests`6项、`MatchedCopyRecoveryTests`10项在Core全量和独立专项都PASS；[p0-independent.tsv](evidence/tests/final05/p0-independent.tsv)。独立WPF专项共9PASS（TaskCenter7+splitter+Photographer），不把重复运行加入全仓去重总数。

原52项52/52 PASS、R53原标准2/2 PASS、company完整App5/5 PASS。收藏/已用标记前两阶段通过、第三重开导出失败，HTTP六阶段缺服务/前置确认未通过，DPI17真实产物缺失仍FAIL，91门禁未运行仍非通过。全部逐条清单：[candidate-failures.tsv](evidence/tests/final05/candidate-failures.tsv)、[governed-wpf.tsv](evidence/tests/final05/governed-wpf.tsv)、[supplements.tsv](evidence/tests/final05/supplements.tsv)。

40份 [environment.json](evidence/tests/final05/environment.json) 继续证明普通/main/私人输入组CMS absent，合成CMS配置专用根，人工门禁false、无endpoint、无natural衍生输出目录。没有OS文件追踪，不把配置回执当文件系统审计。所有输入和画质条件、时间阈值及资源门禁未放宽。

普通WPF658.7秒，治理main616.0秒；仅测试套件耗时，不作产品加速结论。R53调度首帧188.1259ms、复杂20k点蒙版349.3328ms，均maxConcurrency1、最终99，仍用原1000ms预算；[r53-original-standard.json](evidence/tests/final05/r53-original-standard.json)。

## 第四轮结果（final04）

构建回执 `2026-12-13T19:34:43.4263025Z`。普通Windows x64 Release，全量和专项结束前src/tests保持clean；新输出根，不覆盖前三轮。[summary.json](evidence/tests/final04/summary.json)、[vs-final03.tsv](evidence/tests/final04/vs-final03.tsv) 包含程序集/原TRX SHA和逐项结果。

|工程|PASS|FAIL|NotExecuted|
|---|---:|---:|---:|
|DocumentPrototype|1|0|0|
|ModularHarness|14|0|0|
|NativeAcceptance|19|0|1|
|DPI|74|17|0|
|Core|1869|16|24|
|WPF 常规完整|1888|85|66|
|六工程合计|3865|118|91|

4074条，对第三轮16新增全PASS，3849原PASS保持、118原FAIL保持、91原未运行保持；无新增退步。对RC4是47新增全PASS、49旧FAIL→PASS、117旧FAIL保持、1旧PASS→FAIL（splitter），0漏项。

隔离完整WPF **1906 PASS /67 FAIL /66 NotExecuted =2039**，与第三轮同成绩，与本轮常规WPF多重集合精确一致0漏0多；19常规FAIL→隔离PASS、1常规PASS→隔离FAIL仍为Photographer清理文件锁。原52项52/52 PASS、company5/5 PASS、R53 2/2 PASS。收藏/已用导出及HTTP链仍失败；所有逐条记录保留。[candidate-failures.tsv](evidence/tests/final04/candidate-failures.tsv)、[governed-wpf.tsv](evidence/tests/final04/governed-wpf.tsv)。

新增P0两类在Core完整运行及独立新testhost均 **FilePublicationSafetyTests 6/6 PASS、MatchedCopyRecoveryTests 10/10 PASS**，包括提交文件后取消/撤销日志、取消未提交文件、半文件恢复和重试相关原断言。专项 [p0-independent.tsv](evidence/tests/final04/p0-independent.tsv)。splitter与Photographer独立原条件2/2 PASS，但不覆盖全量FAIL。

40份child环境回执保持CMS边界；普通/main/私人输入组absent，合成CMS配置专用根，人工门禁false、无endpoint、无natural衍生目录。普通WPF671.3秒，治理main624.23秒，R53调度188.7495ms/复杂20k点蒙版362.3786ms，均并发1、最终99，仍保留1000ms原预算。[environment.json](evidence/tests/final04/environment.json)、[r53-original-standard.json](evidence/tests/final04/r53-original-standard.json)。这些结果不能关闭后来实际UI发现的终态任务排序/重试入口问题，故第五轮另验。

## 第三轮结果（final03，保留历史）

构建回执 `2026-12-13T18:11:42.3550105Z`。普通Windows x64 Release，无诊断功能常量；产品/测试在全部完整运行及独立诊断结束前保持clean。详细证据见 [final03/summary.json](evidence/tests/final03/summary.json)、[vs-final02.tsv](evidence/tests/final03/vs-final02.tsv)。

|工程|PASS|FAIL|NotExecuted|
|---|---:|---:|---:|
|DocumentPrototype|1|0|0|
|ModularHarness|14|0|0|
|NativeAcceptance|19|0|1|
|DPI|74|17|0|
|Core|1853|16|24|
|WPF 常规完整|1888|85|66|
|六工程合计|3849|118|91|

4058条：与RC4相比31新增全部PASS、49旧FAIL→PASS、117旧FAIL仍FAIL、1旧PASS→FAIL（splitter），91未运行保持，原用例0缺失。与第二轮相比2新增（Core历史读取及WPF面板Escape回归）全部PASS，Photographer普通FAIL→PASS，其他原结果相同。

隔离完整WPF **1906 PASS /67 FAIL /66 NotExecuted =2039**，与常规WPF测试多重集合精确一致，0漏/0多；19普通FAIL→隔离PASS、1普通PASS→隔离FAIL（Photographer清理a.png占用）。后者在前两轮也有共享宿主波动；splitter两套全量仍FAIL。二者末轮新testhost原条件独立2/2 PASS，不改全量原结果、不放宽1秒拖动标准。不能宣称对应资源/交互风险已根治。

原52项 **52/52 PASS**、R53原标准 **2/2 PASS**、company完整App **5/5 PASS**。收藏前两阶段和已用标记前两阶段通过，第三重开导出失败；HTTP六阶段缺服务/前置确认未通过，均保留。完整失败清单：[candidate-failures.tsv](evidence/tests/final03/candidate-failures.tsv)、[governed-wpf.tsv](evidence/tests/final03/governed-wpf.tsv)、[supplements.tsv](evidence/tests/final03/supplements.tsv)。没有合并两套成绩宣称全仓通过。

40份 [environment.json](evidence/tests/final03/environment.json) 证明child配置：普通/main/私人输入组CMS absent，其余合成CMS配置专用根；人工门禁false、无选片endpoint，两私人输入项缺root处FAIL、0Skip，构建输出无natural衍生目录。未做OS文件访问追踪，不把配置回执冒称系统级审计。

常规WPF703.66秒、治理main644.4秒；受测试顺序/宿主状态和系统负载影响，不当作产品速度。R53调度首帧185.5887ms、20k点复杂蒙版198.7512ms，均maxConcurrency1、最终99；[r53-original-standard.json](evidence/tests/final03/r53-original-standard.json)。原像素精度、输入规模、1000ms首帧阈值及画质条件均保留。

## 第二轮结果（final02，保留历史）

构建回执 `2026-12-13T17:33:53.3235724Z`。全程冻结产品/测试，普通 Release，无研究常量。所有原用例0缺失，29新增测试全PASS。详细回执与逐项表见 [final02/summary.json](evidence/tests/final02/summary.json)、[vs-final01.tsv](evidence/tests/final02/vs-final01.tsv)。

|工程|PASS|FAIL|NotExecuted|
|---|---:|---:|---:|
|DocumentPrototype|1|0|0|
|ModularHarness|14|0|0|
|NativeAcceptance|19|0|1|
|DPI|74|17|0|
|Core|1852|16|24|
|WPF 常规完整|1886|86|66|
|六工程合计|3846|119|91|

第二套隔离完整WPF **1906 PASS /66 FAIL /66 NotExecuted =2038**。与普通全量用例多重集合完全相等，0漏/0多；20普通FAIL→隔离PASS、0普通PASS→隔离FAIL。原52项再次52/52 PASS，company完整App5/5 PASS；收藏/已用标记第三导出阶段及HTTP链仍未通过。常规WPF678.65秒，治理main639.32秒；不以其计时宣称产品性能变化。

与首轮相比：4条新增Core回归全PASS；新面板字体token及Escape切片两项FAIL→PASS；5项CMS因真实移除输出根由PASS变显式缺root FAIL（其合成部分在治理完整组给根复验，私人输入两项保持FAIL）；Photographer清理文件锁FAIL。其他原结果保持。与RC4相比49旧FAIL→PASS、117旧FAIL仍FAIL、2旧PASS→FAIL（splitter和Photographer），29新增全PASS。

splitter与Photographer在末轮完整环境中仍失败，独立新testhost原条件2/2 PASS，详见 [supplements.tsv](evidence/tests/final02/supplements.tsv)。这支持存在共享宿主/资源时序影响，不能据此认定已解决产品文件锁或拖动问题；全量原FAIL不改。

环境修正已生效：[environment.json](evidence/tests/final02/environment.json) 40份子进程回执中，普通/main/两私人输入组CMS变量均absent；其余合成CMS组有专用根。所有人工验收开关false、无选片endpoint；两个硬编码私人输入方法在get_Output缺root处FAIL，0Skip，构建输出无natural衍生目录。不声称做了OS文件访问追踪。执行器child在启动dotnet前拒绝空CMS根。

R53原标准独立2/2 PASS：调度首帧194.1618ms、复杂20k点蒙版187.3933ms，最大并发均1，最终99，见 [r53-original-standard.json](evidence/tests/final02/r53-original-standard.json)。首/末数值均只作受控采样器观测，不外推物理操作体验。

## 正式首轮结果（final01）

构建回执原始时间 `2026-12-13T16:54:51.5462942Z`；最后测试观察时间 `2026-12-14T01:23:36.8708785+08:00`。普通 Windows x64 Release，无诊断功能常量；产品与测试源码全程clean。所有构建/临时/运行输出均在独立大磁盘 artifacts 根。实际程序集SHA、原TRX SHA及逐条结果见 [final01/summary.json](evidence/tests/final01/summary.json)。

|工程|PASS|FAIL|NotExecuted|
|---|---:|---:|---:|
|DocumentPrototype|1|0|0|
|ModularHarness|14|0|0|
|NativeAcceptance|19|0|1|
|DPI|74|17|0|
|Core|1848|16|24|
|WPF 常规完整|1890|82|66|
|六工程合计|3846|115|91|

4052条与RC4逐条对账：25新增全部PASS、54旧FAIL→PASS、112旧FAIL仍FAIL、3旧PASS→FAIL、91原未运行保持；原用例0缺失。常规WPF耗672.67秒，治理main耗620.63秒，不把测试套件耗时当产品操作速度。

第二套完整隔离WPF：**1903 PASS /69 FAIL /66 NotExecuted =2038**，与常规WPF用例多重集合完全相等，0漏项/0多项。普通与隔离各自保留，不能用独立PASS抹除普通FAIL。原52项历史全量FAIL/独立PASS本轮再次 **52/52 PASS**，见 [priority52.tsv](evidence/tests/final01/priority52.tsv)。company完整App5/5 PASS；收藏前两阶段和已用标记前两阶段通过，二者第三阶段原生重开/导出失败；HTTP六阶段缺服务/前置确认未通过。

完整清单：[candidate-failures.tsv](evidence/tests/final01/candidate-failures.tsv)、[vs-rc4.tsv](evidence/tests/final01/vs-rc4.tsv)、[governed-wpf.tsv](evidence/tests/final01/governed-wpf.tsv)、[supplements.tsv](evidence/tests/final01/supplements.tsv)。TSV用QUOTE_ALL和LF，空值真实保留；原257分类所有列值经解析比较不变。

### 新失败和复验

- `StudioDesignSystemContractTests.FormalViewTypography_UsesNamedTokens`：新增 `CaptureReviewView.xaml` 有20/12/16/12四处数字字号，未使用命名字体token，实际UI治理缺口。
- `InputRoutingHitTestSmokeTests.EscapeAndAutomationContracts_AreShellOwnedAndStable`：测试从第一个 `if (e.Key == Key.Escape)` 截到Ctrl+B，新增CaptureReview短分支使切片包含后续F11/全屏切换命令；实际主Escape块仍调用关闭协调器。属于源码切片假设失效，不能据此认定Escape执行了业务命令。
- `EmbeddedAssetLibraryWpfTests.RealSplitterDragKeepsSideWidthBindingsAndCollapseRestoresTheDraggedWidths`：两套完整宿主均在原1秒拖动/绑定断言失败，独立新testhost原条件PASS，保留环境/生命周期待查，未放宽时间。
- 治理套另有 `PhotographerTrialPageTests.NamesModesPreviewsAndHistoryUseActualProductState` 清理a.png文件占用失败，独立新testhost原条件PASS。文件锁有实际异常证据，仍未证明产品泄漏根因。

### 首轮环境错误及修正

本机PowerShell7.7调用 `[Environment]::SetEnvironmentVariable(name,$null)` 实际得到空字符串；.NET返回非null，子进程也保留空key。CMS测试用 `?? throw`，因此普通全量一条硬编码Canon衍生照片测试越过缺root检查并PASS，产物落本轮大磁盘 `build/bin/.../natural`。**这违背了本轮不读取该私人输入的边界，是执行器错误；不能宣称该轮安全隔离通过。** 未上传、未提交照片或派生像素，未改原件。原始结果与本错误完整保留。

执行器已改为 `Remove-Item -LiteralPath Env:...` 真正删除，并断言CMS变量必须null；.NET及Python子进程均验证key不存在。随后4项独立诊断运行：splitter与Photographer两项PASS，两私人输入项都在get_Output缺root处FAIL，0Skip，未到文件读取。此修正不改变首轮普通成绩，末版必须完整重跑。

R53固定原标准独立2/2 PASS：调度器首帧184.5609ms、复杂20k点蒙版首帧193.0812ms，最大并发均1，最终输入99；见 [r53-original-standard.json](evidence/tests/final01/r53-original-standard.json)。这些是真实采样器测试，未证明物理鼠标响应或产品性能改进。

## RC4 逐项核对

RC4 产品源码 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`，六工程 4027 条：3770 PASS、166 FAIL、91 NotExecuted。原始全量结果保持不变。

逐条表：[rc4-classification.tsv](evidence/tests/rc4-classification.tsv)。每行保留 project/class/method/TRX 显示名、原结果、baseline 与 RC3 结果、源码位置、分类依据、RC4 独立补验。输入四份要求的 TSV 的 SHA-256 见 [rc4-classification-summary.json](evidence/tests/rc4-classification-summary.json)。同名数据行按多重集合比较，不靠名称去重。

|组|数量（FAIL）|证据与处理|
|---|---:|---|
|A 产品行为待定位|15|保留断言失败；不凭异常名称认定产品缺陷|
|B 历史合同已失效|6|档期3条、画布关闭1条和品牌词2条已证失效|
|B/G 源码或布局合同待判|14|不自动改预期字符串，仍需设计和运行树证据|
|C 测试生命周期污染|18|同一 AppDomain 重建 WPF Application；完整 App 每阶段新进程|
|D 文件锁与并发|0 已证|不把源码中 ObjectDisposedException 字样误报成运行时异常；继续检查实际句柄/连接池|
|E 环境依赖|80|76 缺隔离输出根、4 Windows 重解析点权限不足|
|F 缺样本或产物|26|17 缺真实 DPI 产物、9 缺明确输入清单/硬件配置|
|G UI入口或布局|6|固定按钮数量、尺寸、绑定与实际树不符，保留失败|
|H 时间波动|1|复杂蒙版固定1000ms首帧预算；独立原标准复验见下|

91 条 NotExecuted 单列，不算通过。RC4 52 条 WPF 全量 FAIL 在独立补验 PASS，不能全部叫“污染”：其中多数原运行缺专用根；原 FAIL 与独立 PASS 并存。

## 已实施的测试修复

1. `5901e3b0`：`BookingCalendarSafetyClosureTests` 不再用未初始化 MainWindow 加反射调用空 `Window_Closing`；在正式资源和 STA 上创建真实窗口，执行 `Close()`，等待 `PendingClose`。保留取消、替换拒绝、三次确认、输入保留、附件字节/mtime不变、零业务写入，并验证拒绝关闭后仍可继续编辑。Core 合同验证实际 `OnClosing → CoordinateCloseAsync` 及拒绝放弃发生在禁用编辑器之前。WPF 3/3、Core 3/3 PASS。
2. `0fec3eb3`：`RuntimeCorrectionWpfTests.ClosingOwnerWithSavedCanvasDefersCloseAndCoalescesRequests` 不再反射绑定已删除的 `AssetLibraryPage.CanvasOwnerClosing`；通过真实 MainWindow 托管保存画布，验证退出原 Closing 栈、重复请求共享同一任务、无 Dispatcher 异常、实际 Closed 和最终状态。专项 1/1 PASS。
3. `d54bd0f8`：两份诊断合同中的三处精确标题仅更新品牌词为“光镜”，诊断后缀、执行文件身份、编译门禁和其余检查全部保留。依据 `Branding.ProductName`、MainWindow 和物理诊断实际标题，相关两类 16/16 PASS；历史清单/截图没有重新标记。
4. `db5ee824`：八份 DPI 测试由程序集祖先扫描改为复用已有 `TestResources.Root`，使大磁盘独立构建不会失去源码定位；项目沿用其他测试工程的资源根文件生成约定。完整 91 条仍74 PASS /17 FAIL，与 RC4 逐行多重集合完全相等；17项真实产物缺失仍保留，不生成假截图。
5. NativeAcceptance 同样复用显式源码根；唯一包隔离合同可接收绝对 `KITAO_TEST_PRODUCT_OUTPUT`，检查实际普通 WPF Release 输出，不再依赖旧 `src/bin`。原有遍历产品项目、目录真实存在、无测试工具文件、实际 deps 不含测试宿主等检查保留。专项19 PASS /1原门禁跳过；runner传入本次构建唯一产品输出。未开启会操作前台的真实启动门禁。

上述修改未改变产品代码、未删除断言、未扩大时间或画质容忍值。专项回执见 `evidence/tests/*-special.json`；原 TRX 位于独立 artifacts 测试根，不含用户照片。

## 性能用例与隔离

Core 工程 `[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]`，WPF 工程 `[assembly: DoNotParallelize]`。串行 WPF 仍会共享 Application/Dispatcher/静态状态，不等于跨阶段进程隔离。`RuntimeCorrectionWpfTests` 的常驻 STA/Application 不应被完整 `App.Shutdown()` 用例终止。

R53 原标准保持：20笔/20000点、512×342实际蒙版采样、20ms连续100次输入、首帧 <1000ms、最终99、最大并发1。RC5 `r53-original01` 两条 2/2 PASS；复杂蒙版首帧 348.4025ms，输入期间63帧、总65帧、最大并发1。它是编译后真实采样器测量，不能冒称真实鼠标/UI响应或产品性能改进。RC4 全量超时仍保留，未用补验覆盖。

## 已追到源码的正式功能边界

- `TetherReferenceModeViewModel.LocalMask.cs:6`：普通 Release 的 `LocalCompositeEditingAvailable=false`，`AddMaskStroke`、图层透明度和混合模式直接拒绝。`R53CompletionTests.MaskOpacityUndoLockVariantIsolationSaveReopenAndRealExport` 的 LocalMask为空，`R53DocumentColorTests.NewBlendModePreviewMaskSaveReopenLosslessOutputAgrees` 的 CompositeVersion仍0，`R53RawLocalWorkspaceTests.RawSharedStackMaskUndoCopySaveReopenAndTiffExportStayRaw` 的 Screen仍Normal，与此门禁相符。它们不能通过放宽断言或设置诊断常量解决。
- `ReferenceColorWorkspaceViewModel.RasterGeometry.cs:6`：`EnsureGeometryEditingAsync()` 普通 Release 返回false，对应 HomeScene 裁剪用例入口失败。
- `ReferenceColorWorkspaceViewModel.ColorManagement.cs:16`：`CreateManagedColorVariantAsync()` 主体仅 `WHOLE_APP_DIAGNOSTIC` 编译，普通 Release 不创建颜色变体，对应 DocumentColor 的 ColorState/ActiveTarget 断言失败。是否正式开放需遵守现有色彩科学门禁；本轮测试治理不改变其默认状态。
- `RuntimeCorrectionWpfTests` 的旧画布关闭入口已删除，已用根窗口的真实公开关闭入口替换并通过，属于已证测试失效，不是产品修复。

这些事实说明部分失败来自“研究/诊断能力测试当作普通成品能力运行”的边界不清，尚未证明其像素能力已获正式开放批准。保留 FAIL，并在功能矩阵区分正式与研究能力。

## 六工程 Release 运行协议

[run-release.ps1](evidence/tests/run-release.ps1) 要求确切已提交源码，产品/测试 dirty 即拒绝；构建和运行位于新隔离根，输出、TEMP、运行数据均在空间充足磁盘，显式 `KITAO_TEST_RESOURCE_ROOT`。清除继承的 KITAO/PIXELTART 测试环境，保留原门禁，不引入照片授权。

先完成六工程独立完整运行，再额外运行已要求输出根的场景。跨进程重开按生成→重开顺序；完整 App 每方法新 testhost。WPF 通过既有 `desktop.py` 在非输入桌面运行，不打开浏览器、不切换前台。每个失败保留独立 TRX/退出码/耗时；一个工程失败不会跳过其他工程。HTTP验收缺实际服务或客户确认时如实失败/未验证，不伪造结果。

另保留第二套完整 WPF 成绩：普通用例一个宿主，全部特殊类完整分组，跨进程阶段各自新 testhost；收藏、已用角标、HTTP链分别有新运行数据根。汇总器必须证明与普通全量用例多重集合完全相等（含重复数据行、无漏项/多项），否则不能把它叫完整全量。两套成绩并列，不替代原始失败。

资源边界：`R53CmsClosureTests` 两方法 `NaturalDerivativeJpegAndExportTimingRetainsIndependentSamples` / `ActualManagedUserExportCommandTotalsAndEncodedToolGamutBoundaries` 硬编码一个已存在的私人 Canon 衍生照片。当前许可为上一轮两份 Sony RAW 和可分发素材，不自动扩展至该照片。普通全量不提供 CMS 根；隔离套把这两项在未提供 CMS 根的新进程实际运行，保留其原显式资料不足 FAIL，其他 CMS 用例获得专用根。没有跳过或删除这两项，也没有替换照片制造通过。52 条历史独立通过用例均有自有合成夹具，不依赖该私人输入。

[summarize.py](evidence/tests/summarize.py) 检查六工程必需结果、计数完整性、未知 outcome、RC4用例缺失与新增，按多重集合生成逐条对照。原 FAIL 与补验 PASS 不合并成通过。

## 官方依据

- [WPF线程模型](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/advanced/threading-model)：Dispatcher线程亲和，阻塞等待不能当作安全退出。
- [WPF Application](https://learn.microsoft.com/en-us/dotnet/api/system.windows.application?view=windowsdesktop-10.0)：每 AppDomain 唯一 Application。
- [MSTest 生命周期](https://learn.microsoft.com/en-us/dotnet/core/testing/unit-testing-mstest-writing-tests-lifecycle)：测试清理并不自动重建进程全局状态。
- [选择测试](https://learn.microsoft.com/en-us/dotnet/core/testing/selective-unit-tests)、[dotnet test](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-test)：过滤和独立运行是定位手段，不能替代完整发现与逐项对账。

五份官方页面已实际下载，状态和 SHA-256 保留于隔离测试根 `research/sources.json`。未复用第三方实现代码。

## 尚未关闭

五轮完整回归已完成；剩余旧UI合同判定、共享宿主分隔栏/文件锁时序、HTTP服务与原生文件对话框完整链路、真实照片/DPI产物/硬件不足项仍未关闭。52项复验通过不代表所有缺口关闭；任何缺项均保持 FAIL/PARTIAL/UNVERIFIED，不宣称全仓通过。
