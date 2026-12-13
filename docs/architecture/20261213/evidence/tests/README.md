# 自动测试逐项清单（2026-12-13）

**最终 RC4** 见[六工程对照](rc4/README.md)、[4027 条结果](rc4/final01/candidate.tsv)及[166 失败和 91 跳过](rc4/final01/candidate-failures.tsv)。下文是截至 RC3 的历史阶段，保留原始口径。

状态：**FAIL，不能作为全仓测试通过或稳定发行声明。** 本目录汇总已经实际执行的 Windows Release 测试；本次汇总只解析 TRX，不再次执行测试。

- [summary.json](summary.json)：六工程统计、四阶段逐项结果变化、独立补验、重复数据行说明，以及 101 份本机 TRX 的相对位置与 SHA-256。
- [all.tsv](all.tsv)：4021 个基线/RC3 对照条目，同时保留中间版和 RC2 结果、项目、类、方法、数据行名、出现次数及补验结果。
- [failures.tsv](failures.tsv)：1223 条非通过执行记录，包括基线、中间版、RC2、RC3 及补验的失败、跳过；这是执行记录数，不是不同缺陷数量。
- [mask-timings.json](mask-timings.json)：RC3 独立三轮、每轮两个测试的首帧耗时和并发等关键数字，带原 JSON 相对路径及 SHA-256。
- [summarize.py](summarize.py)：可重跑汇总器，无第三方包，不启动产品或测试。
- [isolated.ps1](isolated.ps1)：先前实际补验所用脚本；本次保留未改，配置专用根并按需要拆分重开阶段，不执行浏览器或 Office。

## 完整运行结果

基线源码为 `53bdddd1f531220d3b9b6f882f3393492fb2c7a4`；`full-final` 中间版为 `ab16fd74d93128566253000e1397d5d3b1994b83`；`full-rc2` 为 `206f018b5c84dab741a3e0f9eca7baa62832f2a2`；阶段 `full-rc3` 候选为 `2f2d506b2a826087a6f5076669fa7aeb203a5108`。基线 WPF 使用保留二进制续跑记录，其他五工程取 `full-base`。TRX 哈希只验证记录内容，不独立证明构建来源；构建/发布来源见上层交付文档。

| 工程 | 基线通过/失败/跳过 | 中间版通过/失败/跳过 | RC2通过/失败/跳过 | RC3通过/失败/跳过 |
| --- | ---: | ---: | ---: | ---: |
| DocumentPrototype | 1/0/0 | 1/0/0 | 1/0/0 | 1/0/0 |
| ModularHarness | 14/0/0 | 14/0/0 | 14/0/0 | 14/0/0 |
| NativeAcceptance | 18/1/1 | 19/0/1 | 19/0/1 | 19/0/1 |
| DpiTests | 74/17/0 | 74/17/0 | 74/17/0 | 74/17/0 |
| Core Tests | 1821/17/24 | 1821/18/24 | 1822/18/24 | 1821/19/24 |
| WpfTests | 1826/132/66 | 1832/131/66 | 1833/131/66 | 1833/132/66 |
| **合计** | **3754/167/91（4012）** | **3761/166/91（4018）** | **3763/166/91（4020）** | **3762/168/91（4021）** |

基线到 RC3 逐行变化为：3752 条持续通过、166 条持续失败、91 条持续跳过、9 条新增通过、1 条由失败变通过、2 条由通过变失败。通过数增加 8 条、失败增加 1 条、跳过不变；不能把新增测试通过等同于修复原有缺陷。

首批六条新增测试全部通过，分别验证：选片工作区建目录失败可重试、回执重复本地身份拒绝、写盘失败保留旧回执并可重试、逆序同名/重复远端身份、旧重复选择保留第一条、交接期间切换相册不串项目。RC2 又增加两条并通过：`PlanningWriteRecoveryTests.LockedStageAtCancellationPreservesDocumentAndDoesNotBlockNextSave` 与 `TetherStartupPreferenceTests.InvalidPreferencePathDoesNotStrandTheWorkspaceWriter`，分别防止 Windows 暂存文件清理失败或无效设置目录使后续保存永久等待。

RC3 第九条新增测试 `EmbeddedAssetLibraryWpfTests.CommittedTetherImportRefreshesOnlyTheAffectedLibraryAndCoalescesWhileHidden` 通过，覆盖已提交的联机入库仅刷新受影响的图库、隐藏时合并刷新请求。

中间版到 RC2 为：3760 持续通过、165 持续失败、91 持续跳过、2 新增通过、1 恢复、1 新失败。恢复是下述档期并发用例；新失败是蒙版首帧预算。两个结果相抵后总失败数仍为 166，不能只看合计认为失败组成未变。

