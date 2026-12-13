# 项目概览 SQL 与隔离恢复复核

RC4 `03f2d050`，SQLite 3.53.3。使用解压包中的 `Microsoft.Data.Sqlite` 和 `e_sqlite3.dll`，由 [run.ps1](run.ps1) 验证发布清单中的五项哈希。[Program.cs](Program.cs)只读打开已退出的合成双镜头项目，执行 `BackupDatabase` 到内存，再从备份恢复到第二份内存库。后续造数和统计只在内存中运行。没有对原始工作区或产品库执行 DDL、修复、覆盖或 ANALYZE。

- **PASS** 主库 `SchemaInfo` 9 和图库 `AssetLibrarySchemaInfo` 7。两库的原始库、备份、恢复三份各自完整性 `ok`，外键违规 0，原文件摘要不变，主库两项接收、图库两项素材。版本取迁移表，文件名中的 v16 与 `PRAGMA user_version` 都不能代替实际版本号。
- **PASS** 从 `IdentityBridgeRepository.cs::ListReadyCaptureLinksAsync` 提取当前查询。两条 Ready 关系不同，分别有唯一的 `BookingAssetLinks`，不存在的项目返回空。加入其他 1000 个项目共 30000 条合成 Ready 关系后，查询返回的本项目两项完整 GUID 组合始终相同。新增关系为主库 SQL 的合成负载，未在外部库建立三万张照片。
- **PARTIAL** [保留查询计划顺序的第二场](ordered-plan.json)两条数据时 0.0099 ms，加入其他项目后 7.7843 ms。此时先通过 `IX_TetherAssetLibraryLinks_State` 搜索 Ready，再逐条查 `TetherAssets` 主键。内存副本上执行 ANALYZE 本身 10.74 ms，统计信息存在后先用 `IX_TetherAssets_ProjectId` 选择项目，再查关联主键，查询中位 0.0136 ms。每场预热 2 次，取 11 次中位。计时限同一已打开的内存连接，含命令、枚举、GUID 转换与结果排序，不含 WPF、连接初始化和磁盘。
- [初场](RESULT.json)计时为 0.0123、6.9753 和 0.0122 ms。初场将计划行与结果一并排序，索引名称可用，不能据初场判断循环顺序。复测只修复工具输出顺序。以上均不计入产品优化收益，没有把分析操作放入启动或打开概览。

`Microsoft.Data.Sqlite` 的异步方法可能同步执行。即便源码按项目筛选、已有索引、使用 await，也不能预设主线程没有数据库开销。后续需同时测不同项目数据分布、冷盘、现场写入锁和取消，再评估维护统计的时机。本次未做异常断电、热库 WAL 替换、同一用户库的跨进程恢复或生产迁移。

官方资料已通过 HTTP 核对，包括 [EXPLAIN QUERY PLAN](https://sqlite.org/eqp.html) 的嵌套顺序、[统计信息与 PRAGMA optimize](https://sqlite.org/lang_analyze.html)、[Microsoft.Data.Sqlite 备份](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/backup)和[同步执行边界](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async)。本机保留 4 份网页快照，[下载摘要](references.json)与早期 13 项开源调研单独计数。

从仓库根执行 `& docs/architecture/20261213/evidence/database/run.ps1 -Artifacts <本机证据根> -RunRoot <全新输出目录>`。需要对应的合成场次、解压包与 .NET 10 SDK，脚本拒绝覆盖旧报告。
