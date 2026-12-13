# 正式候选同项目完整验收

## 当前正式第五版：workflow09

**PASS — 普通完整工作流、原严格包核验、历史交付和11项Core边界。** 冻结产品源码 `70b59411ce74b2f0da855d9b1bb18d552c5c412f`，版本 `2.3.0+70b59411ce74b2f0da855d9b1bb18d552c5c412f`，EXE SHA `a7978bde27a23ea1c932331e1719e4b0e5a10e6e64b240471517f2a59c6d86eb`。根 `package.json` SHA `77997fcf8f617f8fa246aa2a10d7588f5811ead751184ef9655ac95b1ea35b26`；开跑与结束均核产品/服务摘要，原 `verify_formal.py` 实际执行PASS，实际grade加载映像一致。历史包绑定各自归档，不随根清单更新。

全新 `final/workflow09` 首次启动 `2026-12-13T20:21:13.9696297Z`，唯一项目 `566c019b-c70c-43a0-b6e0-5383771d2685`、相册 `3dee43f4-2640-458b-8fd6-0ba9c581140e`。fresh/middle/grade/reopen/history-delivery五个普通进程均正常退出0；没有强制停止或2GiB停止。

- 真实普通入口创建来源索引、暗室打星/保存；同项目档期、策划两镜头和独立图库，联机B→切A、评分4/绿色、概览2及面板A→B→A两次修订；17项收片检查全部PASS，原历史不变。
- 真实公开HTTP客户B确认，未打开浏览器。归片原archive B=Matched/A=NotSelected；RAW实际定位、隔离复制及重启重试摘要一致。
- 同项目原片→收片→桥接→图库→暗室→送选摘要/身份关系PASS。RawCopies恰1条且精确匹配锁定v1/r5/时间/ImageId，重启重试未重复，不含路径。
- 客户亮B +1.25 EV、摄影师后续暗主B -1.5 EV及手选A分别保存并重开保持。六个独立导出任务、全尺寸原生RGB16 TIFF逐像素/方向/ICC/回执核验PASS；本轮未修改像素处理。
- 第五窗口实际历史表按列头/GridItem列号严格核：选片1、本地匹配/复制—、客户交付“已选1 · RAW已复制1”。history/reopen/panel截图已实际目视，无异常弹窗覆盖。
- 独立副本引用第五包Core SHA `a97c64880f663f008e0bb33faf3eaf13fa7d405e398fd2231c419c2e437dcfac`，原8项及旧快照/收据核算3项共11项全部PASS；原workflow09四文件SHA不变。此为Core边界检查，尚不等于这些边界的真实UI删除/离线操作或删普通变体后再导出像素验收。

| 第五版阶段 | 峰私有内存 MiB | 工作集 MiB | 退出 |
|---|---:|---:|---:|
| fresh | 830.68 | OS峰868.94 | 0 |
| middle | 522.51 | 采样峰469.38 | 0 |
| grade | 1009.35 | OS峰1063.77 | 0 |
| reopen | 821.52 | OS峰855.73 | 0 |
| history-delivery | 810.02 | OS峰776.04 | 0 |

middle原线程回执1431个样本、warning=false、forcedKill=false，原2GiB阈值不变。客户首JPEG请求到RGB解码69.64ms；送选墙钟9449.75ms、自动化间隔5167.36ms、扣除后4282.39ms。资源观察及其他独立测试并行，单次数据不作优化幅度结论；GPU使用由主任务独立资源报告提供。

脱敏回执为 `RELEASE05_WORKFLOW09*.json` 及 `middle/RELEASE05_WORKFLOW09_CAPTURE.json`；截图清单只存相对文件名/SHA。实际截图仅本机workflow09目录的history-delivery、reopen-after、raw-copy-first/reopen、middle-review-assigned-A等。RAW、成片、邀请、完整日志、工作文件及DPAPI不入仓。

### workflow08严格失败及观察器修正

