# 正式入口、复用范围和断点

表内“已有”来自实际读到的运行路径。“实测”针对本轮限定场景。UI 控件存在不等于服务可用。以下按合入 RC8 后的状态记录。

|模块|当前证据|仍缺什么|
|---|---|---|
|工作台|普通桌面快捷方式打开、关闭通过。独立运行根可见原生菜单、工作日历、任务中心|空工作台未逐项走完真实菜单|
|工作日历|`ShootBookingService` 与项目、档期保存重开实测|一次填写全部人员预算和目录、今日任务一键开拍尚未完整接通|
|策划中心|原有计划与分镜存储，实测 5 套拍摄造型、10 个分镜和本地参考|房间身份保留，跨端协作、全量参考图源本轮未验证|
|素材库|现有 `.ptlibrary` 和 SQLite，项目筛选、批量核验、暗室、送选及压缩命令已接入|造型、分镜、相机、确认、编辑、导出、交付的联合筛选未齐|
|Eagle|仓库有仿照操作习惯的布局与验收资料，未找到正式访问 Eagle 目录 API 的产品适配器|未直连 Eagle 参考图。可继续用本地参考，不操作私人主库|
|归片工作区|既有 RAW 身份及可恢复复制保留。在线页新增已选原文件预览、集合、重试、暗室和压缩|两条路径尚未合并为统一归片任务，缺组合侧车选项和状态总览|
|联机拍摄|实测操作系统目录事件、延迟稳定、代理、归属核验、批量更正、入库|目录事件不能证明快门时间。实体连接、慢传、断线连拍未验|
|在线选片|实测桌面 VM 和本机服务的送选、备注、确认、授权重提及通知|浏览器页面已保留并更新，未开浏览器做视觉验收。未配置公网|
|客户小程序|有正式原生工程 `GuangJing.SelectionMiniProgram`、网络适配器、协议测试|游客配置，未在开发者工具、微信真机或正式域名验收|
|暗室|真实 WPF 页面、项目胶片条、变体、节点、导出回库和确认版本保护|复杂节点能力见[专项](NODES_AND_INTERACTION.md)，全流程回到原滚动位置未证实|
|工具箱|生产压缩队列、结果校验、ZIP、未发送邮件文件通过|未新增一体化水印、重新命名、跨格式交付预设管理或邮件发送|
|摄影收支|已有 `FinanceViewModel`、业务服务及项目关联字段|本次未改变账务，未验预算自动转账或结算|
|项目历史|`ProjectHistoryService` 复用项目仓储，执行时核对可见项目。交付有独立批次回执|历史页尚未串起所有确认、导出和交付凭据|
|导航与窗口|`MainViewModel` 沿用工作区导航，提交前复核选择、当前页和项目，切项目有保存保护|没有对所有浮动窗口和返回路径做位置、筛选复原实测|
|数据、文件索引|原库身份解析、项目关系、派生文件登记事务和重复扫描核验|跨硬盘迁移、离线重定位、并发大图库并未全覆盖|
|SelectionApi|实际服务启动并使用临时授权接受隔离客户端，旧协议保留|本机服务不代表已提供外网部署或租户运维|
|任务和通知|沿用 TaskEngine、SQLite 通知，已确认结果可去重持久化|Windows 通知、全模块角标、任意归片任务的断点恢复尚缺|

## 编码依据与许可

- [会话及收片研究](evidence/tether/research.json)记录 Capture One Sessions、Next Capture Location、拍摄目录与 darktable 手册、实现和许可证。另读 Capture One 官方支持 API 的 Export Recipes、Process Recipes 文章。会话、拍摄位置、选中集合和输出配方各自独立，目录选择不自动搬原片。
- [Adobe 官方 SDK](https://developer.adobe.com/lightroom-classic/)及历史 Lua SDK `LrCatalog.createCollection`、`LrExportSession` 参考说明目录、集合和导出的边界。HelpX 正文请求遭拒，归档 API 仅为历史参考。Eagle 的 [folder/list](https://api.eagle.cool/folder/list)、list-recent、create、item/list 和[扩展说明](https://en.eagle.cool/extensions)支持把逻辑文件夹身份与实际存储区分开。没有复制专有源码或引入这两款软件的 SDK。
- digiKam 官方手册的 Albums、Tags、Batch Queue 与 Qt/C++ 源码说明相册刷新、标签缓存和可取消队列。KDE Invent 主线当时为 `964c5bf050fa2ee376215ac26065979c8f16489f`，原始文件请求 501。实际读到的是 2019 年 GitHub 历史镜像 `33d0457e20adda97c003f3dee652a1749406ff9f` 的 `AlbumManager::startScan`、`TagsCache::invalidate`、`ActionThread::processQueueItems/cancel` 与 COPYING。GPL v2 及相应文件的后续版本条款未被当成可直接移植到产品的授权。
- [服务与客户体验](evidence/client/research.json)记录 Pixieset、Pic-Time 公开交互及微信平台约束。[色彩与节点](evidence/color/references.json)记录 RawTherapee 队列、DaVinci Resolve 公开操作、Little CMS、标准色对和对照库。专有资料只用作操作参考。保留已有色彩依赖，未复制框架、相机模型、付费配置或未知许可资产。
- [其余来源、抓取字节与摘要](evidence/research.json)含微软 WPF 线程规则、.NET 目录枚举、ZipArchive 和 RFC 2045。对应实现为后台准备后回到 Dispatcher、分离引用与派生、逐项 ZIP 核验及按编码后大小限定附件。参考资料正文不随仓库发布。
