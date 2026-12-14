# RC6 全仓测试与逐行对照

本报告以普通Windows x64 Release的六个工程全量TRX为口径；不以独立补验替换全量失败，不删除断言、缩减强度或合并多轮最好成绩。RC5依据 `70b59411ce74b2f0da855d9b1bb18d552c5c412f` 的4081行；首包绑定 `c74f684e`、第二包 `da9c74eb`、第三包 `d682de87`、第四包 `117c79ce`、第五包 `ab0c8983`、第六包 `a26b2d37`。最终第七包绑定 `6d133e2822490decfa6683c59e8288187ea2ae15`，六工程全量：**4134项，3947通过、96失败、91未运行**。第五、六包及更早结果全部保留，最终仍非全仓通过，专项不替代全量。

## 最终第七包：尺寸回填离开UI线程后的全量

| 工程 | 总计 | 通过 | 失败 | 未运行 |
|---|---:|---:|---:|---:|
| 六工程合计 |4134|3947|96|91|
| Core |1941|1901|16|24|
| WPF |2067|1921|80|66|
| DPI |91|91|0|0|
| Document |1|1|0|0|
| ModularHarness |14|14|0|0|
| NativeAcceptance |20|19|0|1|

[第七汇总](evidence/tests/final07/summary.json)、[全部4134行](evidence/tests/final07/candidate.tsv)、[RC5逐行](evidence/tests/final07/vs-rc5.tsv)、[第六逐行](evidence/tests/final07/vs-sixth.tsv)、[失败及未运行](evidence/tests/final07/candidate-failures.tsv)和[源绑定/原证据保护复核](evidence/tests/final07/verification.json)保留独立文件。RC5原4081行缺项0，新增53行全通过；旧118失败中23转通过、95仍失败，旧3872通过中3871保持、1文件占用转失败，91未运行保持。相对第六原4129行缺项0，3942通过、96失败、91未运行全部保持；新增5个尺寸回填并发/代次/关闭用例全通过，无第六原通过转失败。

五个新增方法为 `BackfillReportsEachMissingSourceOnceAndDoesNotInventDimensions`、`BackfillRunsOffDispatcherAndCannotResetNewPagesOrSelection`、`CloseWaitsForBackfillAndRejectsLateRefresh`、`CompletedDimensionScanRefreshesAnUnchangedFirstPageOnce`、`ObsoleteDimensionScanCannotReplaceANewFilter`。这些通过是指定回归条件通过，不替代5000项目真实入口交互或任意坏文件/设备的吞吐承诺。

本轮按约定等待并行构建结束超过60秒，复核精确HEAD与src/tests clean后，以全新tests07普通Release构建/发现并无过滤完整执行六工程，未发生第六轮的瞬时源码状态门禁中断。21个candidate组件实际SHA-256、六个run.json同源/空filter、六份完整TRX计数和WPF隔离前提均通过核对；DPI在独立新106图清单完成后执行91项并退出0。没有重编覆盖候选组件，没有重复失败项冲抵全量，也未运行supplements。前六轮candidate.tsv指纹保存于verification，不改写旧结果。

最终96失败的类别保持第六：Core12源码合同、4重解析点创建权限；WPF23行为/像素/UI、18宿主Application隔离、17缺专用输出根、17缺授权输入、2源码合同、1产品文案、1Scene空引用、1文件占用。分类不等于根因已证实，运行前提不足不计产品通过；[第五场景维护提示](evidence/tests/final05/MAINTAINER_SCENARIOS.md)仍适用于相同的WPF失败集合。最终物理DPI/实际扫描显示和未授权样本均无扩大验收结论。

### 临时图片占用的独立复验

第七包全仓中唯一从 RC5 通过变为失败的是 [PhotographerTrialPageTests](evidence/tests/final07/new-failures.tsv)。在上述全仓和独占交互结束后，重新检查原 21 个 Release 组件的 SHA-256，原断言及原二进制不变。每次新建进程、独立数据根和临时目录。三次用时 2.92、2.94、2.87 秒，[3 次均通过](evidence/tests/recheck-seventh.json)。第五包同项和复杂蒙版已在[另外六次进程中通过](evidence/tests/recheck-fifth.json)。独立运行尚未复现占用，未定位持有句柄，不能排除产品清理时序或宿主共享状态。全仓仍按 96 个失败计算。此诊断无新增产品或断言修改，不回填全仓原始结果。

