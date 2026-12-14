# RC6 GPU 后端与 RTX 5060 Ti 实测

## 第七包实测

**PASS** 限 Match V4 Beta 的冻结 sRGB 仿色。第七包 `6d133e28` [七组件](evidence/gpu-release/release07/binding.json)与发行包一致。沿用同一对授权 ARW、相同分析参数和冻结变换，预览和全幅分进程测量。机器在并行执行其他验收，时间仅适合本轮配对比较。RTX 5060 Ti 设备与 ComputeSharp DX12 自检通过，设备建立 259.97 ms，目标解码 653.61 ms，参考解码 417.73 ms，分析 41.18 ms。下表从已有输入开始，单位为 ms。

|最长边|CPU 像素|GPU 像素|上传|计算调用（主机计时）|读回|CPU 到冻结位图|Auto 到冻结位图|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|11.63|5.97|2.08|0.23|0.53|23.71|18.90|
|800|74.60|25.25|7.76|0.69|2.33|77.87|34.56|
|1600|280.31|81.68|28.52|2.24|9.03|297.89|115.42|

[预览原始结果](evidence/gpu-release/release07/preview.json)保留每尺寸 6 对，表中像素项取 5 对预热中位，位图项每模式 4 次中位。各段独立统计。计算列为主机秒表测得的调用耗时，未用 GPU 时间戳单独测量着色器。总耗时还包括主机分类和调度等成本。预览进程累计 CPU 22.22 秒、私有峰值 1312.57 MiB、工作集峰值 1277.05 MiB。在途瓦片取消 4.10 ms，在主机分块边界响应。设备不可用、分配失败和提交失败三项注入都切回 CPU，逐位一致。

[全幅 4608×3072](evidence/gpu-release/release07/full.json)单对处理为 2387.16 → 1199.79 ms，另计编码 230.54 → 206.83 ms，私有峰值 1123.36 MiB，工作集 1112.03 MiB，累计 CPU 22.39 秒。TIFF16 逐像素完全相同的比例为 98.3282%，最大误差 1 码，方向相同，两份 ICC 都为空。实拍交付文件的有效 ICC 核验另见[连续流程](06_WORKFLOW.md)。保留[第六包预览](evidence/gpu-release/release06/preview.json)与[第六包全幅](evidence/gpu-release/release06/full.json)。

**PARTIAL**。本次没有计入 Dispatcher、WPF 绘制或显示器扫描，未证明普通暗室全链路的 GPU 收益。显卡报告容量不能代表进程占用。GTX 1650 未实测。图、线性宽色域和常规调色仍受下文各自的 CPU 路径和准入限制。

## 第五包与早期测量

日期 2026-12-14。第五包产品源 `ab0c8983d8c87851010f5ab9c61cf5d01846a5da`；第四包 `117c79ce`、第三包 `d682de87`、早期源码探针 `c74f684e` 的旧结果完整保留在后文。本专项没有更换 GPU 算法、包版本、处理版本或默认 Stable 引擎。实测由独立进程调用真实产品装配、RAW 解码、Match V4 会话、ComputeSharp DX12 和既有编码器；第三至五包直接引用各自发布目录组件，不重新编译产品源码。

## 摄影师可理解的结果

RTX 5060 Ti 上，**Match V4 Beta 参考仿色**的同图同变换计算确实得到加速。第五包800边长预览，从同一冻结输入计算到WPF位图准备好，中位约 **102 → 53ms**；1600边长约 **334 → 155ms**。这不是全部暗室滑杆性能，也不是屏幕真正画出来的耗时；本测试未提交Dispatcher或采样显示器。第四包 **79 → 36ms / 283 → 101ms** 等旧值保留；第五包此轮预览更慢，不能跨包、构建配置或不同负载相除当算法提速或回退结论。

第四包第一张 320 预览 GPU 冷处理约 **14.44 ms**、CPU **11.54 ms**，仍较慢，设备创建和自检另花 **291.83 ms**。第三包对应 **54.27 / 20.77 ms**、设备 **756.64 ms**；早期 **51.14 / 41.38 ms**、设备 **499.76 ms**，同样保留。不能只报着色器毫秒或把 WPF 显示加速当作整条色彩计算 GPU 化。

