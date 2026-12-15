# RC8 客户确认、通知与归片

## 当前代码

`OnlineSelectionCustomerMonitor` 复用已配置的HTTP适配器与 `JsonSelectionWorkspaceStore`，默认每15秒串行读回发布/选片/已确认相册。服务不可用时不清除本地确认，保留数据并稍后重试；未收到有效冻结回执不报客户已确认。启动在普通App组合根显式接入，正常关窗先取消并等待本作用域请求退栈。没有后台自动启动服务。

确认验证要求相册GUID、选择版本、递增revision、完整照片GUID集合及锁定时间匹配。网络返回后再次核对当前provider版本，拒绝旧代次覆盖新版本。保存与普通选片页面共用每工作区写门，保留历史确认。通知使用已有SQLite `NotificationCenter`，稳定消息ID由相册GUID+版本派生，重启重复同步不产生新条目；历史已有条目不重置已读。离线后的下一轮会重新核对并补记。未新增Windows Toast权限或另一份通知数据库。

消息中心记录摄影项目Id、选中数和备注条数，提示进入在线选片核对和归片。已选集合、归片执行与暗室导航复用原有 `WorkflowHandoff` / `SyncResultsCommand` / `SelectionRawIdentityResolver`。RAW复制继续使用RC6的任务归属、无覆盖发布和内容核验，不因客户重新提交而删除上一轮文件。客户备注在照片卡片与冻结结果保留。

## 测试证据与限制

[真实HTTP组件测试](evidence/client/http01.json)中，同一确认调用同步两次只产生1条持久消息；新建VM可读20张确认及3备注，授权再提交后19张当前确认与旧20张历史均保留。使用新建临时owner/client授权，没有读取已有用户access或DPAPI。3项服务仓储专项全部通过。

**PARTIAL**。本轮没有新增可选Windows系统通知，没有完成归片页模块角标、点击通知直达与所有历史页入口。本专项未实现JPEG/RAW+JPEG/伴随文件的统一复制预览，也没有将现有仅RAW复制扩称为所有格式已完整支持。默认保留原片，旧安全恢复不退化。状态/备注保存与通知通过组件和真实HTTP验证，普通原生菜单及同一PSYLOS1项目的最终串行验收由主线汇总。

同一[PSYLOS1摄影项目复验](evidence/client/http-psylos01.json)也通过，沿用100份JPEG与项目GUID，不依赖文件名。同名不同目录文件各自稳定ID保留，20张首确认、19张二确认和3条备注准确。尚未将当前客户结果自动导航成完整归片页面。

## 复验与回滚

使用[HTTP回放脚本](evidence/client/run-http.ps1)，或在已配置服务的普通App中发布隔离相册并由客户确认，等待下一轮同步。不得将生成的受保护链接、JSON状态、密钥或数据库放进Git。

JSON增加 `ConfirmationHistory`、服务器 `ConfirmationHistory`/`MutationFingerprints`/`CustomerNote` 均为可缺省字段。回退前正常关闭程序、备份该隔离工作区和服务Data。旧版可读取当前单版结果但不维护RC8历史，不能让旧版覆盖唯一新版工作区。没有原片或数据库破坏性迁移。
