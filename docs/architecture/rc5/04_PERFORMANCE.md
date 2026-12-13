# RC5 性能基线与首批优化

本轮编号20261213，报告时间采用Asia/Shanghai；Git和历史证据保留各自原始时区。已完整阅读本轮用户任务六与RC4性能报告。**项目历史读取和照片索引写入已做两项实际优化，专项32/32通过，四规模服务与真实WPF JPEG缩略图有实测。两张真实RAW的JPEG/TIFF16批量及送选代理/在途取消也已补验；四规模完整普通窗口/RAW/批量导出尚未完成，不把服务计时当成摄影师整段UI体验。**

产品提交：`a01371a439693293ca58e964d69cec29ba85eda3`（历史读取），`50712ad617ee29f62464626eecc6659a940d22ab`（索引Prepared INSERT）。均仅修改 `Core/Services/Database/SqliteDomainRepositories.cs` 与独立新增回归文件；未改像素、颜色、Tether、Planning、OnlineSelection、App、MainWindow或ViewModel，没有新增产品依赖/数据格式/迁移。共享树其他并行改动按实际构建Core摘要记录，不能把整份候选程序集等同只有这两处修改。

## 环境与输入

本机本轮只读检测：i7-14700KF，20核/28线程，物理内存68,482,347,008字节（约63.78GiB）；RTX5060Ti 16311MiB、驱动610.88。RC4发布包保持只读。构建、TEMP、所有新数据库及照片副本均在指定 `artifacts/gj-rc5/perf`，未写入真实用户库；开始时C盘约5.5GB可用，N盘约641GB。未在C盘复制RAW/大包，没有清理他人文件。

摄影数据四规模100/500/1000/5000张：**0张真实不同原片，1张640×480合成JPEG内容、各N个独立文件副本**，源摘要 `c6e4eafeabc0993e8a7795e39213b4a6d9626bb95dfa870d17d290f376f7f713`。没有假称5000张不同相机照片。历史读取另建N个合成项目、各1来源/1选择输入，**项目数量不是单项目照片数量**。每轮新根，各规模不同副本，原输入字节始终不改。5000张该小JPEG约76MiB，不能代表5000张RAW的容量/吞吐。

RC4 Core实际摘要 `f839cadbbbc28fa30b2791beac6c3875a8d1aa7ae1aef12e361ae783f23b28d9`；每份候选结果带实际Core SHA。普通缩略图provider直接引用RC4已发布AssetLibrary DLL（摘要1468215e…9675），本轮没有修改它，所以该项是现状基线而不是RC5缩略图加速成果。

## 先核官方事实再优化

