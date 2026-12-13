# 光镜 RC4 实际修改、回归和候选版交付

**本轮结论为 PARTIAL，可隔离试用，全仓测试仍为 FAIL。** 2026-12-13，Windows x64 普通 Release。摄影师可以从策划选中第二个分镜开始收片，切回第一个分镜后，新照片按新的分镜保存。概览里收到两张就显示两张，联机与图库各自的历史仍在。客户确认亮版 B 后，即使摄影师把主版改暗，关闭重开后导出的确认版仍保持原来的亮度和像素。

## 1. 先从哪里开始

本机桌面双击 **光镜 1213 RC4 工作台**。这是独立的空工作台。首次打开没有原项目是预期行为。可从工作台建本地项目，在工作日历和策划中心关联档期、分镜，再打开图库和联机拍摄的监控目录。右侧的“上一个拍摄段落”用于切换分镜。回到策划的项目概览查看素材数。到片不会替摄影师自动把分镜标记完成。

- [快捷入口回执](evidence/workbench-entry/RC4.json)记录实际双击等效的 Windows Shell 打开与正常退出。首次打开工作台可见，退出码 0，正常关闭 2360.43 ms。新主库完整性 ok、外键违规 0，项目、来源、档期、联机会话、联机照片和收支初始均 0。
- 入口是本机 `.lnk`，调用已安装的 Python 无窗口启动器，校验解压程序哈希、清除继承的验收环境并打开普通 EXE。持久数据根为 `%LocalAppData%/GuangJing1213RC4Workbench/runtime`。天气关闭，不导入原库或旧授权，不自动启动服务器、浏览器或 2 GiB 回归停止器。后续体验数据会留在该独立目录。请保留当前解压目录，移动后需要重新绑定入口。
- 完整包随本机交付，位于 `artifacts/gj-arch-1213/rc4/GuangJing-1213-03f2d050-win-x64.zip`。全部解压后，主程序是 `GuangJing-x64/KitaoPhotoSelector.exe`，配套选片服务是 `service/PixelTart.SelectionApi.Server.exe`。桌面程序自带所需 .NET 运行时。独立入口使用了本机启动配置，直接双击普通 EXE 会使用其默认数据路径。服务另需配置，启动空工作台不会自动提供公网选片、云账户或手机连接。
- 旧 RC3 快捷方式和旧项目未覆盖。旧回归演示含 2 GiB 保护和旧分镜逻辑。体验、日常数据和自动回归应分开。

## 2. 真实窗口和结果