```powershell
& docs/architecture/rc6/evidence/tests/recheck-fifth.ps1 -Suite $tests -Output $newDirectory -PhotographerOnly
```

脚本沿用早期文件名。`$tests` 为第七包完整测试输出根，`$newDirectory` 必须为新的隔离输出目录。

## 第六包：图库解码并发修复后的全量

| 工程 | 总计 | 通过 | 失败 | 未运行 |
|---|---:|---:|---:|---:|
| 六工程合计 |4129|3942|96|91|
| Core |1941|1901|16|24|
| WPF |2062|1916|80|66|
| DPI |91|91|0|0|
| Document |1|1|0|0|
| ModularHarness |14|14|0|0|
| NativeAcceptance |20|19|0|1|

[第六汇总](evidence/tests/final06/summary.json)、[全部4129行](evidence/tests/final06/candidate.tsv)、[RC5逐行](evidence/tests/final06/vs-rc5.tsv)、[第五逐行](evidence/tests/final06/vs-fifth.tsv)、[失败/未运行](evidence/tests/final06/candidate-failures.tsv)和[源绑定/原证据保护复核](evidence/tests/final06/verification.json)分开保存。RC5全部4081行缺项0，新增48行全通过；RC5旧失败23项转通过、95仍失败，旧通过3871保持、1转失败（`PhotographerTrialPageTests.NamesModesPreviewsAndHistoryUseActualProductState` 文件占用）。相对第五：3938原通过全部保持、3新增WPF缓存/并发用例全通过，复杂蒙版固定预算从失败转通过；97旧失败剩96，91未运行保持，无第五已通过项新增失败。

WPF仍23行为/像素/UI、18宿主Application隔离、17缺专用输出根、17缺授权输入、2源码合同、1产品文案、1空引用、1文件占用；Core仍12源码合同、4重解析点创建权限。类别保持原定义，不把环境前提不足当产品通过。第五的[维护场景说明](evidence/tests/final05/MAINTAINER_SCENARIOS.md)对这些WPF旧失败仍有参考价值，不覆盖第六原TRX。

执行有一次受阻：六工程构建/发现完成并冻结candidate后，Document 1/1通过，下一工程启动前源码状态门禁报告dirty并停止；立即复核工作树src/tests clean，具体瞬时原因未查明，不认定为产品故障或擅自归为临时编译文件。经明确续跑决定，重核21个candidate组件SHA-256全部一致，保留原Document/TRX，直接复用原runner函数和同一构建，无过滤、无重编地补齐剩余五工程。`resume.json`记录这一过程，六份run.json均绑定同一源码，WPF隔离回执和全部TRX计数核对通过。没有重试失败用例来覆盖原成绩，未执行supplements。

第六验证在源码冻结时开始，结束后主线已准备下一修复；本报告依据已有candidate、六工程回执、组件实hash和DPI清单核验，不依赖之后可变的工作树推断旧二进制来源。前五轮candidate.tsv指纹保留于verification；第五及RC5原始结果未覆盖。DPI图像由另一独立执行器新生成，本执行器只跑六工程中的原DPI合同测试，不宣称物理跨屏验收。

## 历史记录，第五包及前四轮

| 版本/工程 | 总计 | 通过 | 失败 | 未运行 |
|---|---:|---:|---:|---:|
| RC5最终六工程 |4081|3872|118|91|
| RC6首包六工程 |4106|3912|103|91|
| RC6第二包六工程 |4113|3920|102|91|
| **RC6第五包六工程** |**4126**|**3938**|**97**|**91**|
| 第五包Core |1941|1900|17|24|
| 第五包WPF |2059|1913|80|66|
| 第五包DPI |91|91|0|0|
| RC6第四包六工程 |4115|3929|95|91|
| 第四包Core |1934|1894|16|24|
| 第四包WPF |2055|1910|79|66|
| 第四包DPI |91|91|0|0|
| RC6第三包六工程 |4114|3926|97|91|
| 第三包Core |1934|1893|17|24|
| 第三包WPF |2054|1908|80|66|
| 第三包DPI |91|91|0|0|
| 第二包Core |1933|1892|17|24|
| 第二包WPF |2054|1903|85|66|
| 第二包DPI |91|91|0|0|
| 首包Core |1930|1888|18|24|
| 首包WPF |2050|1899|85|66|
| 首包DPI |91|91|0|0|
| 首包Document |1|1|0|0|
| 首包ModularHarness |14|14|0|0|
| 首包NativeAcceptance |20|19|0|1|

