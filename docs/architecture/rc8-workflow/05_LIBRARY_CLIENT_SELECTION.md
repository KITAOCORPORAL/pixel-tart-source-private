# RC8 素材库与客户选片

## 实际实现

本轮沿用 `OnlineSelectionViewModel`、`HttpOnlineSelectionProvider`、`SelectionApi.Server` 和既有工作区。选片相册 ID 与摄影 ProjectId 分开，通过 `WorkflowProjectId` 关联，照片使用相册内稳定 GUID，不用文件名匹配。素材库到送选复用原有图库和批次交接入口。

- 服务支持最多2000字符的逐图备注；备注、选中和收藏均核对相册、照片、选择版本、revision与操作身份。重复请求同payload幂等，跨照片/不同payload复用操作ID拒绝。默认锁定客户确认。
- 摄影师可在桌面点击「授权重新提交」，服务先保留旧确认，再开启下一个选择版本。客户刷新原授权链接后修改，旧确认和旧归片文件不删除。旧服务器JSON通过新增可缺省字段兼容，无覆盖式迁移。
- 原浏览器客户页补备注保存、原生大图对话框，支持外围关闭与Esc。客户媒体仍只有经过服务重编码的JPEG代理，不提供RAW和本地路径。没有创建新的展示站点。
- `src/GuangJing.SelectionMiniProgram` 新增正式微信协议客户端，替代原型能力缺口；旧prototype不删除。具有真实请求、授权下载、预览、选择取消、备注及确认回执校验。HTTPS邀请仅在本次页面内存，token使用Authorization头，未写入持久缓存或日志。

## 调研与许可

[官方资料核查](evidence/client/research.json)包括 Pixieset Client Gallery 的收藏/逐图修改意见/活动追踪，Pic-Time 的客户选择与集合，以及微信网络、request和previewImage API。前两者只借鉴公开工作流，不具有可复制的专有实现许可证；全部新增协议与界面独立实现，无新增运行依赖。Pixieset帮助页403与一个Pic-Time旧地址404原样记录，不作为有效证据。

微信文档要求通信和下载合法域名。小程序源码配置仍使用明确的游客占位AppID且保持域名校验开启，未提供正式部署。当前SelectionApi默认loopback，本机HTTP通过不能证明手机可访问。

## 实测

- **PASS**：[最终服务专项4/4](evidence/client/service-tests02.json)，保留前期3/3；增加延迟旧操作不能覆盖或伪称更新的选择/备注已生效。独立正式服务仓储测试，含跨批次凭据拒绝、备注长度与幂等、两次确认保留、owner授权、服务关闭重开。
- **PASS，组件流程**：[100份不同合成JPEG](evidence/client/http01.json)经正式桌面VM生成/上传代理、HTTP客户20张选择与3条备注、确认锁定、新VM读回、摄影师授权v2、客户19张再次确认。两版历史保存，全部原片摘要不变。第二次开发复跑也通过；不将其称为最终冻结发布验收。
- **PASS，同一摄影项目组件延续**：[PSYLOS1实测](evidence/client/http-psylos01.json)沿用联机监看回放项目 `eae6888c-442e-4aad-a4c2-7139701d17ba` 的100份JPEG与原ProjectId。先前创建的日历/5造型/10分镜仍在原工作区；新服务创建独立选片相册，100张全部上传并按稳定照片ID完成20张选择、3备注、持久通知、重新提交19张和两版历史。原件SHA全部不变。此处复用项目身份与原件，只验证正式VM/HTTP组件衔接，尚未由普通菜单跨模块串行走完。
- **PASS，协议测试**：`node --test tests/SelectionMiniProgram.Tests/selection-client.test.js` 5/5，包括HTTPS约束、凭据不入URL、模糊网络结果重试、错批次确认拒绝及禁止RAW端点。使用受控wx网络适配器，不冒充微信真机。
- **UNVERIFIED**：微信开发者工具、真机、AppID、域名审核、正式部署；浏览器真实手动操作尚未执行。本轮未使用浏览器/Computer Use。

同一项目进一步完成[20份源文件安全归片](evidence/client/http-psylos02.json)：集合去重、预览、复制、重复执行、外来冲突保留及离线拒绝通过，详见[归片报告](06_ORGANIZE_AND_NOTIFICATION.md)。

## 复验

先将 WPF 测试与 SelectionApi.Server Release 编译到同一个外置 `--artifacts-path`，运行[私有桌面组件脚本](evidence/client/run-http.ps1)。可传 `InputManifest`，内容仅为 `projectId` 和隔离照片 `paths`。脚本新建服务、临时授权和工作区，不读取用户既有access、DPAPI凭据或真实客户数据。新生成的私有授权与完整日志只留测试输出目录，仓库仅保留脱敏摘要。

[同项目回放](11_END_TO_END_ACCEPTANCE.md)标明了各个受控交接点。从素材库普通菜单发起的全流程、实体拍摄、跨盘和客户手机验收仍未完成。

## 冻结版补验

素材库支持同一明确项目的多选批次进入正式暗室准备送选命令，复用现有代理和冻结记录。客户选择页可以送已选源文件去压缩、打开已选照片进暗室。对内容变化、项目歧义和错相册拒绝。首候选在只提供结果的旧适配器中触发多余的版本读取，导致 10 个 HTTP 结果校验用例回归。`0c6d6ed7` 将该读取限定为真实 HTTP 适配器，旧适配器仍须通过原有严格回执校验。

[第二候选回放](evidence/tests/894aef8a/project.json)使用真实 Release 服务。另以压缩包内的独立服务对同一 100 张输入做[四次新目录复验](evidence/client/packaged-service.json)。第一次桌面端 `JsonSelectionWorkspaceStore.SaveAsync` 原子替换时报 `UnauthorizedAccessException`，之后三次通过。第一次失败无法从现有堆栈确定持有者。同实例的读写共用信号量并关闭文件流，图库另一实例读取未允许共享删除，存在跨实例并发风险，但该次测试未挂图库，不能断言这就是根因。保留首次 FAIL。后续 `15bd998a` 针对跨实例并发和短暂占用[修正工作区保存](WORKSPACE_SAVE.md)，长期权限不足仍会报错。测试目录、凭据及工作区只留本机。

## 最终候选与服务复验

素材详情读取只接受明确的 `WorkflowProjectId`，切片后立即清空旧客户操作并检查返回结果代次。持续切片、取消选择、关闭时等待任务完成，关闭后以独占句柄打开 SQLite 成功。见[最终补验](evidence/tests/isolated-final05.json)和[全仓比较](10_PERFORMANCE_AND_REGRESSION.md)。

工作区修复后，另以解压后的[第三包](evidence/client/packaged-service03.json)、[第四包](evidence/client/packaged-service04.json)、[第五包](evidence/client/packaged-service05.json)独立运行，分别 4/4、3/3、3/3。第五包的独立脚本新增 `-Release` 参数，传发布输出根时先检查源码、版本、校验清单和服务程序摘要。三次均使用同一摄影项目与 100 张相片，每次重建服务数据和相册，以真实桌面视图模型和 HTTP 协议重做选择、备注、确认、归片和授权重提。小程序 5 项 Node 测试单列于[构建记录](evidence/tests/checks05.json)。
