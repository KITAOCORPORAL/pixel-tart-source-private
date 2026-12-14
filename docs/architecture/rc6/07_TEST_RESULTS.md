# RC6 全仓测试与逐行对照

本报告以普通 Windows x64 Release 的六个工程全量TRX为口径；不以独立补验替换全量失败，不删除断言、缩减强度或合并多轮最好成绩。RC5依据 `70b59411ce74b2f0da855d9b1bb18d552c5c412f` 的4081行；首包由 `candidate.json` 绑定 `c74f684ea7e12d37907f2731048045b07917e66d`，第二包绑定 `da9c74eb6ed371115d75d21ec159b025efc4a034`。第二包六工程全量已完成：**4113项，3920通过、102失败、91未运行**。失败少于RC5，但全仓仍未通过。独立复验与专项结果只作并列说明。

## 最终第二包与首包

| 版本/工程 | 总计 | 通过 | 失败 | 未运行 |
|---|---:|---:|---:|---:|
| RC5最终六工程 |4081|3872|118|91|
| RC6首包六工程 |4106|3912|103|91|
| **RC6第二包六工程** |**4113**|**3920**|**102**|**91**|
| 第二包Core |1933|1892|17|24|
| 第二包WPF |2054|1903|85|66|
| 第二包DPI |91|91|0|0|
| 首包Core |1930|1888|18|24|
| 首包WPF |2050|1899|85|66|
| 首包DPI |91|91|0|0|
| 首包Document |1|1|0|0|
| 首包ModularHarness |14|14|0|0|
| 首包NativeAcceptance |20|19|0|1|

最终第二包：RC5全部4081行均找到对应出现次数，**缺项0**；新增32行全部通过。旧118失败中22转通过、96仍失败；旧3872通过中6转失败、3866保持通过；91未运行保持。相对首包新增7通过，P3性能1项失败转通过，无首包已通过项目转失败。最终 [汇总](evidence/tests/final02/summary.json)、[4113全部行](evidence/tests/final02/candidate.tsv)、[RC5逐行对照](evidence/tests/final02/vs-rc5.tsv)、[首包逐行对照](evidence/tests/final02/vs-first.tsv)、[失败及跳过](evidence/tests/final02/candidate-failures.tsv) 供核对。

首包：RC5全部4081行均找到对应出现次数，缺项0。新增25行全部通过；旧118失败中22转通过、96仍失败；旧3872通过中7转失败、3865保持通过；91未运行均仍未运行。存在同名/脱敏后相同数据行时按多集匹配，不能丢掉重复项或按输出先后猜身份。[首包汇总](evidence/tests/first01/summary.json) · [全部4106行](evidence/tests/first01/candidate.tsv) · [逐行RC5对照](evidence/tests/first01/vs-rc5.tsv) · [失败及跳过](evidence/tests/first01/candidate-failures.tsv)

首包7个旧通过转失败：

- Core：P3一万项性能门槛、复杂蒙版连续输入固定首帧1000ms预算。第二包Core P3性能已通过，复杂蒙版仍失败。
- WPF：`CanvasToolbarTests` 的两个临时状态/保存导出用例；`ReferenceWorkspaceWideRatioTests` 的节点工具导航和宽窗几何两项；`RuntimeCorrectionWpfTests.CompactInspectionNeverCoversTargetAndCollapseReclaimsSpace`。

这些失败保留，未未经复验即归因环境。最终仍失败的6个旧通过项目以 [第二包新增失败清单](evidence/tests/final02/new-failures.tsv) 为准。Canvas工具两项为期望Select、实际ColorSample/Hand；隐藏参考与收起上下文栏未给照片增宽；节点列表替换栈后 `row.IsSelected=false`。这是实际UI状态/布局断言，未自动归因环境。

## 失败分类与实际边界

第二包Core17项：12源码结构/安装器文案合同，4创建重解析点权限不足，1复杂蒙版连续首帧预算；首包另1项P3性能在第二包通过。源码断言未自动作废；是否历史失效仍需核对现行产品规范。权限不足不是重解析安全逻辑已通过。

