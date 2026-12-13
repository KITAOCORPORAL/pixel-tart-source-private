# RC5 普通 Windows 同项目交付复跑

复用 RC4 正常 Windows UIAutomation 驱动，只通过摄影师按钮、滑杆、文件选择器完成操作。产品为普通 Release，StartupHook 只读观测和截图，不执行产品命令；2 GiB 私有内存/峰值工作集守卫保留。使用同名、不同内容的两张已获准 RAW 副本，客户只通过公开 HTTP 接口选择 B，不启动浏览器或宣称网页绘制/手机通过。

## 运行

`run.ps1 -Case <全新隔离绝对根> -ProductDir <普通完整包目录> -ServiceDir <本地测试服务目录> -Python <python> -PhotoA <原片A> -PhotoB <原片B>`。服务和原片也可通过 `GJ_QA_SERVICE`、`GJ_QA_PHOTO_A`、`GJ_QA_PHOTO_B` 提供；中间脚本继承 `GJ_QA_PYTHON`。仓库脚本不包含个人目录或硬编码原片路径。

默认顺序为 fresh（建归片项目/导入/打星/保存）→ grade（独立亮版/送选/HTTP确认/同步/定位RAW/复制/暗主版本/客户版导出）→ reopen（恢复摄影师手选A/RAW定位重验重试复制/再次导出客户亮B、手选A与暗主B）。跨机器须提供对应服务、Python和获准原片，不能声称无需环境的成品入口。

fresh后写 `rc5-fresh-ready.json`，含唯一 workflowProjectId、项目名、工作文件及A/B来源；主库位于 case/runtime/Data/pixel-tart.db，来源 case/sources/A/FRAME.ARW 与 B/FRAME.ARW，工作文件 case/project.ptstudio.json。

## 可选项目历史验收

`-HistoryMode Read` 保留第二版仅检查项目可见的原history-read模式。`-HistoryMode Delivery` 在完整四阶段结束后启动第五个普通窗口，导航实际项目历史表，按列头和GridItem列号核对同一项目行：“选片”严格为1；“匹配文件”和“已复制”各为“见交付结果”或破折号；“客户交付”严格等于 `-HistoryDeliveryText`（默认“已选 1 · RAW 已复制 1”，可在第三包最终文案确认后显式传入）。只忽略空白差异，不放宽计数。

新模式使用独立history-delivery回执/截图文件，不覆盖history-read或第二版RELEASE02证据。只有实际表格满足条件、截图存在、第五进程正常退出0，才会给出历史展示PASS。实际UI和数据库/源摘要关系继续由verify_history_chain.py交叉核对。该模式已在第三版workflow06、第四版workflow07和第五版workflow09实际通过；新包仍须独立新case重跑，不能据旧包或脚本编译宣称当前包通过。

## 合并工作台、档期和联机验收

- `-MiddleScript <ps1>`：fresh正常关闭后启动此脚本，参数 `-Case <case> -Product <exe>`。继承当前私有桌面、测试服务和隔离环境；脚本自身必须用同case隔离运行根，验证真实项目ID。最多等待30分钟，外部进程失败/仍在运行时保留现场，不擅自杀进程。
- `-WaitMiddle`：等待 case/rc5-shots-done.json，最长30分钟。若发现 rc5-shots-failed.json 则停止并保留现场。可单独使用或与MiddleScript组合。
- 中间阶段必须复用 fresh 项目，保留其两照片暗室工作文件和主库。额外收片不加入本轮两照片暗室集合，否则身份核验会拒绝假定两图的旧驱动。
- 中间失败恢复：先核查并正常关闭实际所有权明确的遗留实例，修复中间阶段，随后 `run.ps1 -Case <同case> -ProductDir <同包> -ResumeAfterMiddle`。仅当 fresh-ready存在且grade未开始才允许继续；不重新创建/覆盖原片、项目和服务账户，使用本机DPAPI记录恢复同一服务端口/凭证。grade已开始的失败保留现场，另开新case完整复跑。

## 核验与产物

`verify_delivery.py <case>` 基于原16位全像素检查，增加 RAW复制摘要及重启回执，并核对同步保留摄影师勾选（客户B确认不替换手选框）。`DELIVERY.json`、raw-copy-first/reopen.json、三个进程退出与内存回执、HTTP JPEG解码和输出TIFF均需实际存在才计通过。

只提交脱敏汇总。截图中的本机目录可能暴露运行环境，因此截图与case中的RAW、成片、工作文件、邀请链接、DPAPI文件、服务状态及完整UI清单均留本机。`raw-copy-first/reopen.png` 由实际产品渲染截图，只观察窗口，不能替代客户浏览器或实体手机验收。

当前中间脚本自测结果与最终包结果在后续SUMMARY中分别登记，未产生完整DELIVERY.json前不宣称整链通过。

第五版workflow08原严格核验因缺少中间采样回执FAIL，功能及Core检查通过；原记录保留且未回填。中间脚本只增加对原采样线程的退出等待，原2GiB阈值及采样不变；全新workflow09已完成五普通窗口、原严格核验及11项Core边界，详见FINAL_RESULTS.md和RELEASE05_WORKFLOW09*.json。
