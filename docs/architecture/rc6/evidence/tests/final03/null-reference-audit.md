# 第三包两个空引用的只读诊断

> 本文为运行前只读分析，后续带portable PDB的测试副本已独立运行，实际确认Scene首个Mask解引用及Stage取消重拍后的Stage解引用。完整更新见[主报告](../../../07_TEST_RESULTS.md)与[脱敏运行回执](nre-repro/results.json)。原TRX无行号的限制仍真实，不能用后续副本行号改写原TRX。

日期2026-12-14；源d682de87f7ec42b19043eabb75cc80a892d57f9e。来源`tests03/full/RAWSelectionAssistant.WpfTests/run.trx`，SHA256 `d26bdaaf136bf768314e0c33467bc64fb5424e3cb475d53fa7990df86e218400`。对应run.json过滤为空、1277.575秒、退出1；只读原TRX及源码，未启动UI或新测试，未改变测试成绩。以下栈去掉机器绝对路径。

## 原始栈实际能定位什么

两者message均为`System.NullReferenceException: Object reference not set to an instance of an object.`

```text
R53HomeSceneWorkspaceTests.<>c.<<SceneMaskSnapshotLockUndoVariantReopenAndThumbnails>b__0_0>d.MoveNext()
--- End of stack trace from previous location ---
MSTest.TestAdapter.Execution.TestMethodInfo.ExecuteInternalAsync(...):line 407

R54DevelopedStageTests.<>c.<<StageSelectionAndRecipeWindowRetireOnVariantSwitch>b__7_0>d.MoveNext()
--- End of stack trace from previous location ---
MSTest.TestAdapter.Execution.TestMethodInfo.ExecuteInternalAsync(...):line 407
```

407是MSTest适配器行号，不能当光镜源码位置。TRX无产品栈帧，无测试源码行号；长压缩测试行中多个解引用未分开，无法由此确定执行到哪一个。

## Scene：配置不匹配的强证据

`tests/RAWSelectionAssistant.WpfTests/R53HomeSceneWorkspaceTests.cs:17` 用注入的synthetic Legacy/Linear解码器创建独立临时原片，设置`SceneLocalExposureEv=-1`，紧接访问`target.RawDefinition!.SceneExposure!.Mask`。它不依赖真实家用RAW或缺失输入清单，不能归入缺样本。

`src/RAWSelectionAssistant/ViewModels/ReferenceColorWorkspaceViewModel.RawLocal.cs:62-81` 明确普通Release `CanEditSceneExposure=false`；setter和`BindSceneExposureMask`的写入代码仅在`WHOLE_APP_DIAGNOSTIC`编译。若原定义没有SceneExposure，Release setter不会创建它；测试用null-forgiving绕过编译检查后可能在首个Mask读取即抛。锁/蒙版/撤销/重开行为仍有有效断言，不能把整个测试删除，也不能为满足测试自动开放未经准入的正式功能。

建议：保留诊断功能专项，在其声明构建配置中验证原来的完整断言；普通Release另显式断言门禁与状态未改变。首次创建RAW后先用具名断言验证ActiveTarget、RawDefinition、准入状态，失败信息包含StatusText，不让空引用掩盖前置失败。此处是静态路径强证据，尚非带行号现场复现。

## Stage：根因仍未确定

`tests/RAWSelectionAssistant.WpfTests/R54DevelopedStageTests.cs:22` 包含显影、图控件取出、摘要反射、切换原始/显影变体、重拍及取消。初次Stage有断言，但之后两次`graph.Stage!.VariantId`没有独立非空前置断言。

`src/RAWSelectionAssistant/Views/PhotoGradePageView.R54.cs:28`仍声明私有`Border? developedSummary`，`ShowDevelopedStage`写该字段；`PhotoGradePageView.xaml.cs:172`在ActiveTarget/IsLoading/IsLightPrintLocked通知时清摘要并刷新Stage。不能把测试反射失败直接归因“字段删除”。`StudioNodeGraphView.RefreshDevelopedStage`主动清缓存再投影；`DevelopedStageProjection.FromCommitted`在无LightPrint/V3/variant时返回null，而`SelectStageAt`为非空才发事件。

`ReferenceColorWorkspaceViewModel.LightPrint.cs:119`取消恢复要求`_lightPrintBeforeDraft`存在且目标身份一致；重拍/排队/恢复通知存在状态依赖。应在带符号的独立STA进程中逐步记录ActiveTarget/variant/IsLoading/IsLightPrintLocked、Stage、草稿身份，拆出切换完成和取消完成的明确非空断言。若证明完成通知后Stage刷新缺失，再补产品通知/刷新；若命令未满足前置条件，应修测试设置并保持原跨变体退休断言。禁止用固定延时、`?.`或删断言掩盖。

## 历史及97项分类核对

两方法RC5基线均Failed，最终仍Failed。`git diff 70b59411 d682de87`针对上述两个测试、RawLocal.cs和PhotoGradePageView.R54.cs为空；这证明故障非本轮新引入，不能单独证明设计已废弃。

| 原始证据类别 | Core | WPF | 合计 |
|---|---:|---:|---:|
| 行为/状态/像素/UI断言 |1|23|24|
| 源码字符串/结构合同断言 |12|2|14|
| 产品文案合同 |0|1|1|
| 显式授权输入/家用清单缺失 |0|17|17|
| 显式隔离输出根缺失 |0|17|17|
| 同AppDomain重复Application |0|18|18|
| 创建重解析点权限不足 |4|0|4|
| NullReference |0|2|2|
| 总计 |17|80|97|

依据为最终candidate.tsv每条Failed分类和原TRX错误签名；例如`Explicit authorized input manifest required`、`Explicit isolated output required`、`不能在同一 AppDomain 中创建多个 System.Windows.Application 实例`均实际存在。源码合同失败包含大段被断言源码，不能把源码里的异常类名当成运行异常。类别是证据分组，不是97个根因都已复现；39断言+56前提/宿主+2空引用，不替代最终FAIL。未执行任何建议修复或独立复验。