第五包与 RC5 对照。RC5全部4081行均匹配，**缺项0**；新增45行全部通过。旧118失败中23转通过、95仍失败；旧3872通过中3870保持、**2项转失败**（复杂蒙版预算、临时文件清理占用）；91未运行保持。相对第四包新增11行全通过、2项旧通过转失败，无原有条目缺失；前四包全部对照仍逐出现次数保存，不能宣称没有回退。

第五包 [汇总](evidence/tests/final05/summary.json)、[4126全部行](evidence/tests/final05/candidate.tsv)、[RC5逐行](evidence/tests/final05/vs-rc5.tsv)、[第四包逐行](evidence/tests/final05/vs-fourth.tsv)、[第三包](evidence/tests/final05/vs-third.tsv)、[第二包](evidence/tests/final05/vs-second.tsv)、[首包](evidence/tests/final05/vs-first.tsv)、[新失败](evidence/tests/final05/new-failures.tsv) 及 [来源/旧证据保护复核](evidence/tests/final05/verification.json) 独立保存。21个candidate二进制实hash、WPF隔离回执、各run空filter/同源、TRX完整计数和前四包candidate.tsv指纹均核对。

第四包历史：RC5全部4081行均匹配，缺项0；新增34行全部通过。旧118失败中23转通过、95仍失败；旧3872通过全部保持，无原通过转失败；91未运行保持。相对第三包：新增长标题1项通过，Stage取消恢复与复杂蒙版预算2项失败转通过，无新失败。相对第二包：新增2项通过、7项失败恢复；相对首包：新增9项通过、8项失败恢复；每轮原有条目均缺项0。

第四包 [汇总](evidence/tests/final04/summary.json)、[4115全部行](evidence/tests/final04/candidate.tsv)、[RC5逐行](evidence/tests/final04/vs-rc5.tsv)、[第三包逐行](evidence/tests/final04/vs-third.tsv)、[第二包逐行](evidence/tests/final04/vs-second.tsv)、[首包逐行](evidence/tests/final04/vs-first.tsv)、[失败及跳过](evidence/tests/final04/candidate-failures.tsv) 与 [来源/旧证据保护复核](evidence/tests/final04/verification.json) 独立保存。21个candidate二进制哈希全量复核一致，前三包candidate.tsv指纹未变。

第三包历史：RC5全部4081行均匹配，缺项0；新增33行全部通过。旧118失败中22转通过、96仍失败；旧3872通过中仅1项复杂蒙版首帧预算转失败、3871保持通过；91未运行保持。相对第二包：新增1项元数据复用回归通过、5项WPF回退恢复、无新失败。相对首包：新增8通过、6项失败恢复，其余原已通过均保持。

第三包 [汇总](evidence/tests/final03/summary.json)、[4114全部行](evidence/tests/final03/candidate.tsv)、[RC5逐行](evidence/tests/final03/vs-rc5.tsv)、[第二包逐行](evidence/tests/final03/vs-second.tsv)、[首包逐行](evidence/tests/final03/vs-first.tsv)、[失败及跳过](evidence/tests/final03/candidate-failures.tsv) 保留完整计数和原始证据摘要。

第二包历史：RC5全部4081行均找到对应出现次数，**缺项0**；新增32行全部通过。旧118失败中22转通过、96仍失败；旧3872通过中6转失败、3866保持通过；91未运行保持。相对首包新增7通过，P3性能1项失败转通过，无首包已通过项目转失败。第二包 [汇总](evidence/tests/final02/summary.json)、[4113全部行](evidence/tests/final02/candidate.tsv)、[RC5逐行对照](evidence/tests/final02/vs-rc5.tsv)、[首包逐行对照](evidence/tests/final02/vs-first.tsv)、[失败及跳过](evidence/tests/final02/candidate-failures.tsv) 供核对。

