# RC6 逐文件异常恢复

## 实际改动

RC5 在第二张正式文件发布后、撤销及完成记录写入前退出，重开会遇到 `CheckpointInvalid`。RC6 为带摘要的安全复制增加逐文件发布凭据，复用 `TaskSteps` 的负序号，不新增数据库或迁移。原整批归片清单及既有 `OperationItems`、`UndoJournals` 保留。

状态依次为 Pending（待处理）、Copying（已创建临时文件）、TemporaryWritten（临时写完）、Verified（内容通过校验）、Published（正式名发布）、Journaled（撤销写完）、Recorded（完成记账）。无法证明身份时保留文件，任务报告需人工核对的原因，不覆盖同名文件或另编号回避冲突。

临时名在创建前登记；创建后登记 Windows 卷与 128 位文件 ID、原片身份、原任务/计划/项/序号、原片及目标路径、长度。随机 256 位归属令牌写入该临时文件的 NTFS 命名流，随同目录重命名保留。Verified 凭据包含 SHA-256，使用 `synchronous=FULL` 的独立 SQLite 写连接提交后才发布。普通数据库连接仍沿用既有 WAL 策略。

恢复先核验完整清单，再逐项核对成品。只有文件 ID、归属令牌、任务和计划身份、长度与摘要全部一致时，才在一个 SQLite 事务中补齐确定 ID 的撤销记录和完成记录；重复恢复不增加撤销记录。已完成成品也校验归属。完成项允许原盘离线，未完成项核对来源文件 ID、修改时间、长度及内容摘要。已变原片拒绝自动继续。

撤销新增凭据的输出时，在同一拒绝外部写入/替换的 Windows 文件句柄上检查身份与完整摘要，并通过该句柄标记删除，避免路径在核对后被替换。摘要相同的外来文件也不能获得自动删除权限。旧撤销记录仍按原行为读取，未借机改写历史记录。

仅清理本任务登记且文件 ID、随机令牌均一致的临时文件。恰好在创建临时文件、尚未登记身份时退出，可能留下一个零字节临时文件；由于无法证明归属，保留它而继续新复制。不按扩展名批量删除。

## 文件系统与兼容边界

NTFS 命名流或文件 ID 不受支持、令牌写入失败时，正常复制仍继续并写完整操作日志。缺少令牌的未记账同名成品不会自动接管；相应新撤销记录保守拒绝自动删除。已完整记账但无命名流的复制仍可核验内容及续传后续文件。exFAT、网络共享、实体断电及磁盘固件持久化没有实机验证，不能将进程退出结果扩大到断电保证。文件 ID 可重用，不能单独作为所有权证明；令牌也不是防御有意篡改数据库/文件流的安全边界。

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

复跑入口为 `evidence/recovery/Interruption.csproj`，传入含 Core/BCL/SQLite 引用的 `ProductDir`，按 `prepare <stage> <new-directory>`、`recover <stage> <same-directory>` 运行；恢复再次中断用 `recover-crash published`。生产器不会查找或终止任何外部 PID。原始 TRX 和数据库仅留本机，提交的摘要不含用户照片或机器路径。

## 研究与自主决策

- Syncthing `f685b987280a4f07578ace610671947b80dd022d`，MPL-2.0，[folder_sendrecv.go](https://github.com/syncthing/syncthing/blob/f685b987280a4f07578ace610671947b80dd022d/lib/model/folder_sendrecv.go) 的 `renameFile`、临时文件完成及 `osutil.RenameOrCopy` 调用：采用“临时写入、校验、完成后更新索引”的思想，没有复制代码。其同步数据库和块模型不适用于本项目撤销权限，独立实现任务归属。
- SQLite `1b550c8d96f2df562a7a8665a384abe6645b2c6d`（public domain）；[原子提交](https://www.sqlite.org/atomiccommit.html)、[WAL synchronous](https://www.sqlite.org/pragma.html#pragma_synchronous)：数据库原子提交不能包住跨文件重命名，因此使用发布前日志与幂等修复，未声称跨文件系统事务。
- .NET runtime `1bc4b2f357c793b560d5d391fb9cd9685e391f35`，MIT，[Windows FileSystem](https://github.com/dotnet/runtime/blob/1bc4b2f357c793b560d5d391fb9cd9685e391f35/src/libraries/System.Private.CoreLib/src/System/IO/FileSystem.Windows.cs)：沿用 BCL 无覆盖 Move、CreateNew、Flush(true)，没有引入第三方运行库。
- Microsoft [文件流](https://learn.microsoft.com/en-us/windows/win32/fileio/file-streams)、[GetFileInformationByHandleEx](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getfileinformationbyhandleex)、[SetFileInformationByHandle](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-setfileinformationbyhandle)：卷/文件 ID 与命名流均有平台局限，不能只凭同内容或文件 ID 给删除授权。

回滚：保留任务库及所有源/输出/临时文件，用 RC5 打开测试前副本。没有 schema 迁移；RC5 不识别新发布凭据，因此不要让旧版撤销唯一 RC6 工程。新负序号凭据可留存，不需删除。