| 版本与任务 | 真实验收 | 结果与未覆盖范围 |
| --- | --- | --- |
| RC4 空工作台 | [交替启动](evidence/startup/rc4/README.md)，旧包和新包各 3 次，六个空库均正常关闭 | PASS。工作台可见与首次控件枚举分开计时 |
| RC4 项目与档期 | [全流程记录](evidence/workbench/RC4.json)按正常入口建项目、建档期、建策划与分镜、加参考图、关联档期并建图库，监控目录收片，查历史，已索引照片进暗室并保存，打开选片页、回库、切模块、关窗 | PASS 于 15 个阶段，43 项只读核对通过。图库显示同一个 `ARCH_0002.jpg` 和计数 1。本场未指定当前分镜，暗室源是外部目标，未开启到片备份。选片页在这个项目中未连接服务 |
| RC4 两分镜联机 | [双镜头实测](evidence/shot-workbench/README.md)，从末行乙收 B，点击上一个回到甲收 A，返回策划打开概览 | PASS。12/12 阶段、14/14 核对项，原始摘要不变，2 个冻结上下文、2 对 Ready、2 个同档期资产关联，4 条来源关系，显示“已拍素材 2 张”。两条分镜仍为 0/2 完成。首场过早读取的阻塞和补验记录另存，第二场干净复跑确认正常退出 |
| RC4 客户确认及导出 | [独立双 RAW 项目](evidence/rc4-DELIVERY.json)。A330、A550 在不同目录同名 `FRAME.ARW`。公开 HTTP 接口实际取回和解码两张 JPEG。确认 B +1.25 EV，主版改为 −1.50 EV，摄影师另选 A，关窗重开 | 冻结版 PASS。相册选择版本 1、修订 5，两次客户输出等于亮版对照，主版与手选 A 分离。六份 TIFF16 文件、原生 RGB、位深、方向、尺寸和 ICC 与基线逐项一致。客户浏览器呈现、手机与真人签收 UNVERIFIED |
| RC4 旧 RAW 匹配 | [同一相册的原始归档摘要](evidence/rc4-archive.json)仍为 `NotFound`、`NotSelected` | FAIL。旧流程对送选准备的 TIFF 先做 RAW 扩展过滤，候选为空。旧归片复制需要重新定位。确认版本导出另按项目、源摘要、目标和版本验证。不得按同名自动取第一张 |
| RC4 工具箱 | [原尺寸 RAW 转 JPG](evidence/rawbatch/RC4.json)，两个 Sony 原片各三份，质量 90 | 6/6 PASS，所有摘要和尺寸与 RC3 一致，来源未变。单轮 8.085 秒，未代表六种机型或百张持续负载 |
| RC4 档期关闭 | [真实 Window.Close](evidence/booking-close/README.md)，完整窗口与原测试编辑器、对话框及文档桩，拒绝放弃未存标题、仅文档草稿 | 两场 PASS。仍可编辑，输入保留，原文档字节及修改时间不变。App 启动在新隔离根创建了自己的数据库。额外资源专用尝试阻塞，保留原全量失败 |
| RC4 主动停止和重试 | [普通窗口尝试](evidence/cancel/README.md)未找到可操作的旧工作区入口。[组件命令补验](evidence/cancel-command/README.md)在两张合成 PNG 中第一张准备完成时调用真实停止命令 | UI 为 BLOCKED，组件为 PASS。取消后交接 0，暂存清理完毕，重试交接一次含两份已核对的文件和回执。对话框和交接为测试桩，无真实网络，不能推断 RAW 原生解码或上传中途取消行为 |
| RC3 压力与重试 | [连续输入](evidence/stress/README.md)、[保持监控时关闭](evidence/workbench/WATCH_CLOSE.md)、[受控上传 503 重试](evidence/retry/README.md) | 5 星筛选只余 B，重置恢复两张。32 次方向键交替、6 次曝光拖动、重复保存重开及已收片仍看守时关窗有实证。503 重试后服务仅一份素材。鼠标消息场次 04 未观察到交替绘制，仍 UNVERIFIED。该批属于 RC3 |

以上是多个新建、隔离的普通项目及组件实验。没有把各段拼成一笔从真实相机、真实客户浏览器到项目归档恢复的完整订单。遵守本机限制，未自动打开浏览器、WebView、CDP 或资源管理器，未改 HTML 演示。没有对既有项目、原片、已确认版本或授权状态做迁移。

### 真实截图

[实际启动](evidence/startup/rc4/rc4-workbench.png) · [工作台](evidence/screenshots/rc4/01-workbench.png) · [档期](evidence/screenshots/rc4/03-calendar.png) · [关联档期与策划](evidence/screenshots/rc4/05b-link-schedule.png) · [看守收片](evidence/screenshots/rc4/06-live.png) · [项目历史](evidence/screenshots/rc4/07-history.png) · [暗室](evidence/screenshots/rc4/07b-develop.png) · [选片空页](evidence/screenshots/rc4/07c-selection.png) · [先收乙](evidence/shot-workbench/RC4-08-watch-receive-B.png) · [切甲后两张](evidence/shot-workbench/RC4-10-watch-receive-A.png) · [核对张数](evidence/shot-workbench/RC4-11-planning-count.png)

![普通窗口中策划项目概览实际显示两张，分镜完成度独立](evidence/shot-workbench/RC4-11-planning-count.png)

合成图片用于核查画面和归属，未上传私人 RAW。RC3、RC4 的图库截图顶栏及批量工具画面含本机路径，未推送原图，完整原图留在本机。RC4 图库原图的 SHA-256 为 `c453b10ba89a4a9dbe8a94ae1cc6c9de5338a9b268e2e658ee39715ac7ff91c8`。七张共享工作台截图和本地原图库图均逐项核对，另有三个分镜截图和启动截图。

## 3. 分支、修复和提交

