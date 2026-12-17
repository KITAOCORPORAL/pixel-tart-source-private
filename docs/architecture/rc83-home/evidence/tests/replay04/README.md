# 第四候选回归的核对方法

可先检查[第四候选公开清单](../8fafd35f/public-files-sha256.json)。按清单相对目录逐项核对 `files` 中的长度及 SHA-256。`reproductionTools` 另外记录运行时的工具来源，其中四个脚本的字节与本目录相同。原工具说明只作历史摘要，本页是交接说明。分组脚本及守卫的摘要另在 [results.json](../8fafd35f/candidate04/results.json) 的 `splitScriptSha256` 和 `originalGuardScriptSha256`。

## 无原始 TRX 时

读取 `candidate04/candidate.tsv` 与单列 `service.tsv`，制表符分隔，保留引号和重复的参数化测试名。分别按 `outcome` 计数。前者共 4296 项，另有服务 4 项。对照 `rc82-to-split04.tsv` 中的 `before` 与 `after`，能从原失败 88 项追踪至 40 项转通过、48 项仍失败和另 2 项新增失败。专项通过不改写上述结果。脚本的两组自检分别写入脚本所在目录。只在本机临时目录中的独立工具副本上运行，不在源码目录生成模拟数据。

## 从原始测试记录复算

`Run-Compare04.ps1` 加载本目录的 `compare-split04.py`。`Repository` 指向含本次交接材料的仓库，`SourceCommit` 为产品提交 `8fafd35fb30dfe5308191f86897126ca7fabc0f7`。`TestsRoot` 需要原始 `candidate.json`、构建目录、发现清单、`full` 及 `split04` 目录，`ServiceTrx` 单独指向保留原始服务程序集与运行回执的 `run.trx`。`SplitScript` 指向同目录有 `guard82.py` 的 `split04.ps1`。不要更改原程序集、回执以及 TRX 引用位置。

|参数|仓库内相对目录|
|---|---|
|`Rc82Report`|`docs/architecture/rc82-home/evidence/tests/6b5c42c5`|
|`FirstReport`|`docs/architecture/rc83-home/evidence/tests/d20d58c8`|
|`ThirdReport`|`docs/architecture/rc83-home/evidence/tests/a8032e1b`|

`ReportRoot` 使用本机独立验证目录，`ReportTarget` 使用其下尚不存在的相对名。再运行 `compare-failure-cohorts.py`，以相同仓库、RC8.2、第三包和新生成的第四包目录为 `--repo`、`--baseline`、`--third`、`--current`，`--report-root` 保持独立，`--output` 取另一未使用的相对名。两次合计 14 加 7 个输出。`FINAL-NUMBERS.txt` 是单列的人读摘要。校验工具正常退出只表示原始执行证据可读且覆盖完整，产品结果仍按 `status` 与各测试行判定。

## 重新执行产品测试的条件

重新构建只用产品提交对应的干净独立工作树。`split04.ps1` 会核实 HEAD，不能传入报告提交冒充产品版本。脚本从自身所在位置读取同版内存守卫，使用原有的 RC5 测试调用器、原生桌面隔离工具和 RC8.2 的 DPI 回执。`Base`、`DPI` 单独执行，WPF 分组为 `A`、`BCDEFGHIJKLMNO`、`PQ`、`R`、`RC`、`STU` 和 `VWXYZ`。本次没有启用 `DetailedTrace`，如需启用需在工具副本旁提供原 RC8.2 `observe82.py`。原始测试根只能使用新路径。没有取得授权样片时保留缺输入结果，不能用同名文件代替。原始 TRX、二进制、日志、测试库和图片不随报告分发。
