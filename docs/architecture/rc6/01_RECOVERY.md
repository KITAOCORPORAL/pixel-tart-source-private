# RC6 逐文件异常恢复

## 交付包复验

**PASS**。以第七包 `6d133e28` 解压后的正式 Core 重新执行[八个隔离退出场景](evidence/recovery/packaged07-hard-exit-results.json)。8/8 恢复回原任务，逐次检查三个成品、原件完整、已有目标保全、数据库和完成记录。该组摘要没有单独列出撤销凭据，撤销权限另有下文的专项测试。发布后再次在恢复中退出的场景，第二次恢复仍只产生三条完成记录。第六包 `a26b2d37` [同组 8/8](evidence/recovery/packaged06-hard-exit-results.json)。分别核对[第六包](evidence/package06.json)和[第七包](evidence/package.json)清单的 Core 摘要。运行 `python -B docs/architecture/rc6/evidence/verify-recovery.py` 可复核历次九组回执及两轮专项，不能代替重新制造异常。原 52 项锁定句柄专项属于第五包开发期。

适用范围是本轮新建且有足够归属凭据的任务。保留 RC5 旧中断现场的人工核对要求。第七包的八个场景验证独立进程中途退出。模拟磁盘已满见前期专项，未拔掉电源或写满物理磁盘。

## 实际改动

RC5 在第二张正式文件发布后、撤销及完成记录写入前退出，重开会遇到 `CheckpointInvalid`。RC6 为带摘要的安全复制增加逐文件发布凭据，复用 `TaskSteps` 的负序号，不新增数据库或迁移。原整批归片清单及既有 `OperationItems`、`UndoJournals` 保留。

状态依次为 Pending（待处理）、Copying（已创建临时文件）、TemporaryWritten（临时写完）、Verified（内容通过校验）、Published（正式名发布）、Journaled（撤销写完）、Recorded（完成记账）。无法证明身份时保留文件，任务报告需人工核对的原因，不覆盖同名文件或另编号回避冲突。

临时名在创建前登记；创建后登记 Windows 卷与 128 位文件 ID、原片身份、原任务/计划/项/序号、原片及目标路径、长度。随机 256 位归属令牌写入该临时文件的 NTFS 命名流，随同目录重命名保留。Verified 凭据包含 SHA-256，使用 `synchronous=FULL` 的独立 SQLite 写连接提交后才发布。普通数据库连接仍沿用既有 WAL 策略。

恢复先核验完整清单，再逐项核对成品。只有文件 ID、归属令牌、任务和计划身份、长度与摘要全部一致时，才在一个 SQLite 事务中补齐确定 ID 的撤销记录和完成记录；重复恢复不增加撤销记录。已完成成品也校验归属。完成项允许原盘离线，未完成项核对来源文件 ID、修改时间、长度及内容摘要。已变原片拒绝自动继续。

撤销新增凭据的输出时，在同一拒绝外部写入/替换的 Windows 文件句柄上检查身份与完整摘要，并通过该句柄标记删除，避免路径在核对后被替换。摘要相同的外来文件也不能获得自动删除权限。旧撤销记录仍按原行为读取，未借机改写历史记录。

仅清理本任务登记且文件 ID、随机令牌均一致的临时文件。恰好在创建临时文件、尚未登记身份时退出，可能留下一个零字节临时文件；由于无法证明归属，保留它而继续新复制。不按扩展名批量删除。

## 文件系统与兼容边界

第五包之前，NTFS命名流或文件ID不支持时复制沿原路径继续。第五包现在区分：没有可靠文件ID、非Windows x64、无法取得安全句柄或不支持句柄无覆盖重命名时，已跟踪的归片复制在发布前停止，保留原件及无法证明可删的临时文件；不退回不安全路径发布。仅缺ADS时，只要本次仍有可靠ID及同一防写/防替换句柄，允许最终完整核验后发布。缺少令牌的未记账同名成品不会自动接管，相应新撤销保守拒绝删除；已完整记账但无命名流的复制仍可核验内容并续传后项。exFAT和网络共享未实机验证，不能把能力模拟当成介质兼容认证。实体断电及磁盘固件持久化也未验证；文件ID可重用不能单独授权历史恢复，令牌不是防御主动篡改数据库/文件流的安全边界。

RC5 旧中断现场没有预发布凭据，继续保留冲突，不事后仅凭摘要接管。人工核对仍通过任务错误说明及原片/目标定位处理；没有新增“一键强行认领”入口。

## 验证