[工作分支](https://github.com/KITAOCORPORAL/pixel-tart-source-private/tree/architecture/guangjing-core-20261213)从 `53bdddd1f531220d3b9b6f882f3393492fb2c7a4` 建立，最近的原产品代码为 `8b11c26f1c0bae29ecd91e27576366e4bf979d75`。RC4 产品源码是 [`03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/03f2d0506722301cf874a66e9f8d8b9a79ddfc8b)，已推送并从远端回读。审计报告和测试工具在其后单独提交，不改发布映像。完整范围见[初始盘点和远端回执](evidence/baseline-and-git.json)。初始 51 棵工作树、5 棵有改动。新建本次工作树后为 52 棵。其他分支原有 8 个未推送提交保持原状。公司暗室提交是祖先，策划旁支与基线各有 43 和 83 个独有提交，未强推或合并。其他实体电脑的实时磁盘状态不在本机盘点范围内。

| 提交 | 实际改善 | 修改边界 | 对应专项 |
| --- | --- | --- | ---: |
| [`aafc277a`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/aafc277a61e41eab467091e1975f8d3b078e206b) | 选片工作区能再次保存 | 建目录失败不再占住保存锁。取消或写入失败时保留原文件，只清理本次拥有的暂存文件。 | `green-store` 42/42 |
| [`fd970a86`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/fd970a86be6fac5ca9e835267fbc178052e11e0f) | 换相册不串项目 | 异步交接完成后仍写回发起的相册，只有页面目标不变才刷新。 | `green-switch` 18/18 |
| [`a1a2702b`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/a1a2702bde9545f55945a9c4f261c72a7c0c1b40) | 客户结果先核身份、再落盘 | 按图片 ID 一对一校验回执，拒绝项目或身份冲突。写失败时保留原确认结果并允许重试。 | `green-ids` 21/21 |
| [`ab16fd74`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/ab16fd74d93128566253000e1397d5d3b1994b83) | 大相册回填 | 按图片 ID 建一次索引，保留历史重复 ID 取第一项和缺项清空的行为。 | `green-index` 32/32 |
| [`a7805501`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/a7805501725735b2cd393aefd22691744a9645ed) | 项目保存失败后解锁 | 策划、分镜、画布、参考、预设等八处保存共用暂存清理。在 Windows 文件被占用时仍释放写锁。 | `green-planning` 19/19 |
| [`206f018b`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/206f018b5c84dab741a3e0f9eca7baa62832f2a2) | 联机偏好可恢复 | 在取得写锁前校验路径，独立创建暂存文件，中断后可继续保存。 | `green-tether` 14/14 |
| [`2f2d506b`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/2f2d506b2a826087a6f5076669fa7aeb203a5108) | 入库后图库能看见照片 | 交接提交成功才通知当前库。隐藏时合并刷新，切换图库后忽略旧通知。 | `library-check` 31/31 |
| [`fa749e6e`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/fa749e6e49d1571614121e44e917e9f4d3ddaa9f) | 切分镜后照片归属正确 | 看守启动或恢复前准备实际项目，持久化成功才更新完整拍摄上下文。没有明确分镜时不猜第一条。 | `green-shot-final` 53/53 |
| [`03f2d050`](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/03f2d0506722301cf874a66e9f8d8b9a79ddfc8b) | 概览按照片计数 | 同项目中已确认关联的联机记录与图库副本只算一张。原始历史全部保留，身份不确定时提示核对。 | `green-count` 31/31 |

合计 261 次专项执行，存在重叠。新增 15 个测试全部在 RC4 全量中通过。镜头修复初稿 49 项另存，计数只用定稿 53 项。旧版失败记录、提交边界与调用链见[问题 F01–F09](04_CODE_AUDIT.md)、[专项执行表](evidence/tests/rc4/final01/supplements.tsv)。原有 16 行、最多四个工作线程的像素导出优化已包含在基线，本轮没有把它再次算作新增提速，也没有改动解码、画质、位深或导出精度。

## 4. Windows Release、包和核对方法

| 项目 | 实际值 |
| --- | --- |
| 普通构建 | `dotnet build RAWSelectionAssistant.sln -c Release -p:NuGetAudit=false`，构建日志 20.12 秒，进程墙钟 20.34 秒，526 个警告，0 个错误 |
| 发布 | 桌面 14.89 秒，服务 1.95 秒。普通 win-x64 自包含，多文件，.NET 10.0.12，非安装器 |
| ZIP | `GuangJing-1213-03f2d050-win-x64.zip`，161150655 字节，853 个文件，解压 394023105 字节 |
| ZIP SHA-256 | `60d72ad662b9a9151037858b4a5ad5a79fe62b6017893bcdb39421eb86d7351e` |
| 桌面 EXE SHA-256 | `2b4cd53ef1957eb02f2ed1c467289d928fbccc68fa0dd070ceb7f974763f9f87` |
| 选片服务 EXE SHA-256 | `d86aeb786284a037390f4febfda677c5d2cd8b7498eddb0e47b061fb17bcc50b` |

[构建日志摘要](evidence/release-build.json)核实主解决方案及独立编译覆盖 13 个 src 工程。另行编译的手机档期服务有 4 个警告、0 个错误，浏览器采集桥有 0 个警告、0 个错误，两者未运行或注册，也未加入桌面与选片服务 ZIP。主解决方案统计 471 个 MSTest 分析警告和 55 个 C# 警告，其中 37 个 CS8602 需要复核。不将普通构建成功当作依赖漏洞扫描或发布批准。[包清单](evidence/rc4-package.json)、[853 项哈希](evidence/rc4-file-sha256.json)、[核对脚本](evidence/check_rc4.py)和[执行结果](evidence/rc4-checks.json)绑定压缩包、解压文件、程序集版本、工作台、双 RAW、分镜和测试来源。完整包、未脱敏日志、真实照片与业务数据库只保留在本机，提交 GitHub 的是产品源码、测试、报告和已检查的证据。

仓库根执行下列只读核对，`$root` 是保留本机完整证据的 `gj-arch-1213` 目录，`$out` 是新的复核报告路径。本机完整证据一致性检查 101 项全部通过。仅使用共享仓库时，71 项通过，6 项因缺少原始 ZIP、解压目录、TRX 或带本机路径的图库原图等资料未验证。检查只核对证据之间是否一致，产品测试中的失败和跳过仍保留。

```powershell
python -B docs/architecture/20261213/evidence/check_rc4.py `
  --zip "$root/rc4/GuangJing-1213-03f2d050-win-x64.zip" `
  --unpacked "$root/rc4/unpacked" --artifacts $root `
  --require-zip --require-screenshots --require-trx --output $out
```

## 5. 自动测试与失败记录

六个可执行测试工程分别运行 Windows Release。`tests/Kitao.ProcessProbe` 是辅助进程。使用独立运行根和临时目录，保留固定阈值。原始 TRX 有路径和异常内容，上传脱敏逐项表与哈希。初始基线 WPF 采用保留程序集续跑场次。数字分别为通过、失败、跳过。

| 工程 | 基线 | RC3 | RC4 |
| --- | ---: | ---: | ---: |
| PixelTart.DocumentPrototype.Tests | 1 / 0 / 0 | 1 / 0 / 0 | 1 / 0 / 0 |
| PixelTart.ModularHarness.Tests | 14 / 0 / 0 | 14 / 0 / 0 | 14 / 0 / 0 |
| PixelTart.NativeAcceptance | 18 / 1 / 1 | 19 / 0 / 1 | 19 / 0 / 1 |
| RAWSelectionAssistant.DpiTests | 74 / 17 / 0 | 74 / 17 / 0 | 74 / 17 / 0 |
| RAWSelectionAssistant.Tests | 1821 / 17 / 24 | 1821 / 19 / 24 | 1823 / 18 / 24 |
| RAWSelectionAssistant.WpfTests | 1826 / 132 / 66 | 1833 / 132 / 66 | 1839 / 131 / 66 |
| 总计 | 3754 / 167 / 91 | 3762 / 168 / 91 | 3770 / 166 / 91 |

**FAIL**。共 4027 条全量记录。相对基线 3753 条持续通过、165 条持续失败，91 条持续跳过。原失败有 2 条本次通过，分别是包条件和历史文件占用波动，不计为确定修复。新出现的失败是 `R53InteractionTests.ContinuousComplexMaskWorkerPublishesBeforePenStops` 未达到固定 1000 ms 首帧预算。独立三轮该项均通过，首帧分别 536.31、347.46、332.99 ms。无需更改门槛，首次失败仍保留。

| 166 条全量失败的首个可见特征 | 行数 | 判断边界 |
| --- | ---: | --- |
| 未配置该场景的显式隔离输出根 | 76 | 单独给根后仍有真实断言和输入问题，不能全归为环境 |
| WPF 同进程创建多个 Application | 18 | 需要按场次隔离，失败时未完成所要测试的业务 |
| DPI 实际产物缺项 | 17 | 未取得物理 DPI 多档验证 |
| 没有授权输入清单 | 9 | 不用未授权私人图片补齐 |
| 创建重解析链接缺少权限 | 4 | 未更改系统安全设置 |
| 源码或结构断言 | 16 | 包含早期布局、安装器名称和旧关闭分支，需按现行要求逐项判定 |
| 行为、界面、像素和时间断言 | 21 | 包含图层混合、蒙版、ICC、档期关闭和首帧等，不能整体判定为环境问题 |
| 已释放对象、空引用、空参数、缺唯一项、产品用语 | 5 | 各 1 条，逐项见下表路径 |

- [全部 4027 条](evidence/tests/rc4/final01/candidate.tsv) · [166 失败和 91 跳过](evidence/tests/rc4/final01/candidate-failures.tsv) · [每项源码文件、类、方法、行号和复测结果](evidence/tests/rc4/locations.tsv) · [与基线逐项对照](evidence/tests/rc4/final01/vs-baseline.tsv) · [与 RC3 逐项对照](evidence/tests/rc4/final01/vs-rc3.tsv)。
- [独立补验明细](evidence/tests/rc4/README.md)保留 123 份来源。分根复测 74 次为 53 通过、20 失败、1 跳过，52 个全量失败在这里通过。20 次独立失败包括 9 个授权清单、2 个前置文件、6 个断言和 3 个空引用。蒙版和调度独立 6/6 通过。
- [追加图像测试](evidence/tests/rc4/image-check.json)另 3 份 TRX，2 通过、1 失败。16 个可分发夹具的阶段提取和固定输入三种编码通过。P3 TIFF 的宽色域工作流没进入线性编辑，前置会话没生成，后续重开被阻塞。普通构建中显式颜色变体入口有诊断编译条件，不能宣称专业宽色域全链通过。总计 55 个全量失败在不同条件有同项独立通过记录，均不冲销原失败。

## 6. 摄影操作的实际耗时

本机为 i7-14700KF、64 GB、RTX 5060 Ti 16 GB。不同组测量范围与同期负载见[性能报告](06_PERFORMANCE.md)。

| 指标 | 基线 | RC4 | 能据此判断的事项 |
| --- | ---: | ---: | --- |
| 5000 张选片结果回填 | 18.5731 ms | 0.2041 ms | 三组交替，每组 9 次中位，再取中位。只计已在内存的结果回填 |
| 同操作当前线程分配 | 440104 B | 210472 B | 减少 52.18% |
| 工作台可见 | 3.473 s | 3.046 s | 各三次，中间一对 RC4 较慢，不能保证稳定加快 |
| 两张 RAW 到可上传 | 3.232 s | 3.131 s | 同样材料各一轮 |
| 送选净耗时到首张客户 JPEG 解码 | 3.604 s | 3.675 s | 本轮略慢，未计浏览器绘制 |
| 调色送选私有内存中位 / 采样峰 | 810.73 / 972.40 MiB | 843.45 / 961.69 MiB | 各阶段停留时间不同，不宣称整体降内存 |

[数据库抽查](evidence/database/README.md)对两个数据库各自做了只读备份、内存恢复和关键关系验证。3 万条其他项目关系会改变概览 SQL 耗时，统计信息对执行计划有影响。仅在内存副本收集统计，未更改用户数据库。2 GiB 回归场景保留，物理屏幕、GTX 1650、GPU 单进程占用、长时间多张大 RAW 同开和磁盘空间耗尽仍待验证。

## 7. 变更文件和回滚

相对 `53bdddd1`，产品 22 个文件 +460/−69，测试 10 个文件 +524/−2，共 32 个文件 +984/−71。以下按 Git 实际变更列出。报告和辅助复核工具不计入产品行数。

### 产品代码

- 修改 [`src/PixelTart.Modules.AssetLibrary/AssetLibraryWorkspaceHost.cs`](../../../src/PixelTart.Modules.AssetLibrary/AssetLibraryWorkspaceHost.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Database/IdentityBridgeRepository.cs`](../../../src/RAWSelectionAssistant.Core/Services/Database/IdentityBridgeRepository.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/FreeCanvas/CanvasDocument.cs`](../../../src/RAWSelectionAssistant.Core/Services/FreeCanvas/CanvasDocument.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/OnlineSelection/SelectionWorkspaceStores.cs`](../../../src/RAWSelectionAssistant.Core/Services/OnlineSelection/SelectionWorkspaceStores.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Projects/ColorStudioSchemeStore.cs`](../../../src/RAWSelectionAssistant.Core/Services/Projects/ColorStudioSchemeStore.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Projects/PlanningCenter.cs`](../../../src/RAWSelectionAssistant.Core/Services/Projects/PlanningCenter.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Projects/PlanningShotLinkLifecycle.cs`](../../../src/RAWSelectionAssistant.Core/Services/Projects/PlanningShotLinkLifecycle.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Projects/ProjectShotExecution.cs`](../../../src/RAWSelectionAssistant.Core/Services/Projects/ProjectShotExecution.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Projects/ProjectVisualReferenceStore.cs`](../../../src/RAWSelectionAssistant.Core/Services/Projects/ProjectVisualReferenceStore.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Projects/ReferenceLookStore.cs`](../../../src/RAWSelectionAssistant.Core/Services/Projects/ReferenceLookStore.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Publishing/PublishingPresetStore.cs`](../../../src/RAWSelectionAssistant.Core/Services/Publishing/PublishingPresetStore.cs)
- 新增 [`src/RAWSelectionAssistant.Core/Services/StagedWriteCleanup.cs`](../../../src/RAWSelectionAssistant.Core/Services/StagedWriteCleanup.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Tethering/TetherLibraryHandoffService.cs`](../../../src/RAWSelectionAssistant.Core/Services/Tethering/TetherLibraryHandoffService.cs)
- 修改 [`src/RAWSelectionAssistant.Core/Services/Tethering/WatchFolderCameraAdapter.cs`](../../../src/RAWSelectionAssistant.Core/Services/Tethering/WatchFolderCameraAdapter.cs)
- 修改 [`src/RAWSelectionAssistant/App.xaml.cs`](../../../src/RAWSelectionAssistant/App.xaml.cs)
- 修改 [`src/RAWSelectionAssistant/Services/TetherWorkspacePreferenceStore.cs`](../../../src/RAWSelectionAssistant/Services/TetherWorkspacePreferenceStore.cs)
- 修改 [`src/RAWSelectionAssistant/ViewModels/OnlineSelectionHttpWorkflow.cs`](../../../src/RAWSelectionAssistant/ViewModels/OnlineSelectionHttpWorkflow.cs)
- 修改 [`src/RAWSelectionAssistant/ViewModels/OnlineSelectionViewModels.cs`](../../../src/RAWSelectionAssistant/ViewModels/OnlineSelectionViewModels.cs)
- 修改 [`src/RAWSelectionAssistant/ViewModels/PlanningCenterViewModel.Foundation.cs`](../../../src/RAWSelectionAssistant/ViewModels/PlanningCenterViewModel.Foundation.cs)
- 修改 [`src/RAWSelectionAssistant/ViewModels/PlanningCenterViewModel.cs`](../../../src/RAWSelectionAssistant/ViewModels/PlanningCenterViewModel.cs)
- 修改 [`src/RAWSelectionAssistant/ViewModels/TetherCaptureViewModel.cs`](../../../src/RAWSelectionAssistant/ViewModels/TetherCaptureViewModel.cs)
- 修改 [`src/RAWSelectionAssistant/ViewModels/TetherShotExecutionViewModel.cs`](../../../src/RAWSelectionAssistant/ViewModels/TetherShotExecutionViewModel.cs)

