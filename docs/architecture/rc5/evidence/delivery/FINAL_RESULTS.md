# 正式候选同项目完整验收

## 当前正式第二版：workflow04

**完整工作流PASS；项目历史统计展示PARTIAL。** 当前候选为 `2.3.0+1dd545efeae61ab9dc510e135d193922a65b6c48`，EXE SHA-256 `9887decc432e3e39febbc958e14be420a04cb8be3986ae71cc73a29ed2dc6611`。对应当前package.json；首版清单已由主任务移至first-build/package.json。下方workflow03是首版历史，不能替代第二版。

第二版使用全新`final/workflow04`，首次启动`2026-12-13T17:35:02.0996987Z`；唯一项目`be038f73-b2f2-4ec7-b378-b50bb853e0d1`，相册`bde4738d-4160-4a6d-a4c1-aac65d43dafc`。fresh→档期/策划两镜头/库/联机B与A/评分4+绿/面板A→B→A→grade送选/HTTP→RAW定位复制→暗主/确认亮版独立导出→reopen重复核对完整通过，无本轮失败重跑。17项收片核验、六个原生RGB16输出全像素、正式包与实际映像摘要均PASS；原archive B=Matched/A=NotSelected。四进程正常退出0；额外history-read独立正常窗口退出0，总计五个普通进程。

| 第二版阶段 | 峰私有内存 MiB | 工作集 MiB | 退出 |
|---|---:|---:|---:|
| fresh | 812.70 | OS峰862.48 | 0 |
| middle | 528.38 | 采样峰441.77 | 0 |
| grade | 998.62 | OS峰1059.39 | 0 |
| reopen | 874.92 | OS峰894.07 | 0 |
| history-read | 888.94 | OS峰822.64 | 0 |

客户首JPEG请求到RGB解码70.40 ms，送选墙钟9302.25 ms、自动化间隔5396.50 ms、扣除后3905.75 ms。其他独立测试仍并行，此单次测量不代表独占硬件基准或性能改进幅度。

### 新增项目历史与数据流检查

真实窗口只导航“项目历史”、读取表格并截图，不执行打开/归档/删除。唯一项目名实际可见。随后只读SQLite事务核对Projects唯一ID、未归档、创建/更新时间、原来源目录、SelectionInputs一条、对应相册、档期和策划项目均一致；数据库完整性通过。

**展示缺口PARTIAL：** 项目历史行的“选片/匹配文件/已复制”仍各为0，虽然数据库已有客户选片输入1条且独立RAW交付已复制1张。该行沿用旧工作区计数，不能表达新在线选片/独立交付进度。本轮只报告，不改产品；不把“项目可见”提升为“历史统计完整”。

A/B各自核原片FRAME.ARW→看守SHOT_A/B.ARW→Tether桥接SourceContentHash→AssetItems.ContentHash→暗室Target.SourceHash→送选RawSource.SourceHash全部一致，所有业务关系均归同原项目/档期。不同TetherAssetId、素材库AssetId和StudioTargetId保留各自身份，仅以摘要证明源内容相同，不混为同一个资产ID。详见RELEASE02_HISTORY_CHAIN.json。

### 补充边界验证，仅打包Core

workflow04原片、workspace和工作文件先后SHA一致。另建`final/workflow04-boundary`副本，使用第二版实际Core SHA `c2e8b37c8e29d8db8a516c8ecde94ae794c79fd3032726ab3b911cdc8d7df9d7`，未修改原case或src/tests：

| 场景 | 实际结果 | 验证层级 |
|---|---|---|
| 同一路径B内容替换为A | NotFound，显式定位拒绝不同摘要 | 打包Core+真实RAW副本；无普通窗口 |
| B移动改名为RENAMED.ARW | 按摘要Matched | 打包Core+真实RAW副本；无普通窗口 |
| 原片离线再恢复 | 离线NotFound，恢复Matched | 打包Core+真实RAW副本；无普通窗口 |
| 移除普通列表中曾送选的编辑版本 | 独立会话保存/重开后冻结确认快照不变，后续暗主和手选保留 | 打包Core序列化真实会话副本；未通过UI删除、未在删除后重新导出成片 |

RELEASE02_BOUNDARY_CORE.json明确`realWindowForTheseScenarios=false`、`customerPixelReexportAfterVariantDeletion=false`，不冒充UI或像素再导出通过。

正式第二版证据为RELEASE02_WORKFLOW04*.json、middle/RELEASE02_WORKFLOW04_CAPTURE.json、RELEASE02_HISTORY*.json及RELEASE02_BOUNDARY_CORE.json。截图只留本机，RELEASE02_SCREENSHOTS.json提供相对文件名/SHA。真实项目历史截图已目视查看，确认上述0计数展示缺口；网页与浏览器未打开，真实Chrome/手机仍未验。

---

## 首版：workflow03（历史证据）

