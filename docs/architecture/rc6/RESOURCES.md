# RC6 图像资源、预算与释放现状

## 第七包实际进程采样

[独占回放](evidence/interaction/release07/measurements.json)中，32 键所在进程的私有峰值 987.48 MiB，工作集峰值 1006.05 MiB，累计 CPU 28.55 秒。曝光进程的私有峰值由两套采样分别读到 1523.25 和 1526.11 MiB，工作集峰值 1410.00 MiB，累计 CPU 38.92 秒。完整回放还包括启动、准备和关窗。整卡观测最高使用率 67%，五组中最高整卡显存 2896 MiB，二者来自不同组，不能算作光镜进程独占值。详见[暗室报告](03_DARKROOM_PERFORMANCE.md)。

5000 条混合图库第七包[独占进程](evidence/gallery/single07.json)最高私有 1198.89 MiB，关闭页面 1.5 秒后仍有 709.25 MiB。工作台单独做原图对比与放大平移时最高私有 [1733.59 MiB](evidence/continuous/view08.json)。各自保留 2 GiB 回归保护，不把这些不同进程的峰值相加。

## 第六、七包素材库资源

第五包的缩略图 64 MiB 缓存只计算已完成位图。[100 条混合库](evidence/gallery/baseline05.json)两次打开都触发测试器 2 GiB 停止保护。第二次 1503 ms 时私有字节 2,176,450,560，托管堆估算 13,251,776 字节，线程池 28 个工作线程。记录支持调查原生解码工作和同时在途任务，不能从中精确拆出各个 WIC 分配。

