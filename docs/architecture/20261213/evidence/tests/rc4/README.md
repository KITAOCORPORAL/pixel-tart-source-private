# RC4 全量与补验结果

**FAIL**。最终构建为 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`。完整 [123 份 TRX 的来源和计数](final01/summary.json)、[4027 条全量记录](final01/candidate.tsv)、[失败及跳过](final01/candidate-failures.tsv)、[相对旧包](final01/vs-baseline.tsv)、[相对 RC3](final01/vs-rc3.tsv)、[补验](final01/supplements.tsv)与[跨场次全部非通过记录](final01/failures.tsv)均保留原版本和结果。

| 范围 | 总计 | 通过 | 失败 | 跳过 |
| --- | ---: | ---: | ---: | ---: |
| 基线 53bdddd1 | 4012 | 3754 | 167 | 91 |
| RC3 2f2d506b | 4021 | 3762 | 168 | 91 |
| RC4 03f2d050 | 4027 | 3770 | 166 | 91 |
| RC4 单独输出目录的 WPF 补验，17 份 TRX | 74 | 53 | 20 | 1 |

- 相对基线，3753 持续通过、165 持续失败、91 持续跳过，15 个新增测试全部通过。原有 2 项转通过，分别是旧包补齐产物也能通过的生产包检查，以及历史上有文件占用波动的 `NamesModesPreviewsAndHistoryUseActualProductState`。两者都不据此记为产品修复。
- 1 个原本通过的 `R53InteractionTests.ContinuousComplexMaskWorkerPublishesBeforePenStops` 未达到 `frames[0].Ms < 1000`。原阈值下三次独立补验均成功，加上调度对照为 6/6。[原值和本机文件摘要](mask-samples.json)记录每轮首帧和并发。相对 RC3 没有新增失败，两个旧失败恢复。未将重试结果覆盖原成绩。
- RC4 WPF 单独输出目录重跑中，52 项是全量失败后独立通过。针对两个档期测试调用遗留空函数的问题，另有[真实 Window.Close 补验](../../booking-close/README.md)。保留原始失败和测试环境边界。

## 汇总器及原始自校验

本目录的脚本只读已存在TRX，**不运行测试、不启动产品、不写原始证据**。当前已完成RC3自校验，最终严格版见 [selfcheck-rc3-strict/summary.json](selfcheck-rc3-strict/summary.json)：RC3为4021项、3762通过/168失败/91跳过，与上级既有报告总计及相对原始基线的逐项变更完全一致；RC3对自身为全部同结果。`selfcheck-rc3`是添加逐outcome校验前的首次结果，未覆盖；严格版新增核对后仍一致。两份 selfcheck 保留摘要，重复的大表保留在本机，最终 RC4 成绩单独存放。

解析、脱敏、分类、多重集合配对复用 [../summarize.py](../summarize.py)，报告记录该解析器SHA。原始基线WPF读取`full-base-wpf-resume`保存二进制续跑，其余五工程读取`full-base`；RC3读取`full-rc3`；默认候选读取`full-rc4`六工程。正式输出前检查每工程TRX存在且非空、outcome已知、总数及每项计数一致，没有未结束/超时/中断计数。

严格自校验发现MSTest的Counters.notExecuted在已有TRX中为0，而结果节点有NotExecuted（total-executed也等于跳过数）。因此跳过依据逐结果与total/executed算术，不将该0误认为“没有跳过”；报告保留原计数字段及口径。总数、passed、failed、executed仍严格核对，异常显式notExecuted值拒绝。

输出目录**必须不存在**，脚本拒绝覆盖任何既有报告。先解析和校验再创建输出；`--precheck`只报告缺项、不生成文件。候选提交必须从对应构建回执传完整SHA，TRX内容哈希不能独立证明程序来源。

下列命令在仓库根执行。首次汇总已完成，复查请使用新输出目录。

```powershell
python -B docs/architecture/20261213/evidence/tests/rc4/summarize.py `
  --artifacts '<本机1213证据根>' `
  --candidate-commit '<RC4构建回执的完整40位源码SHA>' `
  --precheck

python -B docs/architecture/20261213/evidence/tests/rc4/summarize.py `
  --artifacts '<本机1213证据根>' `
  --candidate-commit '<同一RC4完整源码SHA>' `
  --red-shot-commit 2f2d506b2a826087a6f5076669fa7aeb203a5108 `
  --output <新目录>
```

可选`--red-shot-commit`填已核对的旧版专项构建SHA；未提供时红测来源保留“待专项构建回执”，不自动当RC3。`green-shot` 是镜头初稿，`green-shot-final` 和 `red-count` 对应 fa749e6e，`green-count` 对应 03f2d050；`red-shot/green-shot`尚无TRX时报告available=false，不伪造通过；出现后逐项保留TetherShotContextTests及同批其他用例。补验发现覆盖`green-*`、`red-*`、`library-check`、各阶段Core重跑、schedule/mask重跑、extra各版本与extra-rc4。补验成功永不替换全量FAIL。

每次输出包括：

- `summary.json`：六工程及总计、相对原始基线/RC3变更、失败类别、重复数据行、补验来源、全部TRX相对路径与SHA。
- `candidate.tsv`：候选每一个测试/数据行的结果。
- `vs-baseline.tsv`、`vs-rc3.tsv`：完整逐项对照，含Absent、新增/消失、出现次数和补验状态。
- `candidate-failures.tsv`：候选全部Failed及NotExecuted；`failures.tsv`：原基线、RC3、候选及补验所有非通过执行记录。
- `supplements.tsv`：独立补验逐项，不跨版本合并成全仓通过数。

匹配键为project/class/method/TRX显示数据行名。同名重复行先匹配相同outcome再匹配剩余，保留多重集合，不猜具体参数ID。失败类别为最小错误特征，不是根因认定。原异常、堆栈、认证及绝对本机路径不导出，TSV使用原解析器的脱敏和公式字符防护。

本次自校验使用真实RC3放到另一输出目录，而不是复制成full-rc4。输出记录的reference/source版本、来源哈希和selfcheck状态可核对；正式 RC4 总表另读六份完整 TRX。

## 后续三项独立图像补验

[补验脚本](image-check.ps1)按现有 Release 测试程序集逐个新进程执行。[记录](image-check.json)另存 3 份 TRX 哈希，不改写前述 123 份。`V3NumericalStageTests` 对仓库 16 个合成夹具实际提取原生、ICC、方向各阶段，1 项通过。`DarkroomPixelABTests` 固定输入生成 PNG、TIFF、JPEG，1 项通过。`ColorToolsFilmWorkflowTests.WideToolsMaskUndoVariantResourceDraftFilmAndPublishing` 给出独立输出根后仍失败，`vm.Editor.LinearDocumentEditing` 为假。前置工作文件没有生成，后续重开保持 BLOCKED。普通构建中 `CreateManagedColorVariantAsync` 的正文有诊断编译条件，本次没有切换成诊断模式。未用合成夹具替代历史私照数值验收。

[257 条非通过记录的测试声明位置](locations.tsv)按项目、类与方法回查，列出路径、行号及本阶段补验。包括 166 条失败，涉及 156 个不同的类与方法组合，另有 91 条未执行。52 条全量失败在分根 WPF 复测中通过，另有蒙版 1 条和图像 2 条在独立补验中通过，合计 55 条有相同测试在其他条件通过的记录。仍按 166 条全量失败报告。