首包：RC5全部4081行均找到对应出现次数，缺项0。新增25行全部通过；旧118失败中22转通过、96仍失败；旧3872通过中7转失败、3865保持通过；91未运行均仍未运行。存在同名/脱敏后相同数据行时按多集匹配，不能丢掉重复项或按输出先后猜身份。[首包汇总](evidence/tests/first01/summary.json) · [全部4106行](evidence/tests/first01/candidate.tsv) · [逐行RC5对照](evidence/tests/first01/vs-rc5.tsv) · [失败及跳过](evidence/tests/first01/candidate-failures.tsv)

首包7个旧通过转失败：

- Core：P3一万项性能门槛、复杂蒙版连续输入固定首帧1000ms预算。第二包Core P3性能已通过，复杂蒙版仍失败。
- WPF：`CanvasToolbarTests` 的两个临时状态/保存导出用例；`ReferenceWorkspaceWideRatioTests` 的节点工具导航和宽窗几何两项；`RuntimeCorrectionWpfTests.CompactInspectionNeverCoversTargetAndCollapseReclaimsSpace`。

这些失败保留，未未经复验即归因环境。第二包当时失败的6个旧通过项目以 [第二包新增失败清单](evidence/tests/final02/new-failures.tsv) 为准。Canvas工具两项为期望Select、实际ColorSample/Hand；隐藏参考与收起上下文栏未给照片增宽；节点列表替换栈后 `row.IsSelected=false`。这是实际UI状态/布局断言，未自动归因环境。

## 失败分类与实际边界

第五包23项WPF行为/像素/UI断言按摄影师场景、跨进程前提及RC5历史归属的只读维护说明见[剩余失败场景提示](evidence/tests/final05/MAINTAINER_SCENARIOS.md)。它不改变全量结果，也不把未满足前提或历史已有失败自动归为环境。

**第五包97项**：Core17为12源码/安装文案合同、4重解析点权限、1复杂蒙版预算断言；WPF80为23行为/像素/UI断言、18同AppDomain重复Application、17缺专用隔离输出根、17缺授权输入/家用清单、2源码合同、1产品文案、1 Scene空引用、1文件占用。合计39断言类、56前提/宿主、1空引用、1文件占用。类别是证据分组，未把运行前提不足当产品通过，也未把文件占用自动归因外部软件。

**第四包95项**：Core16为12源码/安装文案合同、4重解析点创建权限；WPF79为23行为/像素/UI断言、18同AppDomain重复Application、17缺专用隔离输出根、17缺授权输入/家用清单、2源码合同、1产品文案、1空引用。合计38项断言类、56项前提/宿主、1空引用，未把缺前提当作产品PASS。Scene原断言未改，本轮仍失败；第三包97项分类及下文取证保持历史，不替换为第四包95。

第二包Core17项：12源码结构/安装器文案合同，4创建重解析点权限不足，1复杂蒙版连续首帧预算；首包另1项P3性能在第二包通过。源码断言未自动作废；是否历史失效仍需核对现行产品规范。权限不足不是重解析安全逻辑已通过。

前两包WPF均85项，第三包80项：23行为/像素/UI断言、18同AppDomain重复创建Application、17缺专用隔离输出根、17缺授权输入/家用清单、2空引用、2源码合同、1产品文案。分类只描述实际错误证据，不能把其中所有断言都称为测试环境问题。两处空引用为 `R54DevelopedStageTests.StageSelectionAndRecipeWindowRetireOnVariantSwitch`、`R53HomeSceneWorkspaceTests.SceneMaskSnapshotLockUndoVariantReopenAndThumbnails`，本轮全量仍失败。

对第三包97项再次只读核对：**39项断言类**（24行为/状态/像素/UI、14源码合同、1产品文案）；**56项明确运行前提/宿主错误**（17缺授权输入清单、17缺显式隔离输出根、18同AppDomain创建多个Application、4创建重解析点权限不足）；另 **2项NullReference**。合计97，未把91项未运行混入。没有独立列出的文件丢失/对象释放类别，但不能由分类为0推断产品绝无此类问题。34项输入/输出前提缺失并不证明产品通过；18项宿主错误也需改隔离后重测，不能简单扣除后宣称绿色。