## 第五包：顺序复验与真实负载

独立新目录调用既有[发布组件脚本](evidence/gpu-release/run.ps1)，先GPU后混合库，两者不重叠；运行时tests05全量与其它验收并发，非独占性能。第五包 `2.3.0+ab0c8983d8c87851010f5ab9c61cf5d01846a5da` 的[7组件绑定](evidence/gpu-release/release05/binding.json)与发行包一致，原目标/参考SHA前后不变。同一A330/A550 ARW、4608×3072 encoded sRGB RGB16→float32/方向1、冻结变换、.72强度/不保亮度、256样本/24迭代/512瓦片；没有改GPU数学或样片。

实际RTX5060Ti/DX12/ComputeSharp设备创建、自检着色器PASS，专用容量16050MiB、Tier ULTRA，DriverVersion回执仍为空。预览进程设备 **326.08ms**、源解码 **705.94ms**、参考解码 **476.04ms**、GPU分析 **43.46ms**，分析无回退，均在表外。冷320 CPU **16.54ms**、GPU **16.00ms**，原值保留。

| 实际尺寸 | 预热CPU像素 ms | 预热GPU像素 ms | 会话CPU到位图 ms | 会话Auto到位图 ms |
|---|---:|---:|---:|---:|
|320×213|11.70|6.81|23.23|16.40|
|800×533|80.73|22.91|101.74|52.74|
|1600×1067|287.22|99.01|333.54|155.20|

仍每尺寸6对、冷0保留/暖5中位，会话每模式全部4次中位，18像素对/24会话全部原门槛PASS。三尺寸最大差 **3.2783e−6 / 2.9914e−6 / 3.3118e−6**、非有限0；位图准备不等于Dispatcher提交/屏幕绘制。完整同图单对CPU **2221.50ms**、GPU **1083.15ms**，编码另 **250.23 / 349.72ms**；全幅设备 **273.98ms**、源解码 **650.55ms**、分析 **36.15ms**，不算入已冻结输入的会话值。

全幅mean **8.5512e−8**、P95/P99带上界 **2.9802e−7 / 4.7684e−7**、max **7.2345e−6**、非有限0；TIFF16 **98.3282%** 像素逐位一致、全部≤1码，方向/空ICC一致，PASS。CPU/GPU各自浮点及TIFF hash与第四包相同；不能写成两后端逐位相同或一般ICC已验证。

预览私有 **1308.87MiB**、工作集 **1279.27MiB**、CPU累计 **22.61s**；全幅私有 **1.099GiB**、采样工作集 **1.086GiB**（OS峰1.087GiB）、CPU累计 **25.22s**。20ms采样，2GiB保护PASS，无强制GC；未采第五包进程显存/引擎占用，容量不是占用。三种注入继续CPU回退逐位一致；预取消CPU **.5006ms**、Auto **.1306ms**，真实瓦片取消 **7.7717ms**，比第四包3.6955ms慢，如实保留；host边界取消不代表kernel抢占。五个错误工作域仍拒绝，只有受支持冻结sRGB Match V4 Beta实际GPU；线性/ACES、Stable、蒙版和全节点未因此支持GPU。

[第五包预览](evidence/gpu-release/release05/preview.json) · [第五包全幅](evidence/gpu-release/release05/full.json) · [绑定](evidence/gpu-release/release05/binding.json)。CPU/GPU及导出收益均只在本轮同图同变换口径评估，不将第五包代理生命周期/发布安全修复归因为GPU算法提升。

## 第四包：发布组件与数值复验（历史保留）

第四包 `2.3.0+117c79ce34c0bf00c3658062fb7b71abf80da38b`；[绑定](evidence/gpu-release/release04/binding.json) 的7个产品/后端/解码组件SHA与保全的 [package04.json](evidence/package04.json) 一致。第三包原绑定另与保全的 [package03.json](evidence/package03.json) 核对一致，没有用新包覆盖旧证据。复用同一发布组件探针、同一Sony DSLR-A330/A550独立ARW输入、4608×3072 encoded sRGB RGB16→float32/方向1、同变换/参数/强度与512瓦片；来源和参考前后SHA保持。不是A7M4/A7S3样片，也没有重标宽域为sRGB。