阶段间结果必须分别解释：

- `NativeHarnessContractTests.ProductionPackageDoesNotContainNativeAcceptanceHarness`：原基线因生产包构建条件未就绪失败；同基线 `package-base` 补验也已通过（19/0/1），不能归功于本轮产品修复。
- `PhotographerTrialPageTests.NamesModesPreviewsAndHistoryUseActualProductState`：基线失败，中间版/RC2 通过，RC3 又因文件占用 IOException 失败。最终并非相对基线恢复；保留各阶段不稳定表现，未建立修复或退化的因果证据。

RC2 到 RC3 为：3761 持续通过、166 持续失败、91 持续跳过、1 新增通过、2 由通过变失败；新失败分别为持续输入首帧预算，以及上面的试用页文件占用。后者基线已有失败，不能算基线新回归。

RC2 唯一相对基线新增失败为 `R53InteractionTests.ContinuousComplexMaskWorkerPublishesBeforePenStops`：`frames[0].Ms < 1000` 的固定首帧预算断言失败。RC2 独立 3 轮 `mask-recheck1..3` 共 3/3 通过，RC2 完整 Core 重跑为 **1823/17/24（1864）**，该项亦通过。保留普通全量中的 FAIL；没有放宽 1000 毫秒门槛，也未以重跑通过证明原失败无效或本轮修改导致退化。

RC3 相对基线新增失败共两项，均在 `R53InteractionTests`：`ContinuousComplexMaskWorkerPublishesBeforePenStops` 与 `SustainedInputPublishesIntermediateAndLatestWithBoundedConcurrency`，均未满足 `frames[0].Ms < 1000`。RC3 独立 `mask-recheck4..6` 三轮每轮两项，**6/6 通过**；与 RC2 的三个单项重跑分别标注。普通全量失败仍保留，未降低性能阈值。

RC3 完整 Core 独立重跑 `rc3-core-repeat` 为 **1823 通过、17 失败、24 跳过，共 1864 项**，上述两项首帧预算均通过。不能替换原全量中两项失败，也不能证明资源竞争下始终达到预算。

| RC3 独立轮次 | 512×342 复杂蒙版首帧（ms） | 调度工作器首帧（ms） | 最大并发 |
| --- | ---: | ---: | ---: |
| run4 | 365.7204 | 190.2670 | 1 |
| run5 | 346.5473 | 191.4760 | 1 |
| run6 | 430.1861 | 197.1489 | 1 |

复杂蒙版均为 20 笔、20000 点，记录的场景尺寸为 6000×4000，实际调用 StudioMaskRaster.Alpha 在 512×342 上采样；调度场景为 180ms 可复现工作器处理连续输入。六份数字均低于保留的 1000ms 阈值，最后输入值均达到 99。它们是测试驱动的连续输入测量，不能冒充物理笔、桌面交互或普通全量负载实测；原始逐帧数据留本机，提交的提取件只包含有界数字与记录摘要。

中间版新增失败 `MobileScheduleConcurrencyTests.SameOperationCannotChangeDifferentPayloadOrEraseRelatedPeople` 曾出现 `ObjectDisposedException`，现已在 RC2 普通全量与完整 Core 重跑通过。此前独立 3 轮各 4 项共 12/12 及中间版 Core 重跑 1822/17/24 也通过。原中间版失败仍保留，根因尚未证实，不宣称本轮专项修复。WPF `UXSimplificationRegressionTests.ProjectStatesAndViewerUseProductLanguage` 的同类异常仍是原有失败。

## 失败与跳过分类

以下只按最小错误特征分类，不把“环境条件未满足”自动改成通过；行为断言仍保留为未解决。

| 新版失败类别 | 数量 | 含义 |
| --- | ---: | --- |
| 缺专用隔离输出根 | 76 | 测试显式要求独立运行根；补验结果另列 |
| 缺授权输入清单/家用配置 | 9 | 未拿其他照片冒充指定输入 |
| 同一 AppDomain 多个 WPF Application | 18 | 历史多阶段/完整 App 用例需按独立进程组织 |
| 缺 DPI 验收产物 | 17 | 缺产物不能证明实际 DPI 通过或不通过 |
| 创建重解析点缺系统特权 | 4 | 未绕过系统限制或降低测试条件 |
| 源码字符串/结构合同断言 | 16 | 待核对现行产品规范，未自动删除旧合同 |
| 产品文案/翻译合同 | 1 | 产品文字残留，另一些语言检查归于一般断言 |
| 行为、像素或 UI 断言 | 22 | 包含两项首帧预算失败，未归咎环境 |
| 已释放对象异常 | 1 | 原有 WPF 异常；中间版新增档期异常在 RC2 通过 |
| 文件占用 IOException | 1 | 原有试用页测试在 RC3 再次失败 |
| 空引用 / 单项查找无匹配 / 参数为空 | 1/1/1 | 各自保留，需独立定位 |
| **合计** | **168** | 完整失败明细见 failures.tsv |