[45 项专项](evidence/recovery/test-results.json)全部通过，覆盖原复制、移动、取消、撤销和恢复回归，以及新增：发布后未记账、撤销后未完成、已完成再恢复、相同内容但外来文件、已完成输出被替换、原片同内容换身份、归属令牌缺失、凭据令牌被写成空值。临时文件名在校验期间被替换的竞争场景也拒绝删除外来文件，清理有归属凭据的临时文件使用同一核验句柄；已登记但无法证明归属的临时文件保留待核对。磁盘写满使用隔离抛出 `ERROR_DISK_FULL` 的文件校验器，确认原件完整、不出现正式成品、无撤销权限且重试成功；没有写满物理磁盘。

[8 组独立进程退出](evidence/recovery/hard-exit-results.json)使用真实 Core、SQLite 与三份各 1 MiB 的确定性字节流，文件后缀 JPG，不解码照片，不终止桌面软件或其他进程。均从 Running 识别 Interrupted，原任务完成 3 项，来源与已有成品摘要/创建及修改时间保持不变，SQLite 完整及外键检查通过。

| 自退位置 | 退出码 | 正式成品恢复 | 结果 |
|---|---:|---|---|
| 复制前、临时身份尚未登记 | 71 | 1 → 3 | PASS；无法证明归属的零字节临时文件保留 |
| 复制开始后 | 72 | 1 → 3 | PASS；自有临时清零 |
| 临时文件写完 | 73 | 1 → 3 | PASS；自有临时清零 |
| 摘要计算完成、尚未发布 | 76 | 1 → 3 | PASS；自有临时清零 |
| 已发布、尚未写撤销 | 74 | 2 → 3 | PASS；RC5 此处自动恢复 FAIL |
| 撤销日志写入后 | 75 | 2 → 3 | PASS；不重复生成撤销 |
| 完成记录写入后 | 77 | 2 → 3 | PASS |
| 发布中断后，恢复补账再次自退 | 74、77 | 2 → 3 | PASS；第二次重开重试次数 2 |

首次验证使用 Debug Core；源码冻结 `c74f684ea7e12d37907f2731048045b07917e66d` 后，另在全新目录针对 [Release Core](evidence/recovery/release-hard-exit-results.json) 重跑 8 场景全部通过。该 Core 来自独立 UiReview 构建，不是普通窗口工作流验收。最初两个新测试错误地假设 Completed 可以再次 Retry，另两项暴露删除句柄与命名流共享模式不兼容，已修复并原样保留有效断言。旧七场景诊断中两处验证器边界判断有误，已修正生产器后在全新目录重跑；失败日志保留本机 artifacts，未用旧结果拼接通过。

随后针对正式候选 ZIP 解压目录的 Core 再以新目录复跑，[打包组件结果](evidence/recovery/packaged-hard-exit-results.json) 8/8 通过，证据绑定该 DLL SHA-256。仍为独立辅助进程故障注入，不是普通窗口退出或实际断电。

第二候选源码 `da9c74eb6ed371115d75d21ec159b025efc4a034`，对其正式解压包独立重跑，[第二包结果](evidence/recovery/packaged02-hard-exit-results.json) 8/8 通过。保留第一包及调试各组证据，没有用不同包结果拼接一次通过。

第三候选源码 `d682de87f7ec42b19043eabb75cc80a892d57f9e`，以全新目录针对第三正式解压包 Core 再跑相同8场景，[第三包结果](evidence/recovery/packaged03-hard-exit-results.json) 8/8通过。源与已有成品、数据库完整性、原任务身份及恢复重试次数均核对通过。仍没有实际断电、实体磁盘写满或普通窗口异常退出结论。

第四候选源码 `117c79ce34c0bf00c3658062fb7b71abf80da38b`，核对正式包清单后，在独立新目录以其解压Core复跑，[第四包结果](evidence/recovery/packaged04-hard-exit-results.json) 8/8通过。沿用同一8场景与完整保护条件，前各组记录保留，不把正常复制或合成异常回归说成实机掉电保证。

## 第五包：锁定句柄核验与发布

最终只读审计发现第四包摘要核验结束后到按路径 `File.Move` 之间存在临时名被外部替换的竞争窗口；此前替换测试在注入后主动抛异常，只证明安全清理，不能证明成功发布没有该窗口。第五包提交 `ab0c8983d8c87851010f5ab9c61cf5d01846a5da` 修正已跟踪复制：以同一READ|DELETE、仅共享读取的Windows句柄核对文件ID、ADS归属（已具备时必须仍在）、最终长度、修改时间及完整SHA-256，再通过 `SetFileInformationByHandle(FileRenameInfo)` 无覆盖发布。核验到发布期间其它进程无法写入或替换该文件；目标目录句柄允许读写共享但拒绝删除共享。未跟踪的通用复制/移动路径没有借机改造。

