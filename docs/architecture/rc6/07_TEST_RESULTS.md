# RC6 全仓测试与逐行对照

本报告以普通 Windows x64 Release 的六个工程全量TRX为口径；不以独立补验替换全量失败，不删除断言、缩减强度或合并多轮最好成绩。RC5依据 `70b59411ce74b2f0da855d9b1bb18d552c5c412f` 的4081行；首包由 `candidate.json` 绑定 `c74f684ea7e12d37907f2731048045b07917e66d`，第二包绑定 `da9c74eb6ed371115d75d21ec159b025efc4a034`。第二包全量仍运行中，最终成绩待同一轮全部TRX完成后更新，当前不能报完成。

## 已完成首包

| 版本/工程 | 总计 | 通过 | 失败 | 未运行 |
|---|---:|---:|---:|---:|
| RC5最终六工程 |4081|3872|118|91|
| RC6首包六工程 |4106|3912|103|91|
| 首包Core |1930|1888|18|24|
| 首包WPF |2050|1899|85|66|
| 首包DPI |91|91|0|0|
| 首包Document |1|1|0|0|
| 首包ModularHarness |14|14|0|0|
| 首包NativeAcceptance |20|19|0|1|

RC5全部4081行均找到对应出现次数，**缺项0**。新增25行全部通过；旧118失败中22转通过、96仍失败；旧3872通过中7转失败、3865保持通过；91未运行均仍未运行。存在同名/脱敏后相同数据行时按多集匹配，不能丢掉重复项或按输出先后猜身份。[首包汇总](evidence/tests/first01/summary.json) · [全部4106行](evidence/tests/first01/candidate.tsv) · [逐行RC5对照](evidence/tests/first01/vs-rc5.tsv) · [失败及跳过](evidence/tests/first01/candidate-failures.tsv)

首包7个旧通过转失败：

- Core：P3一万项性能门槛、复杂蒙版连续输入固定首帧1000ms预算。第二包Core P3性能已通过，复杂蒙版仍失败。
- WPF：`CanvasToolbarTests` 的两个临时状态/保存导出用例；`ReferenceWorkspaceWideRatioTests` 的节点工具导航和宽窗几何两项；`RuntimeCorrectionWpfTests.CompactInspectionNeverCoversTargetAndCollapseReclaimsSpace`。

这些失败保留，未未经复验即归因环境。详情以 [新增失败清单](evidence/tests/first01/new-failures.tsv) 为准。

## 失败分类与实际边界

首包Core18项：12源码结构/安装器文案合同，4创建重解析点权限不足，2性能/连续渲染断言。源码断言未自动作废；是否历史失效仍需核对现行产品规范。权限不足不是重解析安全逻辑已通过。

首包WPF85项：28行为/像素/UI断言、18同AppDomain重复创建Application、17缺专用隔离输出根、17缺授权输入/家用清单、2空引用、2源码合同、1产品文案。分类只描述实际错误证据，不能把其中所有断言都称为测试环境问题。两处空引用为 `R54DevelopedStageTests.StageSelectionAndRecipeWindowRetireOnVariantSwitch`、`R53HomeSceneWorkspaceTests.SceneMaskSnapshotLockUndoVariantReopenAndThumbnails`，本轮全量仍失败。

蒙版/节点/恢复新增回归和原失败转通过需要按实际逐行列表核验，不能从功能名推定全产品完成。首包明确转通过的既有用例包括局部蒙版强度/锁/变体重开导出、RAW局部TIFF16、节点缩略图与工具匹配，以及原17个DPI证据失败。第二包最终变化单列。

## DPI不是物理显示验收

首包DPI91项通过，其中既有 `AutomatedDpiEvidenceTests` 核对当前106张产物清单与100/125/150/200四档各8状态，metadata明确 `automated-logical-simulation`、`physicalDpiManuallyTested=false`。175%另有受控离屏生产控件8状态补充，不能把这写成实体显示器125%/175%鼠标操作。其余不少DPI用例是XAML固定逻辑尺寸/数学断言。

原始全量Runner等待当轮visual manifest再跑DPI；第二包若文件尚未齐不会将旧91通过填入新轮。图像/元数据的源绑定与离屏目视见发行/DPI证据，本文只消费现有结果，不启动UI或生成截图。

## 统计脚本与隐私

[仅统计脚本](evidence/tests/summarize.py)读取每轮 `candidate.json` 和每个 `run.json`，核对源SHA、无过滤的普通Release、TRX总数/执行数/通过数/失败数以及无进行中结果；数据来自Result节点，NotExecuted不能用total-executed猜测。缺工程在预检查仅标不完整，正式输出拒绝缺项。脚本不运行测试、不打开窗口、不给外部服务发送数据。

数据行名先采用RC5同一脱敏规则，路径、URL、凭据文本隐藏；长名含摘要且保留每个出现次数。输出仅测试身份/结果/有限分类，不上传TRX原错误、机器路径、图像或认证内容。所有TRX SHA、运行时长、构建DLL SHA及相对来源记录在summary，可在本机原证据核对。

```powershell
python -B docs/architecture/rc6/evidence/tests/summarize.py --root $tests02 --previous $tests01 --output $freshReport
```

当前第二包Core1933项：1892通过、17失败、24未运行；相较RC5仅复杂蒙版首帧旧通过转失败，仍需独立同强度复验。全仓最终仍待WPF/DPI结束，未把这1933项局部成绩当六工程总成绩。构建警告由08发行报告单独统计。