本轮HTTP实际取得并读过的[微软SQLite异步说明](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async)、[SQLite N+1说明](https://www.sqlite.org/np1queryprob.html)、[查询规划](https://www.sqlite.org/queryplanner.html)，快照SHA见 [references.json](evidence/perf/references.json)。Microsoft.Data.Sqlite异步方法实际上同步执行，`ConfigureAwait(false)`不能保证查询离开UI线程；SQLite进程内N+1没有网络往返，**不能只按SQL条数判慢**。因此先跑真实编译服务，再根据准备命令/reader分配的可测成本改写；没有复制第三方实现代码。

## 实际修改与验证

1. `SqliteProjectRepository.ListAsync` 原1+2N个SELECT、逐项目创建两个command/reader；现在父记录＋来源＋选择3个集合查询，按项目GUID分发，保留更新时间倒序、来源Priority、选择CreatedAt、重复输入与相册归属，过滤归档。轻量deferred读事务把三个查询放同一快照，避免优化同时增加父子混合视图。空库只读父表返回。现有索引参与查询，计划见 [query-plans.json](evidence/perf/query-plans.json)。没有声称UI线程已完全解耦。
2. `SqliteMediaIndexRepository.ReplaceAsync` 原事务内每行创建命令与参数；现仅prepare一次INSERT、逐行写值。仍逐行检查取消，删除旧全局索引和插入均在原事务内，取消/错误整体回滚，不去重、不触项目专属媒体记录，不改变元信息或图像。

`ProjectHistoryReadTests` 覆盖同名不同项目、逆向相册ID、重复来源/选择的顺序、归档隔离、空库与取消；`MediaIndexWriteTests` 核逐条字段、重复记录不偷偷合并、空替换，以及删除后已插一条时取消仍恢复原索引。连同原数据库与选片身份测试，最终32/32通过，原TRX SHA与每项结果见 [index-regression.json](evidence/perf/index-regression.json)。历史单独两轮30/30亦保留。没有放宽现有测试或像素门限。

## 四规模服务配对实测

以下为最后同工具顺序执行的RC4→RC5一对原值，中位/P95来自同进程9次；完整值、累计CPU、GC、分配、IO见 [library-base01.json](evidence/perf/library-base01.json) / [library-candidate01.json](evidence/perf/library-candidate01.json)。后两列是更接近“单摄影项目有N张照片”的链路。查询/写入是实际产品服务，**没有正常窗口渲染计时**。

| 规模 | 历史读P50 ms RC4→RC5 | 历史读P95 ms | 索引替换P50 ms | 索引替换P95 ms | 全扫描含存盘P50 ms | 已保存索引重开P50 ms |
| ---: | --- | --- | --- | --- | --- | --- |
| 100 | 1.711→0.604 | 1.897→0.751 | 1.272→0.980 | 1.531→1.227 | 29.342→17.662 | 0.381→0.428 |
| 500 | 7.499→2.301 | 21.648→15.403 | 5.675→3.829 | 6.175→4.551 | 135.072→78.161 | 1.367→1.350 |
| 1000 | 15.734→4.213 | 28.423→17.887 | 13.871→10.180 | 24.412→21.079 | 167.453→125.768 | 3.908→4.140 |
| 5000 | 64.919→32.632 | 69.578→46.666 | 59.141→46.510 | 67.183→78.296 | 646.195→892.640 | 11.122→15.520 |

5000历史读取减少32.287ms（49.73%），索引替换减少12.631ms（21.36%）；**整次扫描和索引重开在该对反而更慢，索引P95也更慢，不能据局部结果宣布全部图库提速**。前两对/中间版本和基准原值均保留：历史在100~1000条可重复下降，5000条一对61.81ms/下一对32.00ms，说明尾部仍受GC/OS缓存/并行任务负载影响。候选轻量对象分配显著减少，但没有控制系统负载、重启缓存或统计显著性试验。

隔离索引替换另一对 [base-index02](evidence/perf/base-index02.json) / [candidate-index02](evidence/perf/candidate-index02.json)：5000条9次累计分配130,497,136→65,642,624字节，CPU1359.38→828.13ms；P50 114.208→90.316ms、P95 149.112→173.751ms。保留P95恶化，不用固定“耗时门槛通过”隐藏波动。历史读取9次分配约151.5MB→54.2MB（见base03/candidate-final02）；这些是线程/进程分配计数，不等于持续驻留减少同等数量。

图库正式ImportAsync与评分/颜色查询（批量复制后实际导入N条，首次导入1次；查询9次、每次first100）：

| 规模 | 图库导入ms RC4→RC5 | 评分>=4 P50 ms | 颜色蓝P50 ms |
| ---: | --- | --- | --- |
| 100 | 48.830→42.643 | 0.741→0.569 | 0.659→0.678 |
| 500 | 182.834→152.651 | 0.707→0.590 | 0.997→0.873 |
| 1000 | 232.912→203.915 | 0.584→0.946 | 1.022→1.383 |
| 5000 | 1233.922→1433.168 | 0.825→0.841 | 3.072→2.955 |

评分和颜色通过只作用于全新测试库的SQL夹具设置，查询实际走现有产品repository；这不是普通UI点星交互验收，也不测显示器刷新/搜索框防抖。没有修改该图库导入实现，不归因其时快时慢。本轮全扫描每次仍重复读JPEG元数据，持久库重复prepare已减轻；下一热点应先追元数据重复读取与扫描复用，而非贸然扩缓存。

## 真实WPF缩略图解码与缓存基线

实际调用发布版 `WpfAssetThumbnailProvider.GetAsync`，每个独立路径实际打开JPEG请求320px GalleryThumbnail，再顺序重访最后100张，用返回Bitmap对象ReferenceEquals确认内存缓存命中。不是模拟renderer，也不是普通窗口UI耗时；无磁盘缓存。64MiB默认预算不变，source虽同内容但每份有独立路径，缓存不会按文件名误合并。

| 张数 | 首请求P50 ms | P95 ms | 同阶段最大ms | 最后100命中 | 缓存预算 |
| ---: | ---: | ---: | ---: | ---: | --- |
| 100 | 0.869 | 1.141 | 见原值 | 100/100 | 64MiB |
| 500 | 0.877 | 1.300 | 见原值 | 100/100 | 64MiB |
| 1000 | 0.868 | 1.293 | 见原值 | 100/100 | 64MiB |
| 5000 | 0.889 | 1.665 | 见原值 | 100/100 | 64MiB |

原值 [thumbnails-final01.json](evidence/perf/thumbnails-final01.json) 有warm请求P50/P95、缓存字节、GC、CPU和内存；全场私有峰94.86MiB。不能把100% last100命中说成整个5000图访问100%命中。早期 `thumbnails01` 用Dictionary删除/插入槽观察“末100”不正确，导致假0命中；已纠正为Queue重跑，旧文件保留为**测试工具错误、不可用结论**。首请求也可能受WIC/系统文件缓存影响，工具不掌握native decoder缓存命中计数，所以不声称精确每次都重解压原JPEG全帧。

## 真实RAW批量导出与取消补验

实际加载RC4正式包的LibRaw 0.21.1、WPF JPEG encoder，以及分别来自RC4/候选的Core。输入是历史已授权的**2张不同Sony RAW，每格式各3份独立副本，共6份JPEG＋6份TIFF16**；来源A/B摘要分别为 `e5737fc8…947a3` / `5f1f9b5b…c02dd`，完整值与程序集摘要见 [export-base02.json](evidence/perf/export-base02.json) / [export-candidate01.json](evidence/perf/export-candidate01.json)。不是12张不同真实照片，也不是100/500/1000/5000张导出。

JPEG Q90、原尺寸、方向与EXIF保留、FastPreview为原工具设置；TIFF16真实 `DecodeUprightFrozenMasterAsync`＋固定BasicTone +1.25EV，全幅16bit不降位深/尺寸。真实产物经WIC/TiffReadBack回读；**12份RC4/候选文件SHA及像素SHA全部相同**。逐项源文件摘要前后不变。JPEG分别3880×2608/4608×3072，TIFF16分别3880×2608/4608×3072；尺寸与位深逐项可核。没有修改这条图像链，不归因为图像引擎优化。

| 服务路径 | RC4六份处理总和ms | 候选ms | 单份P50 ms RC4→候选 | P95 ms | CPU累计ms RC4→候选 |
| --- | ---: | ---: | --- | --- | --- |
| RAW解码＋JPEG编码 | 3048.465 | 2988.262 | 516.880→491.851 | 546.862→555.473 | 22203.125→22437.500 |
| RAW解码＋TIFF16导出 | 7748.290 | 8178.093 | 1302.534→1422.173 | 1518.074→1621.755 | 37921.875→38468.750 |

六样本nearest-rank P95就是最大值，P50为排序后中间两项均值；不能推断相机覆盖或稳定统计优势。含复制/源哈希/输出回读等整段JPEG 3888.441→3835.245ms，TIFF16 9863.165→10346.121ms；CPU包含校验且多线程累计可超过墙钟时间。私有峰1741.789→1742.508MiB、工作集峰1656.637→1657.023MiB，**包含校验像素数组和哈希读取，不能全归因产品导出常驻**。2GiB回归预算保留，1900MiB自退守卫未触发；余量有限，不能称生产环境无限制并行安全。

冻结B原片仅解码一次，执行取消/重试/重复三次导出；50ms后请求取消，实际请求时刻到返回2.531→1.233ms，均抛取消、无已提交TIFF、剩余tmp为0；重试821.690→829.725ms，重试/重复/批次B字节SHA一致。JSON `cancellation.elapsedMs` 2148/2194ms误含后续重试/重复全段，不是取消总耗时，应使用 `cancelLatencyMs`；保留原始记录不重写。不是普通取消按钮、任务队列、退出时取消验收。最初export-base01探针缺3个native依赖，解码不可用；修复探针复制依赖后新根重跑，旧现场保留，不能记成产品失败。

## 送选代理与持续访问补验

真实调用 `SelectionProxyJpegService`＋RC4发布版 `WpfSelectionProxyRenderer`，6份上述全幅TIFF16以及2张原RAW直接生成在线默认2560px/Q85/sRGB JPEG。RC4/候选 **8份代理字节与像素SHA全部一致**，TIFF源各0次RAW解码、2张RAW各1次。批段3482.125→3520.863ms含来源哈希、成品回读；逐项TIFF 73.8~153.5→77.7~154.8ms，RAW 485.1/555.8→486.1/570.7ms，没有证据说明代理提速。私有峰286.805→287.320MiB。来源只读且摘要未改变；同名TIFF/RAW代理自动编号均保留。原值 [proxy-base01.json](evidence/perf/proxy-base01.json) / [proxy-candidate01.json](evidence/perf/proxy-candidate01.json)。

服务进行TIFF代理生成10ms后独立线程发取消，实际发出到返回83.813→80.557ms、整个调用94.850→91.573ms；无已提交代理、0临时文件；重试95.665→92.735ms成功且字节与B代理一致。WIC编码为同步工作、仅节点前后检查取消，不能按TIFF16行级取消1ms推断代理同样响应。没有通过实际在线任务准备/上传/按钮或浏览器发布，覆盖范围是本地真实服务。目视查看候选A/B两份TIFF代理，主体、比例及图像完整，无缺行或黑图；非显示器ICC校准验收，且不代替RAW方向逐机型检查。

持续基线使用同一正式WPF thumbnail provider，5000独立路径320px请求循环10轮，再各重访末100，共50000＋1000次；47.146s。缓存每轮63.867MiB≤64MiB；每轮末100对象引用命中100/100。第一轮5776ms，后9轮4524~4639ms；首轮P50/P95 1.07/1.54ms，后续0.81~0.82/1.31~1.39ms。每轮末私有95.22→88.65MiB（中间约88.39~91.19），全程私有峰95.73MiB/工作集峰136.72MiB；托管读取约1.69→1.90MB、GC自然发生，未强制GC。见 [sustained01.json](evidence/perf/sustained01.json)。短测未见私有持续爬升，**仅约47秒、同一合成内容，不是长时UI或RAW泄漏验收**，也不是正式暗室切片。

## 任务六覆盖矩阵与未测边界

| 要求 | RC5本轮覆盖 | 限制/状态 |
| --- | --- | --- |
| 项目打开/首次索引/重复打开 | 4规模真实repository历史读取、MediaIndex扫描/存盘与LoadCache；首次调用单独记 | 服务PASS；普通工作台/单项目正常UI打开UNVERIFIED，不把历史N项目冒充N照片 |
| 缩略图加载 | 4规模真实发布WPF provider及last100缓存 | 服务PASS；图库布局、滚动虚拟化UI未重测 |
| 快速连续切片、暗室连续调色 | RC4原生2RAW旧证据见上一轮06性能第9节 | RC5四规模未执行；本轮未修改图像VM或画质，不能沿用旧成绩作为新包通过 |
| 星级/颜色筛选 | 4规模真实库QueryAsync first100，合成标注 | SQL服务PASS；普通UI操作延迟UNVERIFIED |
| 多张参数同步 | 未运行RC5普通暗室同步压力 | UNVERIFIED；索引编辑100张上限须按产品规则分批，不解除限制 |
| 批量JPEG/TIFF16导出 | 本轮2真实RAW各3副本，6JPEG＋6TIFF，真实解码/编码/回读SHA对照PASS | RC5四规模UNVERIFIED；普通任务队列未重测；不降低位深或尺寸 |
| 送选准备 | 本轮6全幅TIFF16＋2RAW真实代理生成/2560尺寸/SHA对照PASS | 4规模及完整任务准备/上传UNVERIFIED；其他线闭环另记 |
| 取消/重执行 | 索引事务中插入后取消回滚；真实TIFF16和TIFF代理在途取消/清理/重试PASS | 每路径一次、非分布；按钮UI与关闭软件时取消未测，pre-cancel不冒充在途 |
| 持续使用内存变化 | 缩略图5000路径循环10轮＋末100缓存、约47秒；导出峰/工作集 | 短测非长时泄漏验收；无强制GC；不称连续数小时稳定 |
| CPU/私有/工作集/IO/GC | 每阶段累计CPU、分配/GC、进程Read/Write字节，导出/代理/持续样本私有与工作集 | CPU非百分峰、进程IO不是物理盘读，托管Delta未GC不等于泄漏；四规模库工具未逐阶段输出工作集 |
| GPU/显存/UI阻塞 | 仅只读检测显卡信息 | 未实测应用归属GPU/VRAM及普通UI阻塞；数据库路径主要CPU不填0假装通过 |

## 可复跑与资源安全

`evidence/perf/run.ps1` 参数Root必须新建；BaselineProduct为RC4只读目录，CandidateCore为候选Core及同版SQLite/Metadata依赖目录，SyntheticJpeg为独立合成源。`run-images.ps1` 使用同样新Root及RawA/RawB先导出再代理。持续工具 `SustainedStudy.csproj` 复用只读5000照片夹具目录，运行参数为新case-root和5000/photos。脚本构建`--artifacts-path`、TEMP、DOTNET_CLI_HOME均指新N盘Root，NuGet复用现有缓存；输出不覆盖旧样本。不复制用户库，不写真实RAW，不强制终止别人的进程。基准自身若私有字节超过1900MiB则自行退出90，不保证桌面生产资源预算；导出实测接近预算，其他路径明显较低。

实例：`& docs/architecture/rc5/evidence/perf/run.ps1 -Root '<新的N盘性能根>' -BaselineProduct '<RC4发布目录>' -CandidateCore '<候选Core依赖目录>' -SyntheticJpeg '<合成JPEG>'`。`python evidence/perf/verify.py` 检查已记录JSON完整性、12导出及8代理摘要一致、尺寸/解码次数/取消与缓存合同；它不是UI或性能门槛验收。原始工作目录含绝对路径，提交JSON只保留样本基名、摘要和数值，没有私人源路径。未提交RAW、TIFF、照片成品；没有浏览器、Computer Use、CDP、资源管理器或公网账户。

下一轮最值得补：以用户授权真实多样照片而非副本构建5000图库，复用普通独立桌面测first100可见/滚动/切片，采样UI Dispatcher心跳与源读取；在此之前先把既有~0.65~1.75s索引链拆成枚举/元数据/持久化。现有缩略图LRU `LinkedList.Remove(key)`命中为线性查找、磁盘Trim每次写枚举目录是疑似热点，本轮未有真实大cache证据，**没有先改**。
