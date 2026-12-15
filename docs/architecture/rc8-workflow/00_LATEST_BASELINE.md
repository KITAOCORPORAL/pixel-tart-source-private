# 光镜 RC8 工作流版 · 基线与复核路线

**PARTIAL，Windows 原生候选。** 本轮在工作台、素材库、暗室、选片服务及工具箱现有工程中开发。发布包固定为 `311c220b0759be854390d9c27ddaf1a89dfbf982`，最后两项产品改动修复了图库数据库打开失败及选片任务退出时资源释放不完整的问题。其后文档和验收记录独立提交，不能用报告提交的 SHA 代替二进制版本。

## 从哪一版继续

- 核对本机工作树、未提交目录、工作树清单和远端分支。初查 160 个远端头，新增公司线 `color/guangjing-rc7-company`。当时未发现 `integration/guangjing-rc7-home` 或已有 RC8 工作流分支。公司验收 `824a4e6e447ae5dd439441249842b4913895798d` 包含公司产品 `9dd1d00a40b2ee4a6f9215174c320ad06b995873`，两者 `src`、`tests` 无差异。
- 本机 RC6 `4ed2a1eee263026bd9b0167f7ed76dd2997fc707` 与公司验收提交的左右独有提交数为 0、49。沿用已经合入的 RC6 恢复、缓存、节点设计和 RC7 PV8。没有回退到 RC5 重做已交付的恢复功能。
- 从公司验收提交创建独立工作树及 `integration/guangjing-rc8-workflow`。保留原工作树中 4 个未跟踪历史目录、旧工作树、旧桌面入口和既有资料。没有清理、重置或改写其他分支。
- [按提交查看](evidence/commits.tsv)列出从基线到冻结版的 39 次提交。[产品与测试文件](evidence/source-changes.tsv)可用 `git diff --name-status 824a4e6e 311c220b -- src tests RAWSelectionAssistant.sln` 重建。`src` 89 个文件，新增 2343 行、删除 191 行，测试工程和测试文件 24 个（新增 1502 行、删除 4 行），另有解决方案接线。

## 验收边界

原生桌面、受控 WPF 控件、真实 HTTP 与生产组件回放、普通桌面快捷方式、微信协议测试单独记录。家庭机为 i7-14700KF、68,482,347,008 字节可见内存、RTX 5060 Ti 16 GB（驱动 610.88）、.NET SDK 10.0.401。家庭使用已授权 A330/A550 隔离副本。没有用旧 A7 IV 结果替代当前样片，没有连接真实相机、真实客户、正式微信账号或可写的 Eagle 主库。

[RC5 流程](../rc5/01_RC5_WORKFLOW.md) · [RC6 归属恢复](../rc6/01_RECOVERY.md) · [RC6 预览](../rc6/02_PREVIEW_AND_CACHE.md) · [RC6 节点矩阵](../rc6/NODES.md) · [RC7 引擎](../rc7-company/01_ENGINE_AUDIT.md) · [公司全量测试](../rc7-company/09_TEST_RESULTS.md)。

## 阅读及回退

先看[模块现状](01_EXISTING_MODULE_AUDIT.md)、[项目与照片身份](02_PROJECT_AND_ASSET_IDENTITY.md)、[同项目实证](11_END_TO_END_ACCEPTANCE.md)、[全量测试](10_PERFORMANCE_AND_REGRESSION.md)和[交付结果](12_RELEASE_RESULTS.md)。PASS 仅覆盖指定条件，PARTIAL 表示有已知缺口，FAIL 保留原断言或观察到的失败，UNVERIFIED 表示没有可采信的本轮实测。

回退时先正常关闭，保留独立 RC8 工作区、素材库容器、原片、暗室文件及对应的服务目录整套副本。直接用原入口打开原工作区。历史客户端不维护新版确认历史和派生记录，不能把唯一 RC8 工作区交给旧版回写。若需回退代码，从基线另建隔离分支或逆序撤回对应功能提交，避免更改已发布提交历史。
