# RC8.2 暗室交互性能

## 当前阶段

性能工具准备与根因定位已执行。最终源绑定自包含候选包尚未交给本组；以下不是RC8.2最终包性能达标报告。原32次方向键与旧5点探针统计继续保留，正式包生成后再独占复跑，不能以构建或离屏测试替代。

## RC8高光“只更新一次”的真实证据

对原 `perf-final08/tools/highlights02` 的原生输入与WPF保留绘图日志重新分析，三次手势各有14次参数变化，按住期间分别有13、12、11个不同BitmapSource绘图对象，但旧固定5点（15通道）在这三组800px代理中完全相同。旧报告的1.42次/秒来自探针相邻去重，并非全画面停帧或计算FPS。原报告和失败未改写。

用本机已授权A550 RAW只读测试副本，正式 `RawMatchTiff16ProductPipeline` / processing v2 CPU管线渲染0、10、30、50、70高光：800×533全图摘要五个均不同，相邻改变10974、18478、17539、16606个8位通道；旧15通道全部相同。PASS 1/1。运行在 tests/RAWSelectionAssistant.WpfTests/Rc82FrameEvidenceTests.cs 的显式授权环境变量入口，非UI时延测试。源码高光权重只影响较亮区域，旧采样点未覆盖足够亮部。这能证明测量盲区，不能倒推旧每一帧完整内容或宣称所有RAW拖动都流畅。

## 正式产品增补

`TetherReferenceModeViewModel.FrameDiagnostics.cs`以弱键表将实际发布BitmapSource与渲染代次、输入代次、配方摘要（Editor在首次await前冻结stack/look/film/MatchEngine；IndependentRaw为完整definition）、开始/发布时间关联。Editor稳定CPU路径和RawLocal独立RAW快/精路径均接线。只在隔离运行且显式预览追踪时计算证据；普通编辑不哈希、不增加后台计时任务、不保留旧位图。Pipeline区分渲染入口，不能据此推断GPU dispatch。针对实际发布、配方变化、缓存同位图复用、时间顺序 WPF回归1/1 PASS。未修改处理公式与原版本语义。

## 测量工具与无损复用

`evidence/performance/tools`复制RC8工具，改RC82分支验证；继续引用旧32键Driver、原verify.py和原滑杆总结，不删除断言。prepare已在外置目录构建原生Driver/Observer（各0警告0错误），尚未启动整包性能。

- 默认标准轮：原5点统计、原QPC到ContextIdle保留WPF Drawing终点。
- 可选`-Enhanced`独立诊断轮：额外记录同绘图对象全图摘要、正式发布证据与Observer读像素成本`probeReadMs`。全图读取有成本，不能把增强轮当成原标准无扰动FPS。
- `analyze-interaction.py`并列统计旧探针变化、实际不同绘图对象、全图摘要、代次顺序、render→publish→draw时段；缺少证据输出null。输入合并的较旧代次不自动判为错误回写；没有物理显示扫描和未观察帧总数证据。
- 旧高光首次FAIL为Observer短暂读`frame-request.txt`时不允许删除，Driver原子替换遭拒。RC82仅将Observer读取改为共享读写/删除，保留请求ID匹配和原子发布。不改原旧日志。正式连续回放仍待最终包验证。

本机证据：gj-rc82/nodes/rc8-highlights-analysis.json、highlight-probes02.json、frame04/run.trx、probes02/run.trx、performance-tools02/native/*.log。脱敏摘要见 evidence/performance；原照片、工程、数据库留本机。

## 待最终包

原32键两轮；曝光/冷暖/高光/阴影标准轮；高光增强诊断轮；保存、完全关闭、独立重开；2GiB guard；CPU/内存/GPU资源采样；最终包源码/二进制绑定。DPI与最终原生截图交主验收统一执行。尚未给出RC8.2 P50/P95、显存峰值或32/32新结论。

补强回归：追踪启用时film快照变化必须改变有效配方摘要；关闭追踪后新帧无证据。frame04 1/1 PASS，build15 0错误418警告。早期stack-only摘要仅限5b15a400/2f2c1c41，后续包不得与它跨范围直接比摘要。

## 第一候选正式独占测量（8bc42f8587f52e8362aedb66e17e015678868252）

实际完成后才记录：同一release01自包含包，按清单逐一核二进制，全部全量测试、DPI、GPU及其他UI任务退出后独占。证据见 evidence/performance/release01，工具/包摘要在binding.json。未提交Git，保留冻结HEAD。

32次方向键两轮均 **FAIL 18/32**，不是通过。均为前14键无新绘图；前段A激活166–183ms未SourceReady即被下一键取消，B为原已就绪同图。第15键原驱动中点等待后A首冷加载完成（首轮activation→restore510.57ms），其后17键暖切均正确。阶段数值有嵌套，不能相加；不能以18条有画面样本的延迟代替32次达标。第一轮私有峰987.84MiB，2GiB guard未触发。原始FAIL原封保留，下一候选另输出，不覆盖本轮。

|工具|手势|首变P50/P95 ms|松手精绘P50/P95 ms|
|---|---:|---:|---:|
|曝光|6|33.52 / 65.86|80.25 / 94.71|
|冷暖|3|74.23 / 89.84|166.86 / 171.02|
|高光|3|44.98 / 91.81|79.77 / 94.92|
|阴影|3|32.31 / 164.25|82.37 / 92.66|

15次手势的目标/参数/最终像素及独立保存重开核对通过。旧探针并不敏感于本样片高光变化，原指标仍保留。首包增强未执行，按父协调留待第二候选；未把发布证据或全图摘要的未运行结果填写成通过。全部性能产品进程已自然退出，独占资源交回父级排班。

本次性能日志是原生WPF保留Drawing证据，没有新增HWND截图；真实原生窗口截图路径由父级同包entry/DPI验收提供，不能把Drawing或离屏图冒充屏幕截图。