`NotExecuted` 91 项（Native 1、Core 24、WPF 66）逐条列在 failures.tsv，并未计为通过。TRX 未提供具体原因的跳过仅标为“未执行”，不推测是无用测试。

## 独立补验

六批绿色专项合计执行 **146 条，全部通过**：`green-store` 42、`green-switch` 18、`green-ids` 21、`green-index` 32、`green-planning` 19、`green-tether` 14。这些批次存在重复覆盖，不能当作 146 个不同新增测试。五批旧版红测分别为 `red-store` 0/1、`red-switch` 0/1、`red-ids` 8/1、`red-planning` 0/1、`red-tether` 0/1（通过/失败）。目录/清理故障三项为等待超时取消，切相册项复现错误项目绑定，重复身份项复现 Single 歧义。

RC3 `library-check` 两工程分别 30 与 1 项，**31/31 通过**；不与上述有重复覆盖的执行数合并成不同测试数量。

配置专用输出根后，中间版 `extra`、RC2 `extra-rc2`、RC3 `extra-rc3` **分别执行 74 条，各为 53 通过、20 失败、1 跳过**。三套记录分别保留；RC3 恢复数只使用 `extra-rc3`。RC3 中 **52 个在普通全量失败的不同测试，在同版独立补验中通过**；没有覆盖原全量失败记录，也没有据此重写全量合计。

| 独立组（包含分阶段重开） | 通过/失败/跳过 |
| --- | ---: |
| PlanningCanvasConsistencyTests | 17/0/0 |
| WorkspaceSaveRecoveryTests | 8/0/0 |
| LightTableWorkflowTests | 5/0/0 |
| LighttableReclaimTests | 2/0/0 |
| PlanningSummaryCanvasSnapshotTests | 8/1/0 |
| CanvasPhotoPreviewTests | 3/10/0 |
| R53CmsClosureTests | 6/6/1 |
| R54DevelopedStageTests | 2/1/0 |
| R54HomeDesignFixTests | 0/2/0 |
| R54StageLayoutTests | 2/0/0 |

独立补验剩余失败：9 项缺授权输入清单、2 项缺前置产物、6 项断言失败、3 项空引用。`PlanningSummaryCanvasSnapshotTests.MissingCorruptUnsupportedAndOverBudgetSnapshotsHavePlaceholdersAndWarnings` 预期 4 条占位说明，实际 8 条；R53 的 6 项及 R54 的工具组/阶段失败详见清单，不将其标为“均为环境”。`isolated.ps1` 显式排除需要授权自然图、大图等测试；这些未执行项不能计为通过。

## 重跑汇总与脱敏

在仓库根执行，`<本机证据根>` 指已经保留 `full-base`、`full-base-wpf-resume`、`full-final`、`full-rc2`、`full-rc3`、专项及三套 extra 子目录的证据目录；可用 `--output` 写入新的比较目录：

```powershell
python -B docs/architecture/20261213/evidence/tests/summarize.py --artifacts '<本机证据根>'
```

默认主候选为 `full-rc3`，提交为上文固定 RC3 SHA；如运行来源改变，显式传 `--candidate-commit <完整SHA>`。`--precheck` 只读检查现存 TRX 与必需文件缺项，不写结果，也不等待运行。`--candidate-run full-final` 或 `full-rc2` 可回看中间阶段。完整汇总要求四套六工程全量记录齐备，缺项直接失败，不静默回退到旧版。

匹配键为**项目 + TestMethod.className + TestMethod.name + TRX 数据行 testName**，并按多重集合保留同名出现次数。发现 `SecondExposureV2Tests.OrientationNormalizesShortAndLongAndPreservesEmbeddedSrgb (6)` 在四套全量中均出现两次：先匹配相同 outcome，再比较剩余次数，不猜测两个同名数据行的具体参数身份，清单保留两行。`all.tsv` 的 `intermediate_outcomes`、`rc2_outcomes` 以多重集合列出阶段同名结果；精确分阶段变化另见 JSON，避免给重复数据行强配身份。

脚本检查必需全量文件、空集合、TRX 计数与结果行数；未知 outcome 会失败，不静默丢弃。源 TRX 的完整异常、源码片段、绝对路径与本机身份不提交。导出 TSV 进行路径/URL/认证样式脱敏及公式首字符防护；JSON 不包含错误原文。补验采用相对证据路径及 SHA-256 可在本机核对。
