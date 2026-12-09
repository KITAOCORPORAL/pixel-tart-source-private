# 现场路径候选的本机启动入口

本候选沿用已发布项目副本及其房间 API。运行文件和配置只部署到新的交付目录。`field-candidate-launch.py` 是公开模板；它不含地址、邀请码、项目票据、证书私钥或成员身份。

本轮公司机交付目录为 `E:/Kitao-Deliveries/planning-field-route-20261209/`。负责人双击 `打开现场操作候选.cmd`，成员身份双击 `打开隔离成员体验.cmd`。负责人入口每次从本机候选发布 API 申请正常短期票据；成员入口复用本机合成成员身份。两种身份各用独立 Chrome 配置。关闭浏览器后重开保持同一份项目数据；若候选服务未运行，启动器从已保存的候选配置恢复。

## 配置与部署

部署器把模板复制为交付目录 `qa-private/launch_field.py`，分别把两个 CMD 模板复制为上述中文入口。`qa-private/service-private.json` 保存仅用于此实例的运行配置，包含 `dotnet`、`service`、`snapshot`、`certificate`、`publicCertificate`、`controlSecretFile`、`arguments`、`destinationId` 和 `pid`。路径必须指向本交付目录及其 `qa-private` 子目录。

`qa-private/field-browser-input.json` 保存本地交付及自动验收共用的配置，包含 `purpose` 为 `planning-field-route-isolated`、`baseUrl`、`ownerUrl`、`memberUrl`、`spki`、`browser`、`identity`、`manifestRoom` 和 `expected`。`identity` 保存目的地、项目和文档标识；`expected` 保存真实项目、文档及样例对象标识。所有值由本机部署步骤生成，不把示例地址、项目或衣物名写入模板。

启动器限定回环 HTTPS。负责人和成员两个入口都会从本机发布 API 核对服务模式、目的地、项目、文档和房间，并要求目标路径恰为该房间的工作台。只有所配置的回环服务未连接时才启动自身实例；端口被另一进程占用或身份不符时停止报错，不结束其他进程。服务恢复仍使用原隔离数据与证书，不重新发布或覆盖房间。

## 浏览器证书边界

当前公司机的现有回环证书不能由系统默认验证。该候选的普通入口为独立 Chrome 进程设置本服务公开密钥的精确 SPKI 指纹例外，并使用新专用配置，未安装持久系统信任，未关闭其他站点的证书校验。这只用于本机隔离体验，不能作为普通默认信任、局域网入口或实体笔记本验收。

对自动验收，先执行复制后的启动器 `--refresh-only` 并重新读取本地配置，再使用新鲜的负责人短期入口。普通成员可按已有身份重开。`qa-private` 含本地凭据、密钥、浏览器资料和完整运行日志，保留在现场，不纳入仓库或发给同事。