### 回归测试

- 修改 [`tests/RAWSelectionAssistant.Tests/IdentityBridgeFoundationTests.cs`](../../../tests/RAWSelectionAssistant.Tests/IdentityBridgeFoundationTests.cs)
- 修改 [`tests/RAWSelectionAssistant.Tests/OnlineSelectionV1Tests.cs`](../../../tests/RAWSelectionAssistant.Tests/OnlineSelectionV1Tests.cs)
- 新增 [`tests/RAWSelectionAssistant.Tests/PlanningWriteRecoveryTests.cs`](../../../tests/RAWSelectionAssistant.Tests/PlanningWriteRecoveryTests.cs)
- 修改 [`tests/RAWSelectionAssistant.Tests/Version230WatchFolderSessionTests.cs`](../../../tests/RAWSelectionAssistant.Tests/Version230WatchFolderSessionTests.cs)
- 修改 [`tests/RAWSelectionAssistant.WpfTests/EmbeddedAssetLibraryWpfTests.cs`](../../../tests/RAWSelectionAssistant.WpfTests/EmbeddedAssetLibraryWpfTests.cs)
- 修改 [`tests/RAWSelectionAssistant.WpfTests/OnlineHttpResultGuardTests.cs`](../../../tests/RAWSelectionAssistant.WpfTests/OnlineHttpResultGuardTests.cs)
- 修改 [`tests/RAWSelectionAssistant.WpfTests/OnlineSelectionPersistenceWpfTests.cs`](../../../tests/RAWSelectionAssistant.WpfTests/OnlineSelectionPersistenceWpfTests.cs)
- 新增 [`tests/RAWSelectionAssistant.WpfTests/PlanningCapturedCountTests.cs`](../../../tests/RAWSelectionAssistant.WpfTests/PlanningCapturedCountTests.cs)
- 新增 [`tests/RAWSelectionAssistant.WpfTests/TetherShotContextTests.cs`](../../../tests/RAWSelectionAssistant.WpfTests/TetherShotContextTests.cs)
- 修改 [`tests/RAWSelectionAssistant.WpfTests/TetherStartupPreferenceTests.cs`](../../../tests/RAWSelectionAssistant.WpfTests/TetherStartupPreferenceTests.cs)