[缩略图提供器](../../../src/PixelTart.Modules.AssetLibrary/AssetThumbnailProvider.cs)现在让已命中项直接返回。后台图库未命中最多同时进入两个解码任务，同键等待期间不占解码名额，获准后再查文件身份及缓存。64 个固定分组偶尔会串行化不同键，不会混用不同键的像素。放大镜、全尺寸查看和画布不经过这条队列，无法由此推出整进程同时只有两个解码。借鉴 [digiKam 调度研究](evidence/preview/digikam-official-research.json) 和 [.NET 可取消等待](https://learn.microsoft.com/en-us/dotnet/api/system.threading.semaphoreslim.waitasync?view=net-10.0)，没有将全局线程池限为两个线程。那种实验设置曾使其他工作和监测计时器长时间得不到调度，已保留为失败对照。

关闭素材库先取消并等待本页缩略图，用原子比较释放仍指向本页的默认提供器。第七包再将尺寸回填登记到页面生命周期，关闭时取消并等待工作结束才释放仓储。[四档页面实测](evidence/gallery/results07.json)关窗及 1.5 秒后 pending 均为 0，默认提供器缓存计量均为 0，进程私有内存仍有留存。不能据此证明原生对象或 GPU 显存已全部归还。更多数据见[图库报告](05_LARGE_LIBRARY.md)。

## 第五包已有的资源账本

本文件按第五包源码 `ab0c8983d8c87851010f5ab9c61cf5d01846a5da` 核对接入边界，第四包 `117c79ce`、第三包 `d682de87` 与早期测量保留各自身份。第五包修复交互代理强引用保留全尺寸输入的问题，另修复复制发布的句柄归属；不改变像素算法、处理版本、共享预算或各缓存上限。**已有共享准入账本、缓存上限和借用保护，尚未统一所有图像/原生/GPU资源。** `StudioGlobalResources.AccountedBytes` 不是进程私有内存、工作集、已用物理内存或显存。没有通过强制GC掩盖生命周期问题；本文不以旧测量冒充新包实测。

## 像素成本与副本

未压缩像素净成本为 `stride × height`，WPF按 `ceil(width × BitsPerPixel / 8) × height` 估算；WIC/native、行对齐、decoder scratch、对象、ICC、数组及GPU驱动另计。

| 像素表示 | 每像素字节 | 40,000,000像素净成本 MiB |
|---|---:|---:|
| RGB24 / 灰度mask8 | 3 / 1 | 114.44 / 38.15 |
| BGRA32 / PBGRA32 | 4 | 152.59 |
| RGB48，16位每通道 | 6 | 228.88 |
| RGBA64，含16位alpha | 8 | 305.18 |
| RGB float32，高精度母片 | 12 | 457.76 |
| RGBA float32，或RGB float+独立float alpha | 16 | 610.35 |

40MP RGB48、RGB float、WPF BGRA若同时各保留一份，净像素已约839.23MiB，尚未算输入解码、输出、蒙版和历史。两幅float源/结果加一份RGB24净成本约1030MiB。不能把“只保留一个冻结源”理解为没有整幅中间副本。

`HighBitDepthImageBuffer` 统一持有RGB float32，`Rgb32.Length × 4` 才是自身像素字节；从RGB48构造会产生float内容。`Dispose`清自身引用并归还拥有的graph backing/预算租约，不使其它持有者立即释放；普通托管数组仍由正常GC回收。WPF `Freeze`提供跨线程不可变性，不能证明没有decoder/native缓存或渲染层副本。原图、调整结果与不同尺寸代理具有不同用途；相同对象被多处引用不能重复当作独立像素，却也不能仅凭cache字典清空推断所有引用都消失。

## 共享账本的真实语义

核心入口：[StudioGlobalResources.cs](../../../src/RAWSelectionAssistant.Core/Services/Projects/StudioGlobalResources.cs)。

| 项目 | 当前产品行为 |
|---|---|
| 全局准入 | `TotalLimit=2GiB`，统计现行Entries及仍被借用的Retired条目；不是整个进程硬限 |
| 分类上限 | `MasterLimit=1GiB`、`DetailLimit=192MiB`；其它kind含`Work`按总上限。专业单幅母片另有512MiB限制 |
| 硬件保留目标 | `clamp(可用给GC的总内存/8, 512MiB, 2GiB)`；本机64GiB正常目标仍2GiB，8GiB为1GiB，不自动把64GiB大量用于缓存 |
| 内存压力 | 读取`GC.GetGCMemoryInfo()`；load达到high threshold的85%时保留目标减半，95%时减到四分之一。检查发生于`Store`，没有后台压力监控线程 |
| 软目标与准入 | 尽力回收未借用的冷条目以满足目标，但目标不撤销在用租约。最终准入仍以分类和2GiB硬预算判断；无法回收到软目标时不等于请求必被拒绝 |
| 最近使用 | `Store`和成功`Pin`/注册buffer借用更新stamp，选最老的可回收条目；分类超额只回收该类，不能无效驱逐其它Master补Detail缺额 |
| 在用保护 | `Pin`计读者；替换/释放owner后旧entry转Retired，仍计费，直到最后借用结束。`Work`不会被驱逐 |
| buffer去重 | `BindRetainedBuffer`弱表关联已注册owner；`RetainBuffer`优先借原entry。未注册buffer按对象身份共享一份`Work`reservation及引用计数，避免同一借用重复扣预算 |
| 计数 | `Statistics()`给Hits、Misses、Evictions、Rejections、PinnedBytes；Hits/Misses是借用账本命中，不是全部图片缓存命中率。`Snapshot()`给Master/Detail及entry数，未单列全部Work |
| 失败 | `ReserveWork`不获准抛`StudioBudgetException`，不偷偷缩位深。驱逐回调在锁外执行；部分回调需投递UI同步上下文，计费移除和实际引用清空之间可能存在延迟 |

压力逻辑是按硬件与GC压力调整保留目标的第一步，没有OS commit/page fault主动控制、显存压力联动或可配置的大型工作站分档。不能声称已满足所有家用64GiB/RTX16GiB和公司GTX1650的最佳预算。

## 各资源接入与缺口

| 资源/正式入口 | 上限、保护和实际接入情况 |
|---|---|
| 专业RAW/受管文档float母片 | `ReferenceTargetItem.LinearRawMaster`以实际float长度注册Master并绑定buffer；预览/导出借用防驱逐。`ProfessionalRawDecoder`先申请1GiB工作，单幅float大于512MiB拒绝。切片清其他专业母片；没有跨照片无限专业母片缓存 |
| legacy RAW冻结母片 | `ReferenceTargetItem.RawMaster`仍是普通持有属性，供激活、导出复用，未以Master entry完整注册。session Dispose清所有target引用，但大批次保留多母片的总量没有统一上限。LibRaw部分大图请求有约28B/源像素工作估算，不能代表所有路径均已接入 |
| 原生解码与RGB48 | 原生及RGB48到float转换可能重叠；`HeavyWork`对专业大解码/编码串行，部分入口`ReserveWork`作保守估算。不能逐分配追踪所有LibRaw/WIC/native scratch。`RawDecodeCache`类有默认512MiB RGB48/RGB24 LRU，但源码检索未见正式`new RawDecodeCache`装配，不能据此称全产品已有该级缓存 |
| 快速导航1600代理 | `NavigationCache`最多3项、64MiB；GC压力85%时24MiB；计float+真实WPF格式，generation键不持有全母片，取消等待不丢有用缓存任务，最多2个不同生成任务。此局部LRU未注册全局账本；小源直接复用母片的情形仍可能由entry间接保留源对象，不应宣称绝无任何母片引用 |
| 800交互代理 | 第五包`InteractiveSources`仍最多3项、24MiB，输入Bitmap/RAW身份改弱引用；大图缩放后物化同格式/调色板/alpha/DPI的既有像素，断开`TransformedBitmap.Source`对全图的隐式强引用。小源输出别名也弱持有且仍计费；退役key清理、同身份并发完成合并、epoch拒绝迟到插入。输出仍局部成本统计、不进共享Master/Detail，不能因此称原生/调用方所有持有图都受24MiB硬限 |
| 普通源WPF缓存 | `_sourceCache`最多3项、通常128MiB且命中移动队首，按真实BitsPerPixel计；保留单幅超限条目规则，故128MiB不是绝对单图限制。源、Editor、历史或UI还可能共享引用，未完整接入全局 |
| Editor调色预览结果 | `_previewCache`最多4项，普通128MiB/RAW256MiB，只估结果像素；还持有Source引用。完整配方/源对象/参考修改状态键，旧代次禁止回写；没有全局资源注册 |
| 专业高质量代理 | `HqPreview`最多4份、96MiB float缓存，汇总注册Detail；返回克隆拥有Work租约；母片Pin，计算用`HeavyWork`。缓存不等于完全零复制，返回图本身是额外内容 |
| 专业局部原像素 | `RawPreview`按512×512 tile，before/after RGB24约6B/像素，64MiB局部预算，注册Detail及母片Pin。当前tile集合与缓存条目可能重复引用，计费可能保守重复；不等于精确native会计 |
| 图DAG与快速基底 | `GraphInteractiveCache`只收≤800边RGBf32、容量8，输出净像素上界约58.6MiB；`LeasedPreviewBufferCache`实长Work租约，LRU退役不释放在读buffer。`GraphPixelAllocation`scope内精确长度数组复用，空闲backing也计费，scope关闭释放空闲，逃逸输出Dispose归还。普通非scope数组不因此自动受控 |
| 胶片条、层节点缩略与相框 | 目标缩略最多2个后台slot、250ms安静期；节点图通过最新队列和master借用；144/100边相框仅可见配方时生成。持久target thumbnails及部分WPF引用没有统一总字节上限，不能凭小图推断5000项常驻无成本 |
| 版本/剧照对比 | `r53CompareCache`最多4张/约32MiB、1200边，取消及代次，单生成gate；局部WPF缓存未注册全局。剧照及工作文件像素不自动归为同一缓存 |
| 灯箱观片 | 最多100固定条目、动态128–640边代理，约64MiB本地缓存；每缓存项保留`Work`reservation，序列gate一次一个渲染，关闭`ReleaseViewing`清frame/cache/reservations。当前Work缓存不受global冷条目驱逐，需自身释放 |
| 素材库缩略 | `AssetThumbnailProvider`独立64MiB内存LRU、512MiB磁盘；超预算单图不入cache，调用者仍可持有显示图。统计在自身provider，不接global账本；磁盘缓存不是额外RAM像素 |
| 联机预览/LUT代理 | `PreviewMemoryManager`独立3张/384MiB，保护当前asset导致一张大图可超额；`TetherProxyCacheService`磁盘512MiB，LUT PNG磁盘默认512MiB，未统一到global。关闭由各自生命周期负责 |
| 策划画布照片 | `CanvasPhotoPreviewSession`每次32MiB/最多8项，render工作预算最高256MiB，预检像素与格式，Dispose清局部cache。不是共享暗室母片缓存，未注册global |
| 在线选片代理 | `WpfSelectionProxyRenderer`按产品LongEdge/Quality限制，TIFF路径可不OnLoad完整缓存，代理临时文件安全发布；没有该模块统一RAM缓存预算/租约，普通JPEG/WIC和RAW工作仍可能产生额外缓冲。不是GPU图像缓存 |
| 显示ICC转换 | 显式开启时`ColorStudioImageViewport.DisplayColor`最多4项/96MiB并持有Work reservation；detach停止timer、使队列失效并释放。这个接入只涵盖显式显示转换路径，不能推广到所有WPF位图 |
| GPU纹理/计算缓冲 | WPF渲染资源归WPF/驱动，不登记global。V4 DX12按tile创建source/output/classification buffer并using释放，CPU完整float输入/输出和上传/读回仍另占内存；没有统一显存ledger |

这些局部上限不能直接相加当进程峰值：有共享对象、有同源多尺度副本、有临时计算重叠，也有未计费原生分配。原片或编辑历史所需持有者不因cache驱逐被擅自Dispose；当前lease机制覆盖已接入路径，不能证明所有共享资源生命周期已统一。

## GPU预算和跨硬件

`GpuMemoryBudget.FromBytes`按专用显存十进制GB分层：<8GB LOW tile384/代表样本256；<12GB STANDARD512/512；<16GB HIGH768/1024；≥16GB ULTRA1024/2048。`ParallelTiles`字段1/2/3/4不代表当前backend真的并行这些tile；实际V4像素执行逐tile循环。OOM可减半tile至32，取消在host边界；CPU回退和具体scope见 [GPU报告](04_GPU_BACKEND.md)。

512² tile的RGB float输入12B、RGB float输出12B、int分类4B，共7MiB净GPU buffer；还需CPU tile、整幅CPU结果、驱动/着色器等。第四包RTX5060Ti后端报告专用容量16829644800字节（16050MiB），与早期外部工具报告16311MiB口径分别保留；两者都不是进程显存峰值。GTX1650本轮没有实机验证。上述分层不测OS当前显存压力，不能保证驱动重置或其它软件占满VRAM时性能稳定。

## 项目关闭、隐藏与在途工作

`ReferenceColorWorkspaceViewModel.Dispose`取消处理、清灯箱和图cache/Work租约、专业Detail、专业及legacy母片、source/navigation缓存，并清target缩略图；Editor Dispose清自身图/源/交互cache。引用释放不等于进程立即返还同量工作集，在途任务正常退栈后才释放其租约。不能把发Cancel或dictionary.Clear当作已等待所有native任务退出。

相邻预取只复用已有母片的一张预测，不额外解码新RAW；同资源请求合并，前景切片用独立代次，过期请求不得覆盖当前照片。局部cache压力回收在插入时发生，不是持续后台监控。

隐藏页保留必要状态、暂停昂贵像素请求：第三包已撤回错误的整段`EditorOnPropertyChanged`可见性早退，工具/节点/布局仍同步；`RequestImageDetail`仅在可见、loaded且有效尺寸时请求高清。PhotoGrade Attach/Detach和显示ICC detach各有取消及失效；model级分析/节点缩略可能被其他可见页面共享，尚没有覆盖全部模块的一套“隐藏就停所有计算”协议。

第四包进一步修复隐藏胶片页重拍取消：隐藏页仍不触发新像素预览，但重拍身份和取消恢复不再依赖预览快照存在；恢复已提交配方/锁定状态，不能用“暂停计算”省略必要状态同步。节点长名修复只是按DPI创建单行文字并保留混合/强度宽度，不改变节点图分配、缓存或GPU预算。[节点报告](NODES.md)列明正式测试与五态线性B的覆盖范围。

第五包代理修复只改变资源所有权，不更换原采样/颜色运算。缓存身份弱引用避免仅因key保留冻结母片；缩放输出物化解决“Freeze仍持有TransformedBitmap.Source”的隐式引用，清理缓存不Dispose调用方的小源或正在使用输出。四项新增回归覆盖弱key/像素不变、小源弱别名计费、退役RAW清理/并发插入、24MiB输出上限，既有旧代次拒绝用例继续保留；成绩以本轮全量报告为准，不仅凭源码存在称全产品内存问题已解决。

## 2GiB门槛、真实观察与验证边界

2GiB有两种独立含义：共享账本的产品准入计费上限，以及本轮外部测试守卫对进程私有/OS工作集峰的停止条件。两者不等价，产品账本未登记所有内存，守卫也不含整卡VRAM。普通桌面快捷入口没有测试停止器，不能说产品到2GiB会被自动结束。

| 保留的真实测量 | 观察与判定 |
|---|---|
| 第五包modes05五态线性B | 正常退出、模式/整幅位图/项目非布局相等PASS；私有886.15MiB、工作集857.11MiB，守卫未触发 |
| 第五包view06十态线性B | 对比/调色/撤销/重做/100%/平移/适应原检查通过、正常退出，私有1733.78MiB、工作集1554.70MiB，守卫未触发；观察器和产品未作分配因果分离 |
| 第五包GPU预览/全幅验收器 | 私有1308.87MiB/1.099GiB，采样工作集1279.27MiB/1.086GiB，2GiB保护PASS；全幅CPU累计25.22秒。与混合集顺序执行，但全量和其他验收存在并发 |
| 第五包混合库100–5000路径 | 私有111.35MiB、保护PASS；原100份及隔离种子前后hash保持，只有元数据API与重复硬链接集合，不是暗室像素资源峰 |
| 第四包modes03五态线性B | 正常退出、模式/整幅位图/项目非布局一致PASS；私有1022.07MiB、工作集1072.41MiB，守卫未触发 |
| 第四包modes04五态线性B | 同范围PASS；私有863.79MiB、工作集852.68MiB，守卫未触发；不是关闭项目后全部资源归零证明 |
| 第四包早期view02 | 私有2055.10MiB、工作集1856.30MiB；约17.604秒时2GiB守卫触发，退出-1，资源FAIL保留 |
| 第四包早期view01/03/04 | 均退出-1，stop=false；私有1284.43/1811.11/1729.57MiB、工作集1286.10/1625.51/1544.51MiB。未触守卫不等于流程PASS |
| 第四包GPU预览/全幅验收器 | 私有1317.25MiB/1.104GiB，工作集1282.21MiB/1.087GiB，2GiB保护PASS；全幅CPU累计21.31秒，不是CPU占用率 |
| 第四包混合库100–5000路径 | 私有118.50MiB，保护PASS；只100种内容的元数据服务，不是5000个独立RAW大像素测量 |
| 第三包独占32键 | 32/32严格PASS；私有971.38MiB、工作集997.18MiB，未触守卫 |
| 第三包独占曝光完整链 | PASS；私有1553.11MiB、工作集1433.63MiB，进程CPU37.81秒 |
| 同包独占温度/高光/阴影 | 私有1497.27/1438.15/1386.38MiB，3×3drag及保存重开正确，未触守卫 |
| 第三包较早曝光 | 私有1895.24MiB，守卫未触；原精确相等验证因保存浮点差1.657e-14 FAIL，不用后测冲抵 |
| V4专项full03 | 验收器同时持双输出/全图误差/双TIFF读回，私有2.356GiB、工作集2.233GiB，资源FAIL保留 |
| V4专项stream04 | 同完整像素/数值门槛，验收器分带比较及时释放，无产品算法改动；私有1.082GiB、工作集1.067GiB，保护PASS。只能证明该验收器减少副本 |

[独占原值](evidence/interaction/release03-exclusive/arrows.json) · [曝光原值](evidence/interaction/release03-exclusive/exposure.json) · [工具原值](evidence/interaction/release03-exclusive/color-drags.json) · [GPU资源失败及复验](04_GPU_BACKEND.md)。这些实测只涵盖指定样片和流程，不证明5000份不同真实高像素RAW长时稳定、项目关闭后所有native/GPU内存都完全归零或全产品无泄漏。整卡瞬时峰和显存不能归给本程序；V4按进程GPU counter实测及漏采局限另见GPU报告。

[第五包modes05](evidence/continuous/modes05.json) · [view06](evidence/continuous/view06.json) · [第五包GPU](evidence/gpu-release/release05/full.json) · [第五包混合库](evidence/mixed/summary-release05.json)；[第四包modes03](evidence/continuous/modes03.json)与[modes04](evidence/continuous/modes04.json)继续保留。早期view01–04的退出/守卫及后续第四包view05原结果见 [view尝试清单](evidence/continuous/view-attempts.json)；上述view02是实际停止事件，不能因后来模式/view核验通过而抹去。它提示该取证流程在2GiB回归预算下未通过，尚不足单凭一次峰值认定产品泄漏，也不能把失败自动归为验收器无关问题。新view06具体交互由工作流报告单列，不据单次峰值差异声称代理修复解决全部内存风险。第三包箭头/滑杆和早期GPU数据仍只是原轮次，不改称新包。

`StudioResourceBudgetTests`两项在第五包全仓 [candidate.tsv](evidence/tests/final05/candidate.tsv) 均Passed，旧结果保留；覆盖硬件/压力软目标不改硬上限、按类LRU/在用保护/命中统计，不做真实低内存或GTX1650硬件压力。第五包新增4个代理生命周期方法均PASS，但全仓仍97失败、91未运行，含复杂蒙版预算与临时文件清理占用两项旧通过回退，不能因局部预算通过宣称资源已全面稳定。当前结论为 **PARTIAL**：已改善接入资源的预算与租约，仍须把legacy RAW母片、普通源/显示缓存、全部缩略/在线选片及GPU实际资源逐步统一，并验证多模块同时打开和长时间商业拍摄。

## 文档脚本格式核对

本次`git diff --check a5148284..HEAD`查到六处脚本EOF多空行（interaction Driver/Observer、release02 summarize、release03-exclusive run-tools/summarize、preview run）。先计算原文件SHA-256并在仓库可读文本中检索，未发现匹配这些整文件摘要的引用；现有JSON引用的是运行日志、TRX、输入/输出、包和二进制，均保留。仅删EOF多空行，逐文件断言`TrimEnd(CR,LF)`前后完全相同，不改任何执行语句或运行证据；历史提交仍可取得原格式文件。没有重开UI、重跑像素或更新已存在的结果JSON。
