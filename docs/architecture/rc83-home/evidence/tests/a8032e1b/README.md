# 第三候选分组覆盖与历史对照

源码提交：`a8032e1b0702ef40461ba08baf98c246e2dad93a`。
证据核验 PASS，测试结论 FAIL：仍有57个失败，101个未执行。本报告读取既有原始TRX，没有运行测试或拼接TRX。

## 必须保留的两种结果

1. 原始未分组WPF：2GiB guard中断，launcher exit86、guard子进程exit15，无顶层TRX；完整未分组6项目验收仍未完成。
2. 独立分组覆盖：原5个未分组项目，加7个独立WPF组，覆盖本候选所有发现的测试行。它提供另一种隔离进程执行结果，不能改写原中断事实。每一行source保留具体原始TRX来源。

|项目|总计|通过|失败|未执行|
|---|---:|---:|---:|---:|
|DocumentPrototype|1|1|0|0|
|ModularHarness|14|14|0|0|
|NativeAcceptance|20|19|0|1|
|DPI|91|91|0|0|
|Core|2012|1964|18|30|
|WPF分组覆盖|2153|2044|39|70|
|六项目覆盖合计|4291|4133|57|101|
|独立SelectionApi Service|4|4|0|0|

Service4单列，不重复加入六项目成绩。DPI合同测试不代表实体屏幕DPI验证。失败类别只是测试错误的证据标签，不是产品根因判断。

## 分组与身份核对

|WPF组|总计|通过|失败|未执行|launcher退出|
|---|---:|---:|---:|---:|---:|
|A|372|370|0|2|0|
|BCDEFGHIJKLMNO|503|452|25|26|1|
|PQ|199|191|1|7|1|
|R（排除Rc）|173|145|6|22|1|
|RC（仅Rc）|69|66|3|0|1|
|STU|149|139|2|8|1|
|VWXYZ|688|681|2|5|1|

7组guard上限均为2147483648 bytes、samples>0、stopped=false，guard子进程退出与launcher退出一致，退出值与TRX失败行相符。已核对每组完整filter及sourceCommit、运行时隔离环境、原版guard脚本哈希和split启动脚本契约。5个其他全量项目也分别保留guard和退出证据。

WPF原始discovery显示名称多重集2153行与7组TRX testName多重集完全一致，包括重复显示名和数据行，不去重；另逐行核对类/方法、组归属、TestId、程序集storage/codeBase与candidate二进制哈希。类/方法身份共1615，TestId共2153，跨组execution身份无重复。发现日志只有显示名称，因此不宣称它独立证明类身份；类身份来自source-bound程序集及TRX定义的补充核对。

所有6项目candidate binaryImages及SelectionApi.Server哈希均核对。Service测试DLL由单次run回执、唯一TRX codeBase及现有文件哈希记录绑定；该DLL不在6项目candidate binary列表中，保留这一独立来源局限。

MSTest的Counters.notExecuted可能为0，即使TRX含NotExecuted行。本工具严格核对total、passed、failed、executed，及total-executed等于实际NotExecuted行数，未把跳过计入通过。

## 与历史逐行比较

|对照|历史总计/通过/失败/未执行|本轮覆盖|缺失行|新增行|新增失败|失败转通过|
|---|---|---|---:|---:|---:|---:|
|RC82第五候选|4253 / 4064 / 88 / 101|4291 / 4133 / 57 / 101|0|38|7|38|
|RC83首包|4274 / 4105 / 67 / 102|4291 / 4133 / 57 / 101|0|17|5|15|

相同项目/类/方法/脱敏显示名称的重复行按多重集配对，优先保留相同结果；没有按顺序伪造某一重复数据行身份。完整对照、变化及新增失败见对应TSV。历史未分组结果与本次分进程结果的隔离条件不同，差异不能直接等同产品修复或回归根因。

相对首包的5个新增失败：

- Core：RawBatchTaskRecoveryClosureTests.BatchCancel_PersistsCommittedItemAndRetryDoesNotDuplicateOutput。
- WPF：R53DarkroomStageATests.WideInspectorOpensOwnedNonmodalWithoutMovingImageAndReopens。
- WPF：RawPostImportMemoryTests.VisiblePhotoPageOwnsActualSizeRequestsWithoutHiddenLegacyHelp。
- WPF：Rc7LinearGraphControlsTests.PhotographerCanCreateParallelLinearGraphAndRecoverItFromLockedGroup。
- WPF：Rc82LinearQualifierTests.ActualQualifierDialogDrawsNodeMatteAppliesOnceAndPreservesLockedAndReloadedRecipe。

## 交付与范围

`results.json`保存原始证据SHA、分组guard和计数；`candidate.tsv`保留4291行及每行原TRX来源；`service.tsv`单列4行；其余TSV列明失败、未执行及两个基线的逐行变化。`shareable-manifest.json`列出可交付文件及SHA256。

全部可交付文件已检查JSON/TSV可解析、行数与results一致，并扫描本机绝对路径、机器名、URL、联系方式及认证模式。未输出原始TRX/异常、原片、客户资料、数据库、邀请链接或密钥。仅共享清单列出的文件；工具目录下Python、PowerShell及合成自测输入留本机。