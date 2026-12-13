# RC5：冻结送选照片定位原始 RAW

## 根因与修复

RC4 的 `OnlineSelectionProjectViewModel.SyncResultsAsync` 将 `SelectionAsset.LocalSourcePath` 交给旧匹配器。暗室送选的此路径是已冻结 TIFF，旧服务过滤非 RAW 后候选为零，所以已选项 `NotFound`，未选项 `NotSelected`。后者本来就是正常状态。

本轮保留原服务旧合同供历史调用；普通产品已锁定确认使用新重载，以 `SelectionProject.WorkflowProjectId`、ImageId、冻结导出回执的 StudioTargetId / LibraryId / AssetId / SourceHash / EditVersionId / ProcessingVersion / OutputHash 验证。文件名不用于自动关联。新送选回执仅本机增加原始路径提示，仍须 SHA-256 匹配。

`SelectionAsset.RawSource` 保存在现有本机 workspace.json，不创建第二份确认权威。显式定位只增加 ConfirmedPath，重启、同步、复制每次重新核验冻结画面、回执和原片内容。旧 RC4 回执没有原始路径提示时，可用当前暗室照片路径及归片索引定位。改名/移动后的文件可重新扫描或点击逐张定位；同摘要多路径显示 Conflict，必须明确选择。

## 正常产品入口

在线选片 → 交付结果：

- `OnlineSyncWorkflow`：同步归片，逐张显示核验结果。
- `OnlineVerifyRaw`：重新核验当前原片索引与已持久定位。
- `OnlineLocateRaw`：选择此张原始 RAW；不同摘要拒绝，并保留旧确认。
- `OnlineCopySelectedRaw`：选择隔离交付目录，复制客户确认的 RAW。

公开验证入口：`RefreshRawSourcesAsync`、`LocateRawSourceAsync(imageId,path)`、`CopySelectedRawAsync(destination)`。定位同项目同 TargetId 时更新当前暗室原片路径并保存工作文件，不改主版本、编辑列表或客户冻结版本；暗室忙时保存选片定位并明确要求结束后重新定位工作文件。

复制先检查全部客户已选项；任何 NotFound/Conflict 不开始复制。每个源采用 `FileShare.Read` 的同一只读句柄，校验源摘要后复制至本次拥有的 CreateNew 临时文件，Flush(true)、副本摘要核验后无覆盖 Move。输出隔离至相册/确认版本与修订/ImageId。重试仅接受已存在且摘要相同的副本；不同内容拒绝覆盖。取消保留已完成文件，清理本次未完成临时文件；不删除或移动原片。

客户确认同步现在只改 `ConfirmedCustomerVersion`；摄影师 `IsSelected` 保持原样。回执已验证时按 TargetId 定位，不再额外要求旧文件名相同，支持同名倒序及原片改名。客户导出仍使用现有独立冻结版本路径，不退回当前主版本。

## 真实验证

- PASS：Release 构建 0 错误（现有 10 警告），首次完整构建 19.37 秒；无性能改善声明。
- PASS：核心 41/41（新增身份合同5项 + 既有 OnlineSelectionV1 36项），188 ms。
- PASS：普通导出回执兼容补充后核心42/42，257 ms；普通导出TIFF仍可导入，缺冻结身份时明确NotFound，不假配原片。
- PASS：WPF 18/18（新增公开API持久化1项 + 既有确认与在线选片17项），548 ms。
- 首轮核心 1 FAIL / 40 PASS：测试夹具 Windows `/` 与 `\` 路径文字不一致；规范夹具完整路径后 41/41，不放宽匹配条件。
- 覆盖：同名异内容倒序；移动改名；同路径内容替换；离线/上线；同摘要多候选人工定位；JSON重新加载；确认版本ID保存；重复复制；已有异内容拒绝覆盖；取消前无输出；冻结 TIFF 改变；跨项目回执拒绝；摄影师勾选独立。
- `TESTS.json` 为脱敏测试逐项回执。原始 TRX 和构建输出位于本机 `artifacts/gj-rc5/raw/`，不提交原片、工作区、账户或邀请。
- 普通 Windows 完整同名真实 RAW 送选/HTTP JPEG/复制/导出/重开：等待最终候选版独立验收；组件测试不能替代普通窗口。
- 中间普通包4e9e00e6已完整完成上述流程并独立RGB16全像素验证，见 ../delivery/SUMMARY.md；后续正式新包仍须源绑定重跑。

## 外部依据与许可

2026-12-13 本轮实际通过 PowerShell HTTPS 请求取得两份微软官方资料，均 HTTP 200：

- https://learn.microsoft.com/en-us/dotnet/api/system.io.fileshare?view=net-8.0 ：FileShare.Read 只允许其他读句柄，复制期间拒绝写/删除；不把先前路径检查当作后续文件内容证明。
- https://learn.microsoft.com/en-us/dotnet/api/system.io.file.move?view=net-8.0 ：Move 的 overwrite=false 保护已有文件；跨卷 Move 有复制/删除语义，因此暂存和发布放同一目录，不声称任何任意存储都具备断电事务性。

沿用现有 .NET BCL（dotnet/runtime MIT）；仅依据公开API设计，不复制第三方实现，不新增依赖。SHA-256 是原片内容证明，项目/Target/编辑版本仍按现有身份绑定；不将摘要等同全部业务身份。

## 局限与回滚

不自动扫描整台电脑/离线硬盘；重新扫描已有项目来源或显式定位。素材库外部权威路径不自动改写；更新的是当前暗室工作文件引用。批量复制按张提交，取消或磁盘失败允许保留已核验成功的前序文件，重试复用相同内容。没有降低画质、改变像素、数据库迁移或删除原片。回滚使用独立本轮功能提交的 revert；新增 JSON 字段兼容旧快照读取，客户冻结版本沿用原合同。