RTX5060Ti设备创建、自检着色器、DX12/ComputeSharp实际执行PASS，报告专用显存容量 **16829644800字节（16050MiB）**，Tier=ULTRA；这是设备容量，不是进程显存占用。回执DriverVersion为空，不将早期驱动版本字段冒填本轮。预算1024/4并行字段不改变本测显式512、逐瓦片执行的事实。预览进程设备 **291.83ms**、源解码 **659.03ms**、参考解码 **429.13ms**、GPU分析 **30.86ms**；分析无回退，以上启动成本均在表外。

| 实际尺寸 | 预热CPU像素 ms | 预热GPU像素 ms | 会话CPU到位图 ms | 会话Auto到位图 ms |
|---|---:|---:|---:|---:|
|320×213|12.50|5.81|23.91|15.07|
|800×533|65.07|20.43|79.42|36.04|
|1600×1067|273.45|94.27|283.35|101.45|

每尺寸6对中冷第0对保留、暖5对中位；会话各模式完整4次中位，包含源SHA校验、上传/保护分类/计算/读回、RGB24适配和冻结BitmapSource。不是Dispatcher/真实绘制时延，亦不把独立取中位的子阶段相加重构总时长。18像素对、24会话全部原数值门槛PASS，最大通道差320/800/1600分别 **3.2783e−6 / 2.9914e−6 / 3.3118e−6**，非有限0；非CPU/GPU逐位相同。

全幅另进程单对，设备 **221.26ms**、源解码 **611.83ms**、分析 **35.27ms**；CPU会话 **2396.16ms**、GPU **1047.14ms**，编码另为 **206.54 / 225.84ms**。单对不是多轮中位。逐32行完整像素校验mean **8.5512e−8**、P95/P99保守带上界 **2.9802e−7 / 4.7684e−7**、max **7.2345e−6**、非有限0，PASS。TIFF16 **98.3282%** 像素逐位一致，全部≤1码，方向同、ICC同为空；浮点和TIFF各自hash与第三包一致。空ICC一致不证明一般ICC链路。

| 第四包独立进程资源 | 私有峰 | 采样工作集峰 | CPU累计 | 2GiB保护 |
|---|---:|---:|---:|---|
|预览/回退/取消|1317.25MiB|1282.21MiB|20.72s|PASS|
|全幅/流式逐像素TIFF读回|1.104GiB|1.087GiB|21.31s|PASS|

20ms采样，预览OS PeakWorkingSet64为1282.25MiB；无强制GC。私有峰较第三包预览1301.00MiB、全幅1.099GiB略高，原值保留。CPU累计不是CPU占用率或墙钟；本轮未采按进程显存/引擎占用，不拿早期显存计数填充。运行时全仓/其他验收存在并发负载，系统缓存及设备预热条件不同，**本表只支持第四包内同输入CPU/GPU比较，不证明跨包算法加速或所有工作负载均获益**。

三种注入Unavailable/Dispatch/Allocation均CPU回退且逐位一致，PASS；预取消CPU **.3996ms**、Auto **.1276ms**；真实全幅瓦片取消 **3.6955ms**（host瓦片边界，非内核抢占），PASS，此值比第三包 .7412ms慢，未隐藏。Linear sRGB、Linear ProPhoto D50、ACEScg、scRGB、PQ五个错误标签执行前拒绝；实际GPU仍仅受支持冻结sRGB Match V4 Beta，三线性空间/全节点CPU路径没有因此变成GPU管线。GTX1650、真实驱动重置/显存耗尽、一般ICC及屏幕呈现仍UNVERIFIED。

[第四包预览原值](evidence/gpu-release/release04/preview.json) · [全幅原值](evidence/gpu-release/release04/full.json) · [来源绑定](evidence/gpu-release/release04/binding.json)。下节第三包及早期失败完整保留，不混并样本选取最好值。

## 第三包：发布组件复验（历史保留）