### 回滚边界

退出 RC4 后，可以直接打开原来保留的工作区和原入口。若在新工作台创建过项目，保留独立运行根、工作文件及它们引用的外部原片，切换程序不会自动复制这些内容。代码回滚在独立分支按逆序还原所需提交，联机概览依赖上一项只读分镜接口，先处理 `03f2d050` 再处理 `fa749e6e`。无需回滚旧数据库、强推、批量删除暂存文件或覆盖已确认相册。

## 8. 下一轮与报告导航

首选在当前项目做**收片与客户交付核对**。同时显示待入库、所属分镜、原片是否在线、确认版与主版的区别，旧式 RAW 同名或身份不明时提示定位。优先用现有项目、素材和版本标识。再补窗口内可见停止、在途写入关机、实际大库查询、ICC 与缓存预算，验证后逐步拆分 `App.OnStartup` 的 411 行装配代码。当前仍有独立策划分支未集成、Eagle 本体入口缺失、机身 SDK 与通用同步未完成等问题。

[01 系统图与生命周期](01_SYSTEM_MAP.md) · [02 全部 24 项模块及完成度](02_FEATURE_MATRIX.md) · [03 业务身份与数据流](03_DATA_FLOW.md) · [04 代码和风险审计](04_CODE_AUDIT.md) · [05 图像与色彩](05_IMAGE_PIPELINE.md) · [06 性能](06_PERFORMANCE.md) · [08 路线与验收](08_ROADMAP.md)

[13 项开源实现与许可](evidence/REFERENCES.md) · [开发资料与分支谱系](evidence/product-docs.md) · [现行源码清单](evidence/audit/rc4/files.tsv) · [静态问题候选](evidence/audit/rc4/review.tsv) · [校验结果](evidence/rc4-checks.json)