原 `final/workflow08` 的五窗口、17项收片、六原生RGB16输出、HTTP、RAW前后摘要、唯一复制收据、历史列和11项Core边界均通过，**原严格 `verify_formal.py` 实际FAIL**：缺少 `middle-memory-result.json`。原失败堆栈留在本机 `formal-original-failure.log`，脱敏记录为 `RELEASE05_WORKFLOW08_FORMAL_FAILURE.json`。middle进程正常退出0，但后台采样线程的finally未在驱动退出前写完；独立外部观察数据只作单独证据，未回填08缺失文件，也未放宽严格核验。

仅修改验收工具：`middle/run.ps1` 对原采样线程保留句柄，`middle/Scenario.cs` 在普通关闭成功后等待原线程最多5秒并要求其原文件已存在；采样、限额、字段和产品代码不变。临时驱动构建0警告0错误。workflow09从新case重新完成全部流程，原采样finally真实写出1431样本，原严格核验PASS；08所有失败现场保留。08功能/Core脱敏回执与09分开保存，不混用。

**边界：** 正常主线及11项Core不包含复制中途取消；取消与断点恢复依据主任务独立intake/interruption证据，不能从本段推断。第三包busy原始PARTIAL/BLOCKED保留，本次未重复。真实Chrome/实体手机、边界窗口级交互及删普通变体后再导出仍未验。本轮产品/tests只读，提交仅delivery/middle工具和验收资料。

---

## 正式第四版：workflow07（历史证据）

**PASS — 普通完整工作流、历史交付和11项Core边界。** 产品冻结源码 `0b66dbb410fa6f7751cd007fea1a64e236a963a2`，版本 `2.3.0+0b66dbb410fa6f7751cd007fea1a64e236a963a2`，EXE SHA `98ea4d4efec370d0f3887f7cb945d448e991c3c55e3e35ab833036dec86e4587`。绑定归档 `fourth-build/package.json`；开跑前清单文件SHA `4adfec26b75e8b6abd883a70f4313b93d991cc04ecfd8fd604bbefc1546f57ce`、各产品/服务映像均核对；最终verify_formal再次核实际grade加载映像与冻结包一致。

指定全新`final/workflow07`，首次启动`2026-12-13T19:36:40.3622441Z`；唯一项目`d11b9707-2418-47a6-92fe-d0f5d7ee5a7f`，相册`dac4eb39-f478-467d-a7e1-89b20332656e`。无本轮失败重跑，fresh/middle/grade/reopen/history-delivery五个普通进程均正常退出0，无强制终止或2GiB停止。

- 真实普通入口创建来源索引、暗室打星/保存；同项目档期、策划两镜头和独立图库，联机B→切A、评分4/绿色、概览2及面板A→B→A两次修订；17项收片检查全部PASS，原历史不变。
- 真实公开HTTP客户B确认，未打开浏览器；原archive B=Matched/A=NotSelected。RAW实际定位、隔离复制及重启重试摘要一致。
- 同项目原片→收片→桥接→图库→暗室→送选摘要/身份关系PASS。RawCopies恰1条且精确匹配锁定v1/r5/时间/ImageId，重启重试未重复，不含路径。
- 客户亮B +1.25 EV、摄影师后续暗主B -1.5 EV、手选A独立保存；重启后保持。六个独立导出任务、全尺寸原生RGB16 TIFF逐像素/方向/ICC/回执核验PASS。
- 实际历史表按列头和列号严格核：选片1、本地匹配/复制—、客户交付“已选1 · RAW已复制1”，第五窗口截图目视通过。
- 独立副本第四包Core SHA `a8e8f5830f3459572deb04c6d0f149e1f549c2d3befa5bdb216e1593d12fb3c3` 重跑原8项及旧快照/收据核算3项共11项全部PASS；原workflow07四文件SHA不变。仍不是这些边界的真实UI删除/离线操作或删后像素再导出。