来源为 Release win-x64 自包含包、产品版本 `2.3.0+d682de87f7ec42b19043eabb75cc80a892d57f9e`。独立探针引用解包后的产品 DLL；[绑定](evidence/gpu-release/binding.json) 中 7 个产品/后端/解码组件 SHA-256 均与保全的 [第三包发行manifest](evidence/package03.json) 一致，来源、参考原件前后 SHA 未变。[工程](evidence/gpu-release/PackageGpu.csproj) 只编译同一验收器和 ClosureMetrics，未重编产品；[隔离复跑脚本](evidence/gpu-release/run.ps1) 要求新目录并先核验发布组件哈希。原始 [预览](evidence/gpu-release/preview.json) 与 [全幅](evidence/gpu-release/full.json) 独立进程各一轮，不与早期两轮合并。

输入、变换、强度、瓦片及数值门槛沿用下文。实际样片为 Sony DSLR-A330/A550 的两份独立 ARW，**不是 A7M4/A7S3**。源 4608×3072、RGB16→float32、encoded sRGB、方向 1；实际分析使用 GPU，无 CPU 回退。预览进程源解码 **1017.31 ms**、参考解码 **632.28 ms**、分析 **89.88 ms**，均在下表之外。

| 实际尺寸 | 预热 CPU 像素 ms | 预热 GPU 像素 ms | 会话 CPU 到位图 ms | 会话 Auto 到位图 ms |
|---|---:|---:|---:|---:|
| 320×213 | 20.92 | 7.36 | 36.19 | 21.33 |
| 800×533 | 116.61 | 33.75 | 134.00 | 61.10 |
| 1600×1067 | 468.79 | 104.99 | 510.77 | 130.56 |

像素列为每尺寸冷第 0 对之后 5 对中位；会话列沿用每模式全部 4 次中位（不删第 0 次），包含源 SHA 核验、像素执行、RGB24 适配与冻结 WPF 位图。三尺寸最大浮点通道差仍分别 **3.2783e−6 / 2.9914e−6 / 3.3118e−6**，非有限 0，数值门槛 PASS。1600 Auto 位图适配中位 **17.76 ms**；host 阶段不是 GPU timestamp，不与早期自定义构建作算法归因。

全幅另开进程：设备创建 **416.76 ms**、源解码 **952.80 ms**、分析 **48.54 ms**；单对会话 CPU **3916.31 ms**、GPU **1741.90 ms**，编码另为 **353.80 / 311.54 ms**。全幅不是多次中位，GPU 此轮也慢于早期 `stream04` 的 1004.75 ms，原值不替换。逐 32 行完整检验的 mean **8.5512e−8**、P95/P99 保守带上界 **2.9802e−7 / 4.7684e−7**、max **7.2345e−6**、非有限 0，PASS。TIFF16 所有像素≤1码，**98.3282%** 像素逐位一致；方向相同，两边 ICC 同为空，只证明该输出，不证明一般 ICC 流程。CPU/GPU 浮点和 TIFF 各自哈希与早期 `stream04` 相同。

| 第三包独立进程资源 | 私有峰 | 采样工作集峰 | CPU 累计 | 2 GiB 保护 |
|---|---:|---:|---:|---|
| 预览/回退/取消 | 1301.00 MiB | 1291.40 MiB | 29.61 s | PASS |
| 全幅/流式逐像素 TIFF 读回 | 1.099 GiB | 1.087 GiB | 30.28 s | PASS |

每 20 ms 采样；预览另记录 OS `PeakWorkingSet64` 约 **1292.84 MiB**。CPU 时间为累计处理器时间，不是 CPU 占用率或墙钟。第三包**未独立采集按进程显存/引擎占用**，不能把后文早期显存计数填入第三包资源实测。

第三包再验三种注入：不可用/派发异常/分配异常均回 CPU、逐位相同，PASS；预取消 CPU **0.6606 ms**、Auto **0.1511 ms**，真实全图瓦片执行中取消 **0.7412 ms**（host 瓦片边界，非内核抢占），PASS。五种错误工作域标签在执行前拒绝，PASS；不等于这些域得到 GPU 实现。GTX1650、驱动重置、实际显存耗尽、屏幕绘制及一般 ICC 的第三包验收仍 UNVERIFIED。

以下各节除“实际调用范围”和明确源码边界外，数值均为**早期源码探针**，保留其构建、冷启动反例及资源失败，不冒充第三包成绩。

## 实际调用范围