结构与API依据实际读取的[官方文档摘要](evidence/recovery/win32-handle-references.json)。Windows x64缓冲按24+UTF16文件名字节全零分配，FileNameLength仍为实际字节数、ReplaceIfExists=false，保留末尾零；目标目录先由句柄解析正式Windows路径，兼容本环境路径映射。若句柄或安全能力失败，停止而不覆盖。损坏的带所有权撤销JSON现在拒绝该项并继续其它项，不中断整批，也不给损坏项删除权限。

[新增及原有专项](evidence/recovery/pre05-handle-tests.json)最终52/52通过，包括校验后同内容外来文件、改内容外来文件、原位改写、同内容重写/mtime改变、归属流移除、无ADS能力模拟、损坏撤销JSON继续其它项。原“替换临时名后抛异常”断言保留。无ADS模拟使用隔离文件的真实ID和句柄发布，不宣称真正exFAT实测。注入期间原件始终完整，拒绝项无成品/无撤销；外来文件不被清理。

开发失败过程如实保留：首轮31通过/20失败，目标路径直接交Win32无法正确处理；改为句柄解析后48/3、窄组1/5，仍出现Win32 123及恢复后续失败。目录相对句柄方案31/20也失败。回到正式目录路径并为FILE_RENAME_INFO全零缓冲补足24+文件名长度尾零后51/51通过，加入无ADS能力模拟再52/52通过。失败TRX摘要与计数均保留，不合并不同轮次抵消失败。该过程没有放宽产品断言或删掉失败用例。

第五正式包清单与源码核对后，以全新目录重跑[第五包8场景](evidence/recovery/packaged05-hard-exit-results.json)，8/8通过，包括恢复过程中再次退出；原任务、源/成品、数据库完整性及重复恢复均通过。仍是独立辅助进程、合成字节流，不能称物理断电验收。

复跑入口为 `evidence/recovery/Interruption.csproj`，传入含 Core/BCL/SQLite 引用的 `ProductDir`，按 `prepare <stage> <new-directory>`、`recover <stage> <same-directory>` 运行；恢复再次中断用 `recover-crash published`。生产器不会查找或终止任何外部 PID。原始 TRX 和数据库仅留本机，提交的摘要不含用户照片或机器路径。

## 研究与自主决策

- Syncthing `f685b987280a4f07578ace610671947b80dd022d`，MPL-2.0，[folder_sendrecv.go](https://github.com/syncthing/syncthing/blob/f685b987280a4f07578ace610671947b80dd022d/lib/model/folder_sendrecv.go) 的 `renameFile`、临时文件完成及 `osutil.RenameOrCopy` 调用：采用“临时写入、校验、完成后更新索引”的思想，没有复制代码。其同步数据库和块模型不适用于本项目撤销权限，独立实现任务归属。
- SQLite `1b550c8d96f2df562a7a8665a384abe6645b2c6d`（public domain）；[原子提交](https://www.sqlite.org/atomiccommit.html)、[WAL synchronous](https://www.sqlite.org/pragma.html#pragma_synchronous)：数据库原子提交不能包住跨文件重命名，因此使用发布前日志与幂等修复，未声称跨文件系统事务。
- .NET runtime `1bc4b2f357c793b560d5d391fb9cd9685e391f35`，MIT，[Windows FileSystem](https://github.com/dotnet/runtime/blob/1bc4b2f357c793b560d5d391fb9cd9685e391f35/src/libraries/System.Private.CoreLib/src/System/IO/FileSystem.Windows.cs)：沿用 BCL 无覆盖 Move、CreateNew、Flush(true)，没有引入第三方运行库。
- Microsoft [文件流](https://learn.microsoft.com/en-us/windows/win32/fileio/file-streams)、[GetFileInformationByHandleEx](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getfileinformationbyhandleex)、[SetFileInformationByHandle](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-setfileinformationbyhandle)：卷/文件 ID 与命名流均有平台局限，不能只凭同内容或文件 ID 给删除授权。

回滚：保留任务库及所有源/输出/临时文件，用 RC5 打开测试前副本。没有 schema 迁移；RC5 不识别新发布凭据，因此不要让旧版撤销唯一 RC6 工程。新负序号凭据可留存，不需删除。