| 第四版阶段 | 峰私有内存 MiB | 工作集 MiB | 退出 |
|---|---:|---:|---:|
| fresh | 816.17 | OS峰862.19 | 0 |
| middle | 519.81 | 采样峰461.72 | 0 |
| grade | 1009.67 | OS峰1065.36 | 0 |
| reopen | 809.61 | OS峰841.60 | 0 |
| history-delivery | 834.81 | OS峰790.50 | 0 |

客户首JPEG请求到RGB解码67.20ms；送选墙钟11627.57ms、自动化间隔7107.84ms、扣除后4519.73ms。其他资源观察/独立测试并行，单次数据不作优化幅度结论。外部资源观察以本机workflow07五个launch创建身份与主任务独立资源报告为准，本报告只提供上述进程采样，不虚构GPU数据。

RELEASE04_WORKFLOW07*.json、middle/RELEASE04_WORKFLOW07_CAPTURE.json、RELEASE04_HISTORY*.json及RELEASE04_BOUNDARY_CORE.json为脱敏回执；RELEASE04_SCREENSHOTS.json只存相对文件名/SHA。实际原始截图仅本机workflow07目录：history-delivery、reopen-after、raw-copy-first/reopen、middle-review-assigned-A等。历史和重启画面已实际目视，无异常弹窗覆盖。RAW/成片/邀请/完整运行日志/工作文件/DPAPI不入仓；未读私人联网资料或其他原片。

**复制取消P0边界：** 本次正常工作流和11项Core边界不包含中途复制取消。第四包是否修复该P0，必须以主任务的独立取消/清理回归证据判定，不能由本段正常复制PASS推断。第三包busy原始PARTIAL/BLOCKED补验原样保留，不挪作第四包验证；本轮没有重复busy。真实Chrome/手机、边界窗口级交互及删普通变体后再导出仍未验。

准备时封存的workflow06/Busy关键JSON在本轮核对SHA均不变；前版本完整记录保留在后文。产品/tests全程只读，本轮提交仅delivery/middle验收资料。

---

## 正式第三版：workflow06（历史证据）

**PASS — 完整工作流及项目历史交付列。** 当前版本 `2.3.0+ef460de5740f22be916b6eda9e546b7580823d39`，EXE SHA-256 `f192386df6c65784937e23dd0b46c4ac768cd2560aa43a97c24a5e73c4e91fb2`，以本机release03/package.json逐项核包、服务及实际加载映像一致；第二版/首版记录保留在后文，不混用。

最终通过case为`final/workflow06`（首次启动`2026-12-13T18:20:55.0679145Z`），唯一项目`c5008eeb-f055-4006-99da-8fb4bfb0bf7e`，相册`3dd6d66a-156d-483d-b95e-3807492ead68`。完整fresh→middle→grade→reopen→history-delivery五个普通进程均正常退出0。17项收片检查、实际客户HTTP、RAW定位复制、六个原生RGB16输出全像素、源摘要/项目链及确认/暗主/手选独立状态全部通过。

### 历史展示与复制记录

正常窗口实际DataGrid按列头和GridItem列号严格核：选片`1`、匹配文件`—`、已复制`—`、客户交付`已选 1 · RAW 已复制 1`；实际截图已目视查看。第二版0/0/0展示问题在第三版已闭环，当前历史展示为PASS。

workspace新增RawCopies只读核对：恰一条，WorkflowProjectId、AlbumId、SelectionVersion=1、Revision=5、ConfirmedAtUtc和已选ImageIds精确匹配已锁定确认；重启再次复制未增重复收据；字段只有身份/版本/时间/图ID，无源或输出路径。原归档仍B=Matched/A=NotSelected。真实RAW副本摘要和记录内容交叉核验，记录不替代文件存在与内容验证。

### 实测

| 第三版阶段 | 峰私有内存 MiB | 工作集 MiB | 退出 |
|---|---:|---:|---:|
| fresh | 828.64 | OS峰861.17 | 0 |
| middle | 520.34 | 采样峰449.91 | 0 |
| grade | 1007.03 | OS峰1055.52 | 0 |
| reopen | 807.55 | OS峰848.38 | 0 |
| history-delivery | 832.32 | OS峰791.08 | 0 |