两项空引用原TRX均只给异步测试 `MoveNext()`，**没有测试源码行号或产品调用帧**，不能写成产品某行已确认崩溃。Scene测试的源码在普通Release关闭 `WHOLE_APP_DIAGNOSTIC` 场景曝光setter后直接解引用 `SceneExposure!.Mask`，有强证据属于测试配置与门禁不匹配；其后蒙版/保存断言仍需在正确条件下保留并验证。Stage测试的私有 `developedSummary` 字段当前仍存在，不能草率称反射字段已退役；可疑点为切换/重拍取消后无前置断言的 `graph.Stage!.VariantId`，尚未确定具体语句。二者RC5→RC6均Failed→Failed，相关测试、场景门禁和摘要产品文件在这两个源码提交间无差异，仅能证明历史已有，**不等于已证明测试整体失效或可删除**。[栈、源码位置与修复建议](evidence/tests/final03/null-reference-audit.md)。本次没有启动UI、改产品或重跑测试，FAIL计数不变。

**后续独立带行号取证已执行，更新上述未定位结论，原FAIL保留。** 第三包普通Release刻意不生成PDB；新专用目录只复制测试与STA helper，加换行/Console状态，不更改任何原断言，直接引用tests03现有产品组件，测试副本单独生成portable PDB。每方法单进程、独立非输入桌面、专用运行根及合成输入；没有用户库、浏览器或桌面输入，也未重编产品/完整solution。此为诊断副本直接调用，不冒充MSTest全量复跑。[脱敏原始日志与绑定](evidence/tests/final03/nre-repro/results.json)。

- **Scene实际NRE**位于副本41行（原压缩17行）的`SceneExposure!.Mask`。当时ActiveTarget/RawDefinition均存在、RawLocalEditing=true、CanEditSceneExposure=false、SceneExposure不存在，证实Release诊断门禁与测试期望不匹配。前置RAW创建已成功，不是缺样本。保留完整诊断功能断言，同时另测普通Release禁止修改的契约；不得为提高分数直接开放研究功能。
- **Stage实际NRE**位于取消重拍后读取`graph.Stage!.VariantId`（首副本164行，追加状态标记后167行；原压缩22行）。切回显影版本后Stage存在且Locked=true，摘要/反射及非法版本断言此前均已通过。两次独立运行都在取消后Stage=null、Locked=false、Loading=false；第二次进一步确认重拍前及取消前previewVisible=false、beforeDraft不存在。源码隐藏页直接跳过预览，`CancelLightPrintTask(true)`又只在有beforeDraft时清reshoot，导致无快照的隐藏页取消没有恢复锁定。这是可复现的隐藏命令状态机边界；**尚非真实菜单/用户鼠标复现**，不能认作全部可见页都失败。建议取消重拍的标志恢复与像素快照恢复分开，在正确目标身份下恢复锁定；可见页和隐藏命令分别保留覆盖。

Scene原调用复现1次、Stage原调用2次均FAIL。首次启动器未捕获子进程输出，退出1记录保留且不作归因，后续使用同隔离桌面的显式stdout文件捕获；没有省略为成功。产品3组件哈希保持、src/tests工作区无变更。诊断不改变第三包 **3926/97/91**，建议尚未实施。

蒙版/节点/恢复新增回归和原失败转通过需要按实际逐行列表核验，不能从功能名推定全产品完成。首包明确转通过的既有用例包括局部蒙版强度/锁/变体重开导出、RAW局部TIFF16、节点缩略图与工具匹配，以及原17个DPI证据失败。第三包新增33项均通过，包括元数据缓存对同长度来源替换的失效与显式SHA核验，不把新增通过抵消历史失败。

## DPI不是物理显示验收

首包DPI91项通过，其中既有 `AutomatedDpiEvidenceTests` 核对当前106张产物清单与100/125/150/200四档各8状态，metadata明确 `automated-logical-simulation`、`physicalDpiManuallyTested=false`。175%另有受控离屏生产控件8状态补充，不能把这写成实体显示器125%/175%鼠标操作。其余不少DPI用例是XAML固定逻辑尺寸/数学断言。

