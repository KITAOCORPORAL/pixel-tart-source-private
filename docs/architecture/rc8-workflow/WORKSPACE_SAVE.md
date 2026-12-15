# 客户选片工作区原子保存修复

## 实际交付

产品提交 `15bd998a`，只改 `SelectionWorkspaceStores.cs` 并新增独立Core真实文件测试 `Rc8SelectionWorkspaceAtomicTests.cs`。该修改保留原工作区格式。

- 所有同一规范化文件路径的 `JsonSelectionWorkspaceStore` 实例共享一个异步SemaphoreSlim，串行化完整读取与保存，避免同进程多实例在Windows原子覆写窗口读到丢失文件。字典用OrdinalIgnoreCase，保留少量路径与锁直到进程退出；没有扩大为全局单锁。
- 读取使用 `FileShare.Read | FileShare.Delete`。允许删除共享只是许可，不等于Windows一定允许对一直打开的外部文件句柄执行Move。
- 保存仍先写自己的随机临时文件，异步序列化和Flush后调用Flush(true)，最后保持原 `File.Move(...overwrite:true)` 原子发布，没有引入ReplaceFile、删除正式文件、重命名备份或降低ACL。
- 只对最后发布的Windows IOException/UnauthorizedAccessException、HResult低位5/32/33做最多8次尝试。短异步退避25/50/75/100/125/150/150ms，配置总等待675ms；每次前检查取消，Delay使用同CancellationToken。目录创建、序列化与Flush错误不重试。真正权限拒绝最终仍抛出原异常，不调整ACL或让失败显示成功。
- 失败只清理由本次CreateNew拥有的临时文件，正式原文件保留。保存未保证操作系统/文件系统之外的崩溃持久性；跨进程合并编辑冲突仍非此次修复范围。

## 三轮真实文件证据

|轮次|实际方案|结果|说明|
|---|---|---|---|
|[第一轮](evidence/client/workspace-round01.json)|FileShare.Delete + 有限Move重试|46/47 PASS|一直打开的外部delete-sharing读者仍触发AccessDenied，说明不能假设Delete共享一定可强制替换|
|[第二轮](evidence/client/workspace-round02.json)|临时File.Replace实验|46/47 PASS|两个实例并发读取遇到FileNotFound；该实验完整移除，未提交成产品|
|[最终第三轮](evidence/client/workspace-round03.json)|原Move + 每路径共享gate + 有限退避|47/47 PASS|5项新增与42项既有回归全通过，无跳过|

没有删掉旧有效断言。新增外部delete-sharing测试按实际操作系统合同核对：允许失败时必须是低位5/32/33且原文件逐字节不变、旧句柄仍读旧完整快照、无临时残留；释放外部句柄后再次保存必须成功。没有为满足错误的强制替换预期而选择危险的替换方案。

五项新增分别覆盖真实拒删除读锁释放后成功；始终持锁至有限失败仍保原；退避取消保原；外部delete-sharing阻断不触发不安全fallback；两实例40轮读取与保存完整JSON且最终版本正确。既有回归覆盖在线选片V1、项目身份持久化、代理安全及源文件归片。

第三候选以[包内服务复验](evidence/client/packaged-service03.json)四次均通过。第五候选 `311c220b` 的[解压服务](evidence/client/packaged-service05.json)另做三次新目录复验，全部通过。最初拒绝写入时占用者未知。复验不能排除外部长期锁定，程序在退避用尽后仍须报错，保留原数据。