客户首JPEG请求到RGB解码44.79 ms；送选墙钟11824.87 ms，自动化间隔7761.52 ms，扣除后4063.34 ms。其他独立任务与GPU采样并行，非独占基准，不根据单次数据声称优化幅度。GPU数据由主任务独立采样报告，本报告不虚构GPU利用率。

### 原边界与旧项目核算

第三版打包Core SHA `77bfb35f24238f169e72c523479acd21b381d39303c72c14495b0b3567ad24e3` 在独立`workflow06-boundary`副本重跑原8项真实RAW边界全部PASS：路径替换拒绝、改名匹配、离线NotFound/恢复Matched、普通送选版本从列表移除后独立会话重开确认快照不变、摄影师主版/手选保留、锁定原case文件SHA不变。仍不是这些边界的真实窗口验收，也未删除普通版本后重新导出成片。

新增3项Core检查PASS：从独立快照省略RawCopies时默认空；旧快照历史计算明确“已选1·无复制记录”，不虚构已复制；当前完整匹配收据计算“已选1·RAW已复制1”。合计11项，见RELEASE03_BOUNDARY_CORE.json。

### 保留workflow05失败现场

workflow05完成收片/客户确认/同步后，在定位按钮由Ready转Busy时，driver线程池UIAutomation Invoke抛ElementNotEnabledException未捕获，Windows Application/.NET Runtime记录Driver.exe异常终止；产品25572没有崩溃，内存未超守卫。修的是验收驱动：允许核验命令先进入忙状态，重新等实际enabled定位按钮，并捕获UIA瞬态，未改src/tests或产品。workflow05不计完整通过，GPU原采样保留。

随后逐一核grade创建UTC/EXE SHA、OpenDesktop原非输入桌面、EnumDesktopWindows专属PID，正常点击产品关闭窗口；产品日志记录退出、原PID不存在，未强杀。附加Process对象无法取ExitCode，cleanup回执记null，不冒充normal0。另开指定workflow06独立重跑并成功，未覆盖05。

### 交付证据和剩余未验

RELEASE03_WORKFLOW06*.json、middle/RELEASE03_WORKFLOW06_CAPTURE.json、RELEASE03_HISTORY*.json及RELEASE03_BOUNDARY_CORE.json为脱敏回执；RELEASE03_SCREENSHOTS.json仅含本机截图相对名/SHA。截图保留本机workflow06目录，原片/成片/邀请/DPAPI/完整UI清单不入仓。前两版证据未改写，未打开网页或浏览器。

额外busy-close已另在独立临时副本实跑：送选生成期间两次观察到实际OutputBusy提示且窗口保留，后台两输出摘要正确，后续模态框UIA衔接受阻，计PARTIAL；TIFF组未可靠捕获点击时仍在途，计UNVERIFIED。全部实验实例安全正常消息退出、无强杀，未改workflow06。详见BUSY_CLOSE_RESULTS.md/json；不把这些边界提升为完整PASS。真实Chrome/手机及边界场景窗口级别仍保留未验。

一次原生方法改进补验已另见BUSY_NATIVE_SUPPLEMENT.md/json：TIFF在未完成stage文件写入199,959字节时QPC记录并向预核主窗WM_CLOSE，实际OutputBusy提示/窗口存活，新增TIFF保护PARTIAL；送选同样PARTIAL。两组IDOK=1无法消除提示，完整继续仍BLOCKED；安全正常消息退出无强杀。原实验记录不改写，本次不再重试。

---

## 正式第二版：workflow04（历史证据）

**完整工作流PASS；项目历史统计展示PARTIAL。** 第二版历史候选为 `2.3.0+1dd545efeae61ab9dc510e135d193922a65b6c48`，EXE SHA-256 `9887decc432e3e39febbc958e14be420a04cb8be3986ae71cc73a29ed2dc6611`。绑定归档second-build/package.json，不能读取随当前候选更新的根package.json替代；首版绑定first-build/package.json。下方workflow03是首版历史，不能替代第二版。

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
