# RC8 逐文件异常恢复

第五候选 `311c220b` 的[八个自退场景](evidence/recovery/release05.json)与[全量 Core 子集](evidence/recovery/core-tests05.json)分别通过。前者验证原匹配复制链，后者含 18 项恢复、15 项发布安全、5 项客户工作区原子保存。新增客户所选源文件复制只具备[可核验重试](06_ORGANIZE_AND_NOTIFICATION.md)，没有获得可删除文件的恢复撤销权限。

## 第二候选与复验方法

**PASS，限定八个已定义的进程异常边界。** 使用正式Windows x64自包含包 `894aef8a29b983bef6a182fa30e0b476027dbc85` 解压后的Core与五个SQLite依赖，逐项核对发布清单。复用 [RC6进程自退工具](../rc6/evidence/recovery/Interruption.cs)，没有修改工具源码或产品；本轮[独立回放脚本](evidence/recovery/run-release.ps1)只以Release配置引用正式组件、检查退出边界并汇总。构建0错误0警告。

全部输入为新隔离目录生成的三个不同内容、各1MiB字节文件。故障仅调用该辅助进程自身 Environment.Exit，不枚举或终止任何外部进程，不访问摄影样张、用户工作文件、Eagle主库或客户数据。恢复每次用新的辅助进程。

|异常时点|真实自退码|恢复结果|
|---|---:|---|
|复制前|71|PASS|
|复制途中|72|PASS|
|临时写完|73|PASS|
|校验完成|76|PASS|
|正式文件发布，尚未记账|74|PASS|
|撤销日志写入后|75|PASS|
|完成记录写入后|77|PASS|
|发布后恢复，再次在记账时退出|74，然后77|第二次恢复PASS|

[完整脱敏回执](evidence/recovery/release02.json)包含每场景Core摘要、原任务身份、原片内容完整、所有正式输出校验、已有文件不变、SQLite完整性和外键、临时文件归属及预期边界检查。8/8场景所有checks为true，最终每场景3个可见成品、3条完成记录；普通恢复retryCount为1，再次中断恢复为2。复制前场景有一份刻意保留的无证明临时文件，按原检查保持完整，不误删。

这次未逐项列出UndoJournals内容，仅核验工具原有安全条件和完成记录；不能把它扩大成全部撤销权限场景重新通过。目标替换、原片变化、模拟磁盘已满等RC6专项保留原报告，未在此八场景中重新制造。实体断电、固件落盘、物理磁盘写满、exFAT、网络共享和全桌面在途归片退出仍未实测。没有放松已发布归属凭据、同一安全句柄、无覆盖发布或冲突保守处理策略。

复跑指定一个尚不存在的本机目录：

```powershell
& docs/architecture/rc8-workflow/evidence/recovery/run-release.ps1 -Release $release -Root $freshDirectory
```

`$release`含第二候选package.json和unpacked/GuangJing-x64，脚本先核对六个组件再构建；本次使用普通自包含组件，辅助宿主本身不是正式工作台。数据库、文件和原始日志只保留本机隔离运行根，Git只保存回放脚本与不含机器路径的结果。

## 第二轮完整 Core 测试中的补充场景

冻结版 [MatchedCopyRecoveryTests 18/18 与 FilePublicationSafetyTests 15/15](evidence/recovery/core-tests.json)实际通过。包含发布后补齐记账和撤销、再次恢复、相同内容的外来目标保留、改换原片或已完成目标、归属证据损坏、模拟磁盘已满和取消恢复。此处与进程退出 8 组分别统计，未对磁盘进行物理写满。跨库的重解析点创建测试有独立的权限失败，见[全量测试](10_PERFORMANCE_AND_REGRESSION.md)。

## 第三候选八场景复核

正式第三包 `95197d45c389fa1646640fc3bdf62864ac3637ac` 以全新 `recovery03` 再跑相同八场景，不覆盖第二包证据。复用相同回放脚本与RC6自退工具，构建0错误0警告，Core和五个SQLite依赖实际加载摘要全部与第三包一致。

[第三包完整回执](evidence/recovery/release03.json)中八个场景均PASS、所有checks为true，原片生成内容完整、已有目标不变、数据库完整性/外键通过、归属不明临时保全。每场景最终3个可见成品与3条完成记录；七个普通恢复retry1，恢复中再退出retry2。进程只自退，无外部进程终止。第二包及本节的物理断电、实体盘写满、介质兼容和撤销账本专项边界保持不变。


## 第四候选八场景复核

正式第四包 `dc96b27c1fdcc46e85fe0760115880e63cee28fe` 使用全新 `recovery04` 复用相同RC6自退工具与回放脚本，Core和五个SQLite依赖全部与发布清单相同，构建0错误0警告。[第四包回执](evidence/recovery/release04.json)八场景均PASS、所有checks为true，每例最终3个可见成品与3条完成记录；普通恢复retry1，恢复中再退出retry2。原始生成内容、已有目标、归属不明临时、数据库完整性与外键均保持安全。仅工具进程自退，没有终止工作台或其他进程。

物理掉电、实体盘写满、介质兼容、完整撤销账本专项与桌面在途归片退出仍未实测；不扩大上述八场景范围。全仓Core三类最终结果由主报告独立记录，未混入此八次计数。


## 第五候选八场景复核

正式第五包 `311c220b0759be854390d9c27ddaf1a89dfbf982` 在全新 `recovery05` 复用原RC6自退工具与回放脚本，Core和五个SQLite依赖全部绑定发布清单，构建0错误0警告。[第五包回执](evidence/recovery/release05.json)八场景均PASS、所有checks为true，各例3个可见成品与3条完成记录；普通恢复retry1、恢复中再退出retry2。原始生成内容、已有目标、归属不明临时、数据库完整性/外键均安全。仅工具进程自退，没有终止工作台或外部进程。

物理掉电、实体盘写满、介质兼容、完整撤销账本专项及桌面在途归片退出仍未实测；全仓Core三类最终结果由主报告独立记录，不混入此八次计数。