两包WPF均85项：28行为/像素/UI断言、18同AppDomain重复创建Application、17缺专用隔离输出根、17缺授权输入/家用清单、2空引用、2源码合同、1产品文案。分类只描述实际错误证据，不能把其中所有断言都称为测试环境问题。两处空引用为 `R54DevelopedStageTests.StageSelectionAndRecipeWindowRetireOnVariantSwitch`、`R53HomeSceneWorkspaceTests.SceneMaskSnapshotLockUndoVariantReopenAndThumbnails`，本轮全量仍失败。

蒙版/节点/恢复新增回归和原失败转通过需要按实际逐行列表核验，不能从功能名推定全产品完成。首包明确转通过的既有用例包括局部蒙版强度/锁/变体重开导出、RAW局部TIFF16、节点缩略图与工具匹配，以及原17个DPI证据失败。第二包新增32项均通过，未把新用例通过抵消历史失败。

## DPI不是物理显示验收

首包DPI91项通过，其中既有 `AutomatedDpiEvidenceTests` 核对当前106张产物清单与100/125/150/200四档各8状态，metadata明确 `automated-logical-simulation`、`physicalDpiManuallyTested=false`。175%另有受控离屏生产控件8状态补充，不能把这写成实体显示器125%/175%鼠标操作。其余不少DPI用例是XAML固定逻辑尺寸/数学断言。

原始全量Runner等待当轮visual manifest再跑DPI；第二包DPI确有独立TRX与run.json，91项全部通过，未把首包结果填入新轮。图像/元数据的源绑定与离屏目视见发行/DPI证据，本文只消费现有结果，不启动UI或生成截图。

## 统计脚本与隐私

[仅统计脚本](evidence/tests/summarize.py)读取每轮 `candidate.json` 和每个 `run.json`，核对源SHA、无过滤的普通Release、TRX总数/执行数/通过数/失败数以及无进行中结果；数据来自Result节点，NotExecuted不能用total-executed猜测。缺工程在预检查仅标不完整，正式输出拒绝缺项。脚本不运行测试、不打开窗口、不给外部服务发送数据。

数据行名先采用RC5同一脱敏规则，路径、URL、凭据文本隐藏；长名含摘要且保留每个出现次数。输出仅测试身份/结果/有限分类，不上传TRX原错误、机器路径、图像或认证内容。所有TRX SHA、运行时长、构建DLL SHA及相对来源记录在summary，可在本机原证据核对。

```powershell
python -B docs/architecture/rc6/evidence/tests/summarize.py --root $tests02 --previous $tests01 --output $freshReport
```

## 独立复验不能冲抵全量

`tests02/check-core/run.trx` 使用第二包已构建的同一Release，独立数据根仅复验P3一万项性能与原20笔/2万点蒙版连续输入两项，2/2通过。复杂蒙版在全量的固定1000ms首帧预算仍FAIL，独立PASS表明结果受运行条件影响，不能证明并发负载下已达门槛，也未扩大阈值。原TRX含哈希及脱敏结果见 [补验](evidence/tests/final02/supplements.tsv)。这条来源由执行方声明 `--no-build` 同一build路径，TRX本身不能独立证明Git来源，记录了该证据限制。

第二包另外对上述5项WPF回退和2处历史空引用逐项独立进程/隔离数据根复验，**7/7仍失败**，断言与全量相同；不能归因为全量共享Application。证据带每项run.json源SHA、过滤器、TRX哈希，并与2项Core独立通过一起列在补验表中，总补验9项=2通过/7失败。这不改变全仓3920/102/91。工具状态未复位、隐藏面板不回收照片宽度、栈替换后的选择及两处空引用仍需修复，现不推断缓存或事件机制为已证实根因。

本次runner显式 `-SkipSupplements`，没有运行RC5那种整套逐类独立WPF第二成绩；不拿本任务早期专项测试拼成一次全仓通过。91未运行包括53个明确夹具门禁及38个其他未执行，缺硬件/显式输入/外部条件仍保留。构建警告由08发行报告单独统计。