| 计算 | 正式路径与当前实际后端 |
|---|---|
| RAW 解码/嵌入预览 | Sdcb.LibRaw/native/既有 Sony 解码分支，CPU；本轮没有 GPU RAW 解码 |
| Stable 仿色、曝光/色温、曲线、肤色、蒙版、DAG | 既有 C# CPU/并行 CPU 路径；Graph2 分支结构不代表 GPU 图调度 |
| WPF 图片合成/控件 | WPF 显示加速由系统渲染层承担，不能算 Match 算法在 GPU 上 |
| Match V4 Beta 分析 | `MatchV4BackendResolver` 注入 `Dx12ColorMatchComputeBackend`：pairwise kernel GPU，保护与 Sinkhorn 等仍有 CPU 部分 |
| Match V4 Beta 像素变换 | 真 DX12 `PixelTransformShader`，上传 RGB/CPU 保护分类、分瓦片、读回后才生成位图 |
| 高精度导出 | 适用冻结 RAW 的 V4 路由可执行同变换后编码；普通 RAW/ICC/其他图仍走各自既有 CPU 路径 |
| Core `GpuColorMatchComputeBackend` / `GpuCapabilityDetector` | 未注入平台后端时不可用占位，不代表 GPU 成功；App 的正式装配使用真实 DX12 resolver |
| 三线性工作空间与 ACES/PV7 | 有 CPU 数学/研究调用，未形成三空间 GPU 全管线；PV7 仍研究关闭 |

产品入口沿用普通暗室“帮助与诊断 → 旧版工作区 → 高级 → 匹配引擎 → Match V4 Beta”，Auto/Cpu 显式选择。需要冻结高精度 RAW、参考及受支持的调整栈；普通默认仍 Stable。`SupportsExperimentalV4Stack` 拒绝不支持的组合，保留上张有效预览，不能据 Beta 可执行宣称完整节点图 GPU 支持。

本轮专项还发现 `TetherReferenceModeViewModel` 的 V4 临时结果转显示位图后未 Dispose。已由预览改动精确补齐 `using var matchedPixels = result.Pixels`，冻结源和其他持有者不受影响。没有借强制 GC 掩盖生命周期。

## 共同输入与门槛、早期探针方法

- 目标为 RC5 已授权 Sony ARW B，SHA-256 `5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd`；参考为 A，独立内容。只读原件，实验输出全部隔离。原片、TIFF、路径和照片像素未提交；输出只有指标/哈希。
- 目标正式解码 **4608×3072**、RGB float32 来自真实 RGB16、encoded sRGB、方向 1，单幅 float 缓冲 **162 MiB**。用产品 `PreviewMaster` 生成 320/800/1600 输入，同一尺寸 CPU/GPU 使用同一份浮点输入。
- `MaximumRepresentativeSamples=256`、`SinkhornIterations=24`、`TileSize=512`、强度 .72、keep luminance=false，其余保护参数相同。同一冻结分析/变换供 CPU/Auto 执行。分析为 GPU，无回退；首轮源解码 1500 ms、参考解码 624 ms、分析 77 ms，单独记录，不塞进预热像素表。
- 每尺寸 6 对交替 CPU/GPU，第 0 对冷启动保留，后 5 对给中位；产品会话每模式 4 次，中位取中间两项均值。第二次独立进程完整复验，没有混并两轮样本。
- 原 `ClosureMetrics.Compare` 门槛不变：mean≤1e−5、P95≤3e−5、P99≤5e−5、max≤1e−4、非有限值 0。三种模拟故障则要求与 CPU 逐位相同。
- GPU 子阶段来自既有 backend host stopwatch，不是 GPU timestamp queries。`device.For`/`CopyTo` 的驱动同步可能把等待分布到调用阶段；着色器“compute”不能脱离整段 wall time解释。

## 早期源码探针：两轮预览结果

首轮预热像素 wall time，包括分类、上传、计算、读回及瓦片拼接；第二轮独立结果见括号。单位 ms。

