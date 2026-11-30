# 选片与色彩：既有证据核对 · 2026-11-30

## 两张照片，仅导出 LOOK_B

**历史桌面网页选片闭环 PASS，实机手机未跑。** 对应公司交付 `company-two-photo-only-b-20261127`，不是 11 月 26 日的单张选片交付。`evidence/two-photo-verified.json` 于 2026-11-27 02:34:45 UTC 签收：隔离普通产品版本 `2.3.0+05a9291f99f330f7159423616653f09189ccd47a`，功能源码 `0adea8a7d77b8b5e1fa6823f798f9b40564d4022`；第一次及重开为独立普通进程，均正常退出，未触发守卫。

- **A 的四星保留**：`evidence/ratings-before.json` 和主回执的 `ratingAfterReopen` 均记录 A 在 Studio 会话评分为 4、B 为 0。A 的本地评分和客户选中状态独立；确认结果同步并重开后为 A 未选、B 已选。
- **客户真实入口**：`evidence/browser-confirmation.json` 记录桌面 Chrome `157.0.8103.79`，使用 Playwright 无头运行和新建隔离上下文，页面可见两张，仅确认 `B.png`，状态锁定；`realPhone=false`。回到桌面后，对应输入为 `B.jpg`。
- **实际输出**：`first-export/B_仿色.jpg` 与 `reopen-export/B_仿色.jpg` 各 396,292 字节；本次只读重算，二者 SHA-256 均为 `f96b30a0f1b2749b2b9741ac7bb6977b2dcb1bae631e67751af5f9cc1ba70f92`。每份 `B_仿色.jpg.kitao-export.json` 都在各自输出目录内，与对应 JPEG 同级；其 SHA-256 分别为 `f5dd3381c1515d6768c37c6d739c5a8b9cab1b79a973d2df7b65d1848d7e9e83`、`b08c48f2d18d041ad6035b497033aec26fa30bca61437f1efb7cd71ea37d5ec5`，与回执一致。目录另有 `.kitao-export-tasks` 任务元数据；两目录（含子目录）无 A 输出，也无第二张输出图像。

**2026-11-30 当前手机验收：BLOCKED / NOT_RUN。** 旧 `evidence/isolation-end.json` 记载该隔离选片服务已停，当时 WPD 只看到存储卷，实机未跑。2026-11-30 01:34 UTC 只读枚举当前 Windows 已接入设备：WPD 0，iPhone/Android/ADB/Apple Mobile Device 名称匹配 0。此检查只覆盖当前主机枚举；现有证据没有证明当前可用且获批的测试相册，也没有证明可操作的授权实机。既有家庭日历 iPhone/PC 通过回执（`docs/architecture/SOURCE_INDEX_20261123.md` 的日历实机条目）与本选片相册无关。本次未访问私人应用、打开旧私密客户链接、操作手机或重跑验收。

## 公司 ICC / RGB48：仅引用留存的受控观察

公司 63a 原任务缺少 `iccSha256`。留存的 `INPUT_PREFLIGHT.json` 将本次观察输入标为 `CURRENT_INPUT_FIXED_BY_SAME_RUN_EXPORT`：指定 ICC 为 3,144 字节，SHA-256 `2b3aa1645779a9e634744faf9b01e9102b0c9b88fd6deced7934df86b949af7e`，与 63a 同次首导 TIFF 内嵌标记 34675 一致；首导 TIFF 摘要亦与已完成的侧车一致。该链条固定了观察所用的 ICC；旧宿主到底读取过哪个 ICC 文件与旧输入完整复现仍未证实。出处：研究分支文档 `docs/validation/rgb48-holder-boundary-20261123/COMPANY_ICC_HANDOFF_20261126.md`，`4f738b9151f8c6c5aacdcf5b5e23237830ba2e06`。

- **强根回答**（公司交付 `rgb48-holder-boundary-company-once-20261126` 的 `run/ANALYSIS_SUMMARY.json`）：在第二次 `ushort[]` 申请前的暂停边界，首轮读取缓冲的弱目标已清除；首轮 workspace、editor、master wrapper、自有 `ushort[]`、原图及处理图两个 `CachedBitmap` 的弱目标仍可观察，六者各有 **0 个托管强根**。旧 editor 的 `_source`、`_matchedImage`、`_frozenRawMaster`、`_fullRawDisplay` 均为空。暂停期间其他线程仍可能推进；这些对象的结果不能外推至所有退役对象、原生 WIC 提交或无暂停场景。现有四项任务记录也未覆盖全部缩略图任务。
- **GC／暂停／退出**（同交付 `run/CAPTURE_SUMMARY.json`、`run/OBSERVATION_RESULT.json`、`run/events.jsonl`、`run/EXIT.json`）：Gen0/1/2 暂停前后均为 `19/9/4`，无强制 GC，原 release／settling 行为未改。事件所记从第二次申请前至离开观察边界约 **15.47 秒**（包含采集与协调，不能当作普通重开耗时）。按设计提前结束，第二次分配未发生；`EXIT=0`、`STOP=null`，50 ms Private 峰值 1,961,328,640 B、OS 工作集峰值 2,091,716,608 B，原双 2 GiB 守卫，新增 RAW 解码 0。此结果是诊断，不能计入大图重开或资源门禁通过。
- **稳定与待准入保持分开**：集成报告 `docs/validation/company-precision-integration-20261123/REPORT.md`、`HANDOFF.md`（`63a8633d437ca58966bf8b6bb82acfa287c54caa`）保留 f84 stable、f319 HELD。普通 f319 首次公司 TIFF 实导的全行 RGB、16 bit、方向及 ICC 对照通过；同进程重开触发 2 GiB STOP，三轮与最终独立重开未完成。公司另一条 legacy 缓存路径在第二次结果数组读取时也触发 2 GiB STOP。上述暂停观察未改变这些结果。

本次仅核对留存回执与两份 JPEG/侧车，未打开原始诊断数据、运行新色彩实验或改动稳定产品。