**PASS — workflow03**。普通Windows x64候选版本 `2.3.0+3e16dd8c5065de0ae24c9664cbb08f8d80af23b5`；EXE SHA-256 `be0d51a2795b8fab876eff868d7ed59a30b7c7a9651ca09ce695ac4961213e62`。Desktop/Core/AssetLibrary/服务逐文件与package.json匹配，grade实际加载映像也核对一致。未改产品或tests。

独立新case `final/workflow03`，只用非输入私有桌面；项目 `9bf6b543-1dbb-4d80-aeca-a23908e1c30c` 从fresh贯穿档期、策划、联机、选片、交付与重启，无替代项目。时间沿用实际ISO offset：首次启动 `2026-12-13T17:05:51.1816476Z`，最后正常关闭按钮 `2026-12-13T17:13:22.5012449+00:00`。

## 完成的实际流程

- 两个不同内容但同名FRAME.ARW扫描、进入暗室、打星并保存；两镜头分别等待实际落库及“新建镜头”按钮重新可用。
- 创建同项目档期、策划和独立图库，从镜头B收SHOT_B.ARW、切回A收SHOT_A.ARW，核对源摘要、冻结上下文、Tether/Library桥接及档期素材绑定。
- 联机评分4/绿色实际落库；策划概览2张。核验面板显示收到2、已入库2、其余0；最近A改B再改回A产生两次递增修订，原CapturedAssets不变，同镜头保存禁用。中段17项只读检查全PASS。
- 暗室亮版B +1.25 EV送选，客户侧公开HTTP实际读取HTML/资源/API及JPEG并选择确认B；没有浏览器、网页绘制或手机验收。
- 同步原归档客户B `Matched`、未选A `NotSelected`。实际文件选择器定位B原始RAW，隔离复制；重启再次核验与重试，只有一份B且副本/原片SHA相同。
- 摄影师新增独立暗主B -1.5 EV，手选A；客户确认亮版独立保留。关重开后界面与工作文件仍保持三种身份独立。
- 六个独立导出任务、全尺寸原生RGB16 TIFF、方向和ICC、源/编辑版本/配方回执全核验；客户两次输出与发送亮版全像素相同，暗主前后输出相同且不同于亮版，手选A与A对照相同。
- fresh、middle、grade、reopen四个普通进程均正常退出0，无强制终止或2GiB守卫停止。只读verify_delivery与verify_formal均PASS。

## 实测

| 阶段 | 峰私有内存 MiB | 工作集 MiB | 退出 |
|---|---:|---:|---:|
| fresh | 826.02 | OS峰863.88 | 0 |
| middle | 538.63 | 采样峰463.03 | 0 |
| grade | 1004.59 | OS峰1058.45 | 0 |
| reopen | 835.36 | OS峰853.20 | 0 |

客户首JPEG请求到RGB解码64.39 ms；送选到解码墙钟9432.27 ms，自动化动作间隔5586.06 ms，扣除后3846.21 ms。本轮只是一条正式流程的测量，其他独立测试同时运行，不能当独占硬件基准或性能优化前后统计。

## 保留的失败轮次

| case | 结果 | 事实与处理 |
|---|---|---|
| workflow01 | BLOCKED（驱动时序） | 连续两次新镜头点击间隔250ms，异步命令防重入后只提交一个；开始联机前由两镜头身份检查拒绝。源码NewShotAsync需前后Flush，命令在途不接受重复执行。没有改产品；后续按实际提交与按钮ready操作，workflow03两镜头成功。 |
| workflow02 | FAIL（驱动等待实现） | 新等待器首次GetFiles早于ProjectShots目录建立而抛DirectoryNotFound；原命令随后正常提交第一镜头。加Directory.Exists等待条件，保留原现场，另开workflow03。 |

两失败case未收片/送选，不归成功。遗留实例创建UTC、命令行、专用root、正式EXE SHA和启动回执均保存在本机；最初误按fresh桌面OpenDesktop得到error2，后来主任务枚举对应KitaoQA非输入桌面，按middle实际桌面+PID/创建/路径/SHA正常关闭。产品日志记录退出、原PID不存在；cleanup未取得程序exit code，所以不认定两case退出码0，未强杀。失败回执未改写。

## 证据与局限

`FINAL_WORKFLOW03.json` 将正式包摘要、实际进程版本、唯一项目、原archive状态、17项收片检查、六输出与四进程守卫绑定。`FINAL_WORKFLOW03_DELIVERY.json`、`FINAL_WORKFLOW03_MEASUREMENT.json` 和middle/FINAL_WORKFLOW03_CAPTURE.json保留脱敏详细回执。

截图只在本机case中保留，`FINAL_SCREENSHOTS.json`仅列相对文件名和SHA。已实际查看面板归属修订与重启后客户亮版确认/摄影师暗主/手选A画面，无异常弹窗覆盖。RAW、成片、完整日志、UI清单、工作文件、邀请和DPAPI不入仓；没有打开网页。

此结果覆盖普通软件和本地服务的实际公开HTTP链，不证明Chrome/手机绘制、物理相机机型、离线盘全扫描、跨硬件性能或全产品模块均完成；其他独立套件由各自报告给出，不用本轮替代。
