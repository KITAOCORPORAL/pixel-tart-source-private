# 普通窗口收片异常补验

独立新建摄影项目、监控目录、图库和策划，不继承或修改此前任何验收/用户项目。输入1张640×480合成JPEG，不是真实RAW；工作bench原有工具生成。产品通过正常UI入口操作，Windows私有非输入desktop，不切换用户桌面，不打开浏览器/资源管理器，不使用Computer Use。不改产品或正式tests。

中间版 `root/panel01/app` 实跑5个阶段全部通过，绑定EXE SHA `3f27627a4ec2bc474b3794c5c55e8cdbb5bf153685e87cd74bf1b53f9255ed04`。原始case为全新 `root/intake-probe01`，脱敏核验见 [PROBE01_VERIFIED.json](PROBE01_VERIFIED.json)。

**正式包已独立完整重跑**：源码 `3e16dd8c5065de0ae24c9664cbb08f8d80af23b5`，EXE SHA `be0d51a2795b8fab876eff868d7ed59a30b7c7a9651ca09ce695ac4961213e62`，产品版本自带相同提交；Core SHA `960fdb64dc8adaeed2ce1cac130ef7e656456d54a5a92aa6c99c3b0d53475c16`。新case `root/intake-final01`，同样5/5普通UI阶段、12/12持久化检查通过，见 [FINAL01_VERIFIED.json](FINAL01_VERIFIED.json)，与package.json发布EXE摘要匹配。

1. 普通入口创建项目、索引、保存；不打开图库、不建策划或分镜。
2. 选择该项目启动看守，复制新合成JPEG到新watch目录；收片核验显示“收到1、已入库0、待入库1、未分配1”，图库离线说明和重试禁用均实际检查。
3. 停止watch，普通入口新建IntakeQA图库，回核验单张重试；变为“已入库1、未分配1”，重试随后禁用。
4. 新建同项目策划及1个分镜，核验中手动指定；变为“未分配0”，重复刷新后未增加照片，重试仍禁用。
5. 普通关闭按钮退出，exit0，无强制结束。

只读SQLite/JSON核验12/12：1项目、1receipt、1Ready bridge、1Ready idempotent operation、1library asset；bridge/asset/source SHA一致，原合成源未变；冻结收片context的CurrentShotId和DiscoveryLibraryId始终null，手调另增唯一correction从PreviousShotId=null→后建ShotId，保持原始历史。中央库和图库integrity/foreign key检查通过。没有为了通过直接写库或给产品隐藏业务命令。

`WindowCapture` observer仅复制普通窗口渲染截图，业务动作通过UIA可见控件；截图目视核对项目、状态、分镜和说明完整，无截断/遮挡。原截图含本机隔离case路径仅保留artifacts，不复制到Git；未上传真实照片。检测依据不限截图，而是可见状态断言及真实持久化计数。没有测不同步磁盘、源丢失、权限故障、多张并发、真实RAW或真正重复点击入库，因为已入库retry正常被禁用；“无重复”覆盖这一单张重试/刷新/手调链路。

## 正式包看守运行中正常关闭及重启

另建完全独立case `root/intake-watch-final01`，同一正式包5/5普通UI阶段、11/11核对通过，见 [WATCH_FINAL01_VERIFIED.json](WATCH_FINAL01_VERIFIED.json)。无图库、无策划分镜，watcher已收到一张稳定合成JPEG，核验1待入库/1未分配；**不按停止看守**，通过普通关闭按钮退出，实测3378.4002ms、exit0。随后启动同一正式EXE，UI选择该隔离项目，刷新仍显示1待入库/1未分配、retry禁用；再普通关闭exit0。

只读核库：仅1会话且Stopped/StoppedAtUtc已保存，1项目/1收片；冻结shot/library仍null；0bridge/0operation/无图库目录，未自动导入或遗失记录；源SHA不变、数据库完整性通过。两次不同PID、相同EXE摘要，记录两次正常launch。不是强杀或崩溃重启；**关闭时照片已稳定收到、watcher仍运行，未覆盖大文件写入或入库事务中途关闭**。无需“模拟完成”替代实际退出。

截图仅留本机artifacts，没有复制入Git。已实际查看正式`intake-final01/04-manual-assigned.png`和`intake-watch-final01/watch-reopened-pending.png`，确认说明、项目、状态、手调历史完整可见。可同时核`intake-final01/02-no-library.png`、`03-retry-filed.png`。UI本机截图时间依运行机时区，JSON启动时间保留UTC，不能将截图时刻换算为产品构建日期。

复跑：`run.ps1 -Case <从未存在的新隔离根> -Product <普通EXE>`；看守关闭重启加`-WatchClose`。新建同名`-tools`兄弟目录，TEMP及全部构建写新工具根；复用既有只读workbench/desktop/Keys/observer源。完成后 `python verify.py --case <新根> --output <脱敏结果JSON>`，看守分支加`--watch-close`。中间回执不覆盖、正式两次新case，src/tests全程只读。