原始全量Runner等待当轮visual manifest再跑DPI；第二、第三包DPI均有各自独立TRX与run.json，各91项全部通过，未把首包结果填入新轮。图像/元数据的源绑定与离屏目视见发行/DPI证据，本文只消费现有结果，不启动UI或生成截图。

## 统计脚本与隐私

[仅统计脚本](evidence/tests/summarize.py)读取每轮 `candidate.json` 和每个 `run.json`，核对源SHA、无过滤的普通Release、TRX总数/执行数/通过数/失败数以及无进行中结果；数据来自Result节点，NotExecuted不能用total-executed猜测。缺工程在预检查仅标不完整，正式输出拒绝缺项。脚本不运行测试、不打开窗口、不给外部服务发送数据。

数据行名先采用RC5同一脱敏规则，路径、URL、凭据文本隐藏；长名含摘要且保留每个出现次数。输出仅测试身份/结果/有限分类，不上传TRX原错误、机器路径、图像或认证内容。所有TRX SHA、运行时长、构建DLL SHA及相对来源记录在summary，可在本机原证据核对。

```powershell
python -B docs/architecture/rc6/evidence/tests/summarize.py --root $tests03 --previous $tests02 --first $tests01 --output $freshReport
```

## 第五包新增覆盖与两项回退

第五包发布安全新增7条数据行全PASS，覆盖最终hash后文件变更、不完整归属标记、ADS不可用时仅实时句柄发布及旧撤销记录解析；第五包代理生命周期新增4方法全PASS，保留原有旧代次拒绝用例。新11项不抵消历史失败。Stage隐藏重拍取消和长节点标题在本轮仍PASS，Scene原断言不改、仍FAIL，未开放研究门禁。

`ContinuousComplexMaskWorkerPublishesBeforePenStops`固定1秒首帧预算从第四包PASS转回FAIL；没有改算法或阈值。此前轮次FAIL/PASS、第五包全量FAIL均保留；独占3次补验由08发行报告单独说明，不替换此表。

`PhotographerTrialPageTests.NamesModesPreviewsAndHistoryUseActualProductState`从第四包PASS转FAIL。真实TRX为`IOException`：清理合成`a.png`时文件仍被占用，栈是`FileSystem.RemoveDirectoryRecursive → Directory.Delete → 测试异步方法`；源码21行`finally Directory.Delete(root,true)`，前有using vm、切到b及解除DataContext，但未显式等待所有图像工作退栈。不能确定持有进程/handle、不能断言所有此前像素断言已通过（finally异常也可能掩盖原异常），需独立句柄/生命周期取证，禁止加延时或吞异常冒称修复。本轮未改该测试/产品以消除此失败。[新失败原条目](evidence/tests/final05/new-failures.tsv)。

第五包DPI独立91/91 PASS，本轮106图manifest明确源`ab0c8983`、100/125/150/200各8张SHA核对；175%独立补充由DPI/发行报告单列，不是实体DPI交互。前四包产物指纹保持，未用旧图/旧TRX补第五包。GPU与混合集第五包另独立验收，不加到4126总数。

[第五轮统计包装器](evidence/tests/summarize-fifth.py)只读调用既有parse/compare，多集规则不变，增加对前四包的正确标签；未改旧输出：

```powershell
python -B docs/architecture/rc6/evidence/tests/summarize-fifth.py --repo $repo --root $tests05 --first $tests01 --second $tests02 --third $tests03 --fourth $tests04 --expected-source ab0c8983d8c87851010f5ab9c61cf5d01846a5da --output $freshReport
```

## 第四包修复、全量恢复与剩余事项（历史保留）

第四包只修改 `ReferenceColorWorkspaceViewModel.LightPrint.cs` 与 `StudioNodeGraphView.cs` 两个产品文件及对应两份WPF测试。取消重拍时将reshoot状态恢复与是否有预览快照分开；旧Stage用例保留原始切换/摘要退休/非法版本断言，并增强隐藏页、像素/配方不变与重复取消验证。第四包**正式全量同轮**该项恢复PASS，前三包FAIL和独立带行号取证均保留。新增`LongNodeNamesKeepBlendAndStrengthOnTheirOwnRows`同轮PASS，循环100/125/150/175/200五档文本布局约束；未以此替代全部页面实体DPI验收。