| 边长/实际尺寸 | CPU | GPU | CPU分类 | 上传 | compute 调用 | 读回 | 瓦片 |
|---|---:|---:|---:|---:|---:|---:|---:|
| 320 / 320×213 | 42.46（42.05） | 7.73（7.49） | 2.88 | 2.45 | .28 | .79 | 1 |
| 800 / 800×533 | 250.81（257.60） | 33.07（35.45） | 14.38 | 9.58 | .95 | 3.01 | 4 |
| 1600 / 1600×1067 | 1005.78（1050.77） | 124.13（130.22） | 57.52 | 30.98 | 2.78 | 9.73 | 12 |

每列各取中位，不能直接相加还原总中位。GPU 最大浮点通道差三尺寸分别 3.2783e−6、2.9914e−6、3.3118e−6；所有预览门槛 PASS、非有限 0。CPU/GPU 不是逐位相同，不能写成无误差。

产品会话会重新完整 SHA 核验原 RAW，随后 CPU/GPU 处理、RGB24 显示适配和 `BitmapSource.Create`/Freeze；完整到位图的中位：

| 边长 | 首轮 CPU→Auto | 第二轮 CPU→Auto |
|---|---:|---:|
| 320 | 58.60→23.33 | 59.61→23.95 |
| 800 | 296.00→80.15 | 308.55→84.14 |
| 1600 | 1148.64→268.42 | 1177.45→276.21 |

其中 1600 Auto 的显示适配和 WPF 位图阶段约 132–141 ms，已接近/超过 GPU 处理段；这解释了不能按纯 shader 比率宣称用户能快数百倍。真正 Dispatcher 提交、WPF 绘制、屏幕首光 UNVERIFIED。

## 早期源码探针：全幅与 TIFF16

原 `full03` 两对全幅 CPU/GPU 为 9328/1044 ms、8449/920 ms。最大浮点差 **7.2345e−6**、mean **8.5512e−8**、P95 **2.6822e−7**、P99 **4.1723e−7**，两轮输出各自 hash 稳定。编码/读回 TIFF16：98.3282% 像素完全相同，全部像素最大差≤1码，方向同；两侧 ICC 为空且相同，这不证明通用 ICC 转换。

**full03 的资源验收 FAIL。** 探针同时保留双输出、整图误差数组和两份 TIFF 完整读回，私有峰 **2.356 GiB**、工作集峰 **2.233 GiB**，超过保留的 2 GiB 回归标准。原始 JSON 的 `status:PASS` 只来自当时数值检查，不能据此把整体列为 PASS；`resources.twoGiBGuardRespected:false` 与原回执一起保留。

独立新进程 `stream04` 只优化验收器内存：逐 32 行调用同一个 ClosureMetrics，取各带 P95/P99 的最大值作为更保守上界，仍检每个像素；编码后及时释放两幅输出；`TiffStreamValidator` 完整逐行读回比较所有 RGB16、同样≤1码门槛，文件哈希也流式。**不修改产品、不用强制 GC、不减少像素。** 重新完整执行同一 4608×3072 输入，CPU **8389.79 ms**、GPU **1004.75 ms**；CPU/GPU TIFF SHA 与 full03 一致，所有像素指标与原结果相同，P95/P99 上界更严格且通过。私有峰 **1.082 GiB**、工作集峰 **1.067 GiB**，2 GiB 保护 PASS。这个结果证明验收器改动减少了副本，不能声称整个应用所有大图已受控。

[预览第一轮](evidence/gpu/results01.json) · [第二轮](evidence/gpu/results02.json) · [汇总](evidence/gpu/summary.json) · [full03 原资源超限](evidence/gpu/full03.json) · [stream04 完整复验](evidence/gpu/stream04.json)

## 早期源码探针：取消、故障与工作空间

PASS：两轮产品会话预取消均传播 `OperationCanceledException`；CPU约 .65–.70 ms、Auto约 .16 ms。真实 GPU 全图瓦片执行开始后取消，观察到异常约 1.00–1.01 ms，未向调用方发布完整结果。这是在 host tile 边界观察，不是 GPU kernel 抢占延迟或 UI 响应。

PASS：在既有 `IMatchV4PixelBackend` 测试缝注入不可用、派发异常、分配异常，实际原因分别 BackendUnavailable/ExecutionFailure/OutOfMemory；三次回 CPU、输出逐位相同、变换/处理代次保持；不可用未派发，其余一次。未模拟真实驱动重置或人为耗尽显存，不能把注入等同硬件故障实机。