Core原20笔/2万点复杂蒙版首帧预算本轮在全量恢复PASS，算法和阈值未改；前轮FAIL仍保留，不把运行条件波动归因为本次WPF改动。Scene原测试仍因普通Release研究门禁后读取空状态而FAIL，未开放门禁、删除断言或加入新skip；后续应区分正式门禁断言与诊断功能专项。

第四包DPI有独立TRX/run.json且91/91通过；读取的本轮106张manifest源码明确为`117c79ce`，其中100/125/150/200各8张全部哈希核对。175%另8状态离屏补充由发行报告单列，均不是实体显示器/鼠标验收。四项过滤WPF专项的PASS只作旁证，**不混入4115全量成绩**。第四包没有用前三包的TRX或图片填充当前成绩。

[第四轮只读统计包装器](evidence/tests/summarize-fourth.py)复用原解析器/多集匹配，新增正确的四轮对比标签，不变更原前三轮统计脚本或输出。命令中所有root指各轮原始证据，output必须是不存在的新目录：

```powershell
python -B docs/architecture/rc6/evidence/tests/summarize-fourth.py --repo $repo --root $tests04 --first $tests01 --second $tests02 --third $tests03 --expected-source 117c79ce34c0bf00c3658062fb7b71abf80da38b --output $freshReport
```

## 第三包修复与当时未解决的事项（历史保留）

先前独立复验仍失败的5项WPF回退，第三包在**正式全量同轮**全部恢复通过：`CanvasToolbarTests` 两项工具取消/卸载复位、`ReferenceWorkspaceWideRatioTests` 两项照片宽度回收与节点选择保持、`RuntimeCorrectionWpfTests.CompactInspectionNeverCoversTargetAndCollapseReclaimsSpace`。没有删断言、放宽比较或拿专项覆盖全量；前两轮FAIL保留，可逐行核对。

第三包当时仍有2处历史空引用：`R54DevelopedStageTests.StageSelectionAndRecipeWindowRetireOnVariantSwitch` 与 `R53HomeSceneWorkspaceTests.SceneMaskSnapshotLockUndoVariantReopenAndThumbnails`。测试中35处潜在可空解引用的明确断言治理不等于这2处运行期空引用已修好；该轮全量FAIL照实保留。第三包Core唯一原PASS转FAIL为原20笔/2万点蒙版连续首帧<1000ms；第四包恢复情况以上节为准。

第三包 `check-core` 同最终已编译Release、独立数据根复验该蒙版及P3万项性能，2/2通过，[结果单列](evidence/tests/final03/supplements.tsv)。仍不冲抵最终全量中的蒙版FAIL；不能据独立通过证明混合负载下都满足预算。第三包未把第二包的7项独立WPF失败混入第三包成绩；最终5恢复由第三次全量直接证明。

## 前两包独立复验（保留历史）

`tests02/check-core/run.trx` 使用第二包已构建的同一Release，独立数据根仅复验P3一万项性能与原20笔/2万点蒙版连续输入两项，2/2通过。复杂蒙版在全量的固定1000ms首帧预算仍FAIL，独立PASS表明结果受运行条件影响，不能证明并发负载下已达门槛，也未扩大阈值。原TRX含哈希及脱敏结果见 [补验](evidence/tests/final02/supplements.tsv)。这条来源由执行方声明 `--no-build` 同一build路径，TRX本身不能独立证明Git来源，记录了该证据限制。

第二包另外对上述5项WPF回退和2处历史空引用逐项独立进程/隔离数据根复验，**7/7仍失败**，断言与全量相同；不能归因为全量共享Application。证据带每项run.json源SHA、过滤器、TRX哈希，并与2项Core独立通过一起列在补验表中，总补验9项=2通过/7失败。这不改变第二包全仓3920/102/91；第三包5项恢复情况见上，2处空引用仍失败。第二包当时的工具状态、照片宽度、节点选择和两处空引用失败均保留，不把当时原因推断改写成已证事实。

本次runner显式 `-SkipSupplements`，没有运行RC5那种整套逐类独立WPF第二成绩；不拿本任务早期专项测试拼成一次全仓通过。91未运行包括53个明确夹具门禁及38个其他未执行，缺硬件/显式输入/外部条件仍保留。构建警告由08发行报告单独统计。