| 工作域 | 本轮实际结论 |
|---|---|
| encoded sRGB RGB16→float | 上述 GPU 预览、全幅、TIFF16实际 PASS |
| Linear sRGB | 与冻结 sRGB 主图标签不符，实际进入 GPU 前拒绝；未GPU实现 |
| Linear ProPhoto D50 / ACEScg | 同样实际拒绝；既有三空间 CPU 数学不是 GPU 实现 |
| scRGB / Rec.2100 PQ | 同样拒绝；WPF中间格式不能代替 HDR GPU 输出 |

保留原 PV4 线性 ProPhoto D65→显示映射与受管文档 ProPhoto D50 的区别。没有擅自将宽域源贴 sRGB 标签做比较，没有启用研究 PV7。

## 早期源码探针：资源与显存预算

RTX 5060 Ti 16311 MiB、驱动 610.88；真实设备创建、自检着色器 PASS。backend 报告 ULTRA/1024 边预算，但本测显式 512，实际每张最多一瓦片在 GPU 上执行；`ParallelTiles=4` 是预算字段，不能当作此实现实际4路并发。512² 的 source RGBf32+分类 int+output RGBf32 理论 **7 MiB**，加中间/驱动/着色器开销另计；全图 float source/output 在 CPU，未整个塞入 VRAM。

预览首轮20ms进程内采样私有峰 **1285.98 MiB**、工作集 **1297.46 MiB**，CPU累计46.48秒；第二轮私有 **1289.48 MiB**、工作集 **1299.62 MiB**、CPU50.50秒。与墙钟不同，CPU并行可超过墙钟。原全幅超限与流式复验如上，均未强制GC。

第二轮另有45条外部按 **PID+创建身份+可执行文件路径** 核对的 Windows GPU counters：专用显存峰 **23.89 MiB**、共享峰 **30.46 MiB**，单引擎瞬时最高 **1%**。读 counters 本身使间隔较长，短 GPU dispatch 可能漏采，不能推断持续占用低或当作功耗积分；没有把整卡其他应用的 4GB 显存归给光镜。[按进程资源原值](evidence/gpu/resources02.json)

GTX1650 本轮不可用，保留旧公司实测为历史，不能当作本机 RC6 回归。该硬件仍应另验设备、tile预算、取消与全部门槛。

## 上游、许可与复跑

开工前实际读取 ComputeSharp 固定 `40dbe40de0b1eafb570e2af43f78bcdbffdcc00a` 的 `GraphicsDevice.cs`、`BufferExtensions.cs` 和 MIT LICENSE，核对默认设备、硬件能力、buffer 传输与生命周期。运行仍用仓库 **ComputeSharp 3.2.0**，没有把 main 升级进产品。[来源与源码绑定](evidence/gpu/bindings.json)。MIT 许可归属义务保持，现有包发布链不变；未移植 darktable/vkdt/RapidRAW GPL/AGPL 算法。

[GpuProbe.csproj](evidence/gpu/GpuProbe.csproj) 复用旧 GpuProbe 产品装配和 ClosureMetrics，新增尺寸/阶段/资源/位图/全幅流式比较。以下为复跑入口：`$source/$reference` 指向上述两份授权不同原件，`$out` 是不存在的新 JSON，输出目录预先建立。不能改传其他私人照片。

```powershell
dotnet build docs/architecture/rc6/evidence/gpu/GpuProbe.csproj -c RC6Gpu
$probe='docs/architecture/rc6/evidence/gpu/bin/RC6Gpu/net10.0-windows10.0.19041.0/GpuProbe.dll'
dotnet $probe $source $reference $out
# 另一个新JSON/隔离目录运行全幅，保留所有输入和门槛
dotnet $probe $source $reference $fullOut stream
```

早期探针初始缺 `System.IO` 引用编译失败已修正；原 build.log 保留本机。早期该探针构建成功0错、2个既有 Onboarding 未读参数警告，不是第三包整仓构建成绩。第三包发布组件回执见文首，后者也未测屏幕绘制。此专项只有 CPU/GPU Match V4 的实际测量，没有把结果扩展成全部暗室计算、全节点或全部色彩空间的 GPU 支持；最终 EXE 运行与屏幕显示另以发行报告为准。
