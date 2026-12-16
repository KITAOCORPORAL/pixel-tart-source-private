# RC8.2 PV8 DX12 正式有限子集

状态 **PARTIAL**。本轮新增正式ComputeSharp DX12入口；不是把WPF显示加速称作GPU调色。CPU算法、旧PV4/5/6、解码、ICC和导出数学不改。仅PV8、三线性工作域、无空间蒙版/范围限定的曝光、对比度、相对白平衡Bradford及Normal/Multiply/Screen/Darken/Lighten GraphMix可走GPU。曲线、高光/阴影/饱和等当前整图回退CPU，不遗漏参数，不重复转工作域。

第五候选的[正式后端实测](evidence/gpu/release05/summary.json)与[逐算子结果](evidence/gpu/operators05/summary.json)已在本页末段分列。15 个图的最大绝对差 9.54×10⁻⁷，27 条算子路径各测 3 次。1600 像素含几何和 ICC 时自动路径更快，320 和 800 更慢。五类故障回退逐 float 一致。以下开发期与旧版本数字用于对照。

## 输入输出合同与执行

输入为原有几何采样后的RGB32F线性ProPhoto D50文档，原片已作相机WB、黑位及输入配置；无alpha，方向在原有取样中解释。先转所选工作域（sRGB D65、ProPhoto D50或ACEScg AP1 D60），执行DAG，再一次转回D50，最后调用原LCMS显示变换。有限负值和超白不裁切，无新相机Kelvin或C1精度结论。CalibrationEligible=false。

`LinearGraphV8` 从CPU同一预计算float系数导出只读计划：输入/层端口、曝光增益、对比度、白平衡矩阵、组和节点强度。shader按拓扑执行真实分支，不将连线展平。每块一次上传、一次shader、一次读回，连续兼容节点及共同祖先保留GPU槽位。32节点以上保守CPU，原产品64节点能力不缩减。

默认块上限262144像素；资源按实际槽数限制到64MiB和专用显存1/32的较小值，单实例串行入队，不抢用共享默认device的释放权。每块资源using释放；无跨项目整图纹理缓存。App持有注册lease，OnExit退休；已取出的后端由在途调用持有，新调用恢复CPU。GPU资源失败返回CPU从未改写的原文档重新算，取消直接向上传播，不当失败继续CPU。中间和最终非有限值拒绝，错误保留通道位置。

正式接线限无下采样且≥65536像素的交互代理；全幅下采样仍按原CPU“先算后平均”，避免对比度顺序变化。普通Region/保存/导出仍CPU，已确认订单不静默切换数学后端。整图GPU阶段额外内存先走既有资源预算，拒绝时回CPU逐行路径；无强制GC。

## 固定开源资料、许可证与准入

先复读像素门禁和RC7已准入[节点数值合同](../rc7-company/evidence/linear/NODE_COMPARISON.md)。没有改变曝光/对比度/WB/混合定义，GPU是该CPU版本的替代执行器；不复制GPL实现。网络raw端点连接重置后通过GitHub Contents API核实当前固定源，失败记录不删除。[来源清单](evidence/gpu/references.json)

- OpenColorIO `056325d88424627381572baa039c297ec9411de3`，`src/OpenColorIO/ops/matrix/MatrixOpGPU.cpp::GetMatrixGPUShaderProgram`，对角乘/矩阵/偏移区分；BSD-3-Clause。当前CPU源抓取403，旧固定`6918fad3` CPU源和LCMS/Colour/OIIO独立执行证据仍保留，不把失败说成新比较完成。
- darktable `20afd29eb3497dfbdf73eebbab369c0f91c132c3`，`src/iop/exposure.c::process_cl/process` 与`data/kernels/basic.cl`，CPU编译scale传GPU、完成后更新处理白值；GPL-3.0-or-later，仅研究队列、域和系数一致性，不引入代码或二进制。
- ComputeSharp 3.2.0，NuGet记录固定commit `9a7c9e0c755bf68447f7293e5729547750fe6be3`，MIT；沿用现有依赖和发行许可，无新增运行时包。DX12资源barrier参考Microsoft官方文档，本机抓取摘要记录在总研究来源，不手动绕过ComputeSharp状态管理。

既有独立数学对照来自OCIO2.4.2、OIIO3.0.6.1、OpenCV4.10、Colour0.4.6和LCMS2.12，24,609个包含RAW/负值/超白样本54项；本轮不把该历史执行冒充新跑。当前Python3.12未具齐这套旧3.13研究依赖，独立工具整套复跑未完成。GPU本轮实际按原产品CPU float基准逐值比较，精度和边界见下。

## 真机与回归

已授权A550 ARW副本SHA-256 `5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd`，既有正式解码至线性D50，4608×3072；原片前后摘要相同。15个三域×混合组合，连续5算子DAG，加入负数/中性/超白，CPU float及保存重开GPU摘要比较通过，最大绝对差9.54×10⁻⁷、按max(1,|CPU|)缩放最大差4.18×10⁻⁷，无NaN/Inf。[第三次真机数值](evidence/gpu/probe03.json)

|代理长边|CPU点算 ms|DX12整体 ms|CPU含几何/ICC ms|Auto含几何/ICC ms|
|---:|---:|---:|---:|---:|
|320|5.30|3.82|33.57|29.72|
|800|27.89|9.26|139.12|104.80|
|1600|107.73|70.01|541.43|538.86|

以上三次暖运行中位，另一次冷运行完整记录，GPU“整体”包含设备获取、资源分配、上传、dispatch及读回。上表含ICC的产品入口仍不含Dispatcher/真实屏幕刷新；并发存在其他RC8.2工作，不作普遍速度保证。1600整体收益很小；第一轮曾更慢，原数据[第一轮](evidence/gpu/probe01.json)/[第二轮](evidence/gpu/probe02.json)保留。上传、主机shader调用、读回逐次在回执中，不将主机调用称独立GPU时间戳。[汇总](evidence/gpu/summary.json)

1MiB低预算、2048像素上限、32块执行误差通过，峰资源约197KiB；仅预算路径，不冒充GTX1650真机。预取消及在途分块取消通过；设备创建/读取和主机分配不承诺即时抢占。真实驱动复位和显存耗尽未制造。Core专项28/28通过、0跳过，包含CPU原有线性图/域/WB/旧曝光、注册退休、模拟分配失败CPU回退、取消不上转CPU、蒙版及非子集拒绝；[回归清单](evidence/gpu/core-tests.json)。首轮缺独立数值路径跳过1项，补正确只读数据路径后28通过，未放松断言。

正式WPF Release构建0错误、4个既有警告；纯shader/probe成功构建为0错误，初期编译器规则问题修正且日志保留。当前尚非最终发布包或真实原生窗口GPU验收，没有A7M4/C1、公司1650实机、全尺寸GPU导出和PV8曲线GPU结论。

## 复跑

使用新本机输出目录，所有构建放外置临时根，原片只读：`dotnet build evidence/gpu/Pv8GpuProbe.csproj -c Release --artifacts-path <外置构建目录> -o <外置bin> -p:ProductDir=<RC8普通发布组件目录>`，随后`Pv8GpuProbe.exe <授权ARW副本> <不存在的结果目录>`。完整源码见[探针](evidence/gpu/Program.cs)。不要在真实用户图库故障注入。

## 正式冻结包 8bc42f85 复核

**PASS，限定本节范围。** 使用已核验归档 `8bc42f8587f52e8362aedb66e17e015678868252`，ZIP SHA-256 `500f5ab67980755cf4752be094e400502e1d221a97ba77d22eabf6e6d6cbefc9`。只构建隔离辅助宿主，直接引用包内Core、DX12、ComputeSharp和LibRaw/LCMS；9个实际加载组件摘要逐一与发布清单和解压目录一致。源A550副本摘要不变，宿主构建0警告0错误。[绑定](evidence/gpu/release/binding.json) · [完整结果](evidence/gpu/release/result.json)

同一五节点DAG/参数、三工作域×五种混合共15组，含负数/超白；CPU float最大绝对误差9.54×10⁻⁷、按max(1,|CPU|)缩放4.18×10⁻⁷，无NaN/Inf；GPU序列化重开hash一致。低预算1MiB/2048像素上限32块通过，计算槽位峰197,092B、最大误差1.49×10⁻⁷。实际App注册后的相同接口被辅助宿主调用，非WPF显示硬件加速，亦不是最终EXE实体鼠标操作。

|长边|CPU点算 ms|DX12整体 ms|上传 ms|主机dispatch ms|读回 ms|CPU含几何/ICC ms|Auto含几何/ICC ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|4.74|3.92|1.52|.28|.78|34.00|39.57|
|800|28.03|15.35|6.07|1.00|4.72|136.44|126.75|
|1600|108.77|36.45|18.57|1.96|8.20|544.85|488.35|

三个暖运行中位，另一次冷运行保留。存在全仓/DPI并发，不能称独占性能；320完整预览反而更慢，不能只报shader快。计时不含Dispatcher、实际绘制或显示器扫描。[汇总](evidence/gpu/release/summary.json)

实际产品Preview入口注入不可用、分配失败、dispatch失败、NaN输出和错误尺寸五类后，每例后端调用1次，回CPU成品逐float相同，源文档hash不变；因此未重复工作域/ICC转换。第六例强制取消向上传播，未吞为CPU续算。物理驱动复位/显存耗尽未制造。实际GPU预取消及在途分块取消也通过；本轮原探针cancelMs在结果序列化时才读取，而新增故障回退检查发生在两者间，因此这个数字包含额外工作，不报告为取消时延。未来复跑脚本已在额外检查前冻结计时，不为修正计时额外重跑。

[进程守卫](evidence/gpu/release/guard.json)：exit0、2GiB停止器未触发，私有峰1611.76MiB、工作集峰1442.06MiB；按本PID采样专用显存43.91MiB、共享33.46MiB，非整卡且可能漏短峰。15组每个兼容DAG各块一次上传/读回，中间节点留GPU。新版组合限定器/曲线等仍整图CPU，未扩大为全PV8 GPU。

### 同包RAW全幅节点及缓存

原RC6 `raw-final06` 工具原样绑定本包六组件，无API或断言修改，构建0警告0错误。既有encoded-sRGB Graph2、真实A550 4608×3072；800代理缓存/无缓存逐float相同，命中冷/中段/末/首/重载0/2/4/0/4，独立串行相同。全尺寸不走代理缓存，保存前后两次TIFF16完整摘要均 `6776cdb9f4e919db71c63ef1e8d0d78174ad4d943386d9b973080cc743ec87ca`，与RC6历史及RC8第五包相同。像素/方向/ICC逐字节一致，ICC仍空；这是CPU旧域全精度回归，不冒称PV8 GPU全幅导出或客户ICC交付。[绑定](evidence/gpu/release/nodes-binding.json) · [数值](evidence/gpu/release/nodes-result.json)

并发负载观测全幅2982.43ms、重载3208.45ms，私有峰1422.72MiB、工作集峰1441.22MiB，2GiB守卫未触发。源原件完整，所有TIFF与工作文件仅留新本机隔离目录。本组进程已全部退出，释放后续性能独占窗口。

复跑入口：[发布GPU](evidence/gpu/release/run-release.ps1)与[原RAW节点](evidence/gpu/release/run-nodes.ps1)。指定已核验Release、授权RAW和不存在的本机Root；构建仅在Root。Python依赖沿用本机已评估psutil，不装全局。所有JSON无真实路径、照片、账号或凭据，包内组件hash与输入hash可审计。

## 正式第二包 53116ee7 复核

**PASS，独立新运行。** 源码 `53116ee796790196144caf9aaa2bf6d52457c623`，ZIP SHA-256 `385497131ce3f5d5d326fb0936f272ce9b62cd9f7dbba7edcd8ea7875c0903f6`。新本机 `gpu-release02` / `nodes-release02`，没有以首包结果充当第二包。沿用上节两个已准备脚本，9个实际加载组件再次逐一对照第二包清单及解压文件；原件摘要前后不变，两个独立辅助宿主各0警告0错误。正式产品没有重编译或改动。[绑定](evidence/gpu/release02/binding.json) · [完整新结果](evidence/gpu/release02/result.json)

三工作域×五种混合十五组、连续5节点DAG及负值/超白CPU float对照：最大绝对差9.54×10⁻⁷、按max(1,|CPU|)缩放4.18×10⁻⁷，无NaN/Inf；同配方重开GPU hash相同。五种强制不可用/分配/dispatch/非有限输出/错误尺寸，在实际Preview入口各调用后端1次后回CPU，结果逐float等、输入文档hash不变，没有重复颜色转换；强制取消上抛，未转CPU。物理驱动复位与显存耗尽仍未制造。

|长边|CPU点算 ms|DX12整体 ms|上传 ms|主机dispatch ms|读回 ms|CPU含几何/ICC ms|Auto含几何/ICC ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|4.51|26.35|1.76|.30|.97|30.75|30.37|
|800|27.67|15.86|7.97|.81|2.87|141.37|150.03|
|1600|106.45|46.48|21.73|3.49|10.98|548.25|472.46|

以上每项分别取三次暖运行中位，完整逐次保留；不同阶段中位不能直接相加。320整体含设备获取/资源与调度开销，显著大于上传/dispatch/读回之和；800实际完整预览反而变慢，不隐藏该结果。全量与DPI并行，不能宣称独占性能、版本净收益、滑杆时延或WPF实际帧率。[第二包汇总](evidence/gpu/release02/summary.json)

预取消与在途分块取消均通过。第二包脚本在额外强制回退检查之前冻结取消计时，本轮在途 **17.7725ms**；包含主机设备/缓冲分配和瓦片边界等待，不等于GPU内核抢占。第一包无效计时口径保留，没有用第二包数字回填首包。

1MiB低预算/2048像素上限32块通过，槽位峰197,092B、最大误差1.49×10⁻⁷；非GTX1650真机。进程guard exit0、2GiB未触发，私有峰1609.79MiB、工作集峰1418.36MiB，按PID专用显存43.91MiB、共享33.46MiB，可能漏短峰。[本轮守卫](evidence/gpu/release02/guard.json)

旧域RAW节点工具同包六组件绑定，真实4608×3072 A550，全尺寸TIFF16两次完整文件摘要均 `6776cdb9f4e919db71c63ef1e8d0d78174ad4d943386d9b973080cc743ec87ca`，与首包和历史一致；像素/方向/ICC逐字节相同，ICC仍空。800代理缓存与无缓存逐float相同，命中0/2/4/0/4、独立串行相同；原片和已有成品不改写。并发观测全幅4002.87ms、重载4102.88ms，私有峰1422.66MiB、工作集峰1442.29MiB，2GiB守卫未触发。[节点绑定](evidence/gpu/release02/nodes-binding.json) · [本轮节点数值](evidence/gpu/release02/nodes-result.json)。仍限encoded-sRGB Graph2 CPU全精度，不能换称PV8 GPU导出或客户ICC交付。

第二包全部测试程序已退出，本组没有活动实例。本节与 `evidence/gpu/release02` 六份摘要只记录第二包验收。原件/工作文件/日志仅本机；结果已检查不含私有路径、邀请链接、账号或凭据。

## 正式第三包 d5f856a8 复核

**PASS，独立新运行。** 源码 `d5f856a8d6bebf41e4a9148be0aac1747d397f71`，ZIP SHA-256 `53ab569daf990381f2e66d7361a1d087bb2c10aac26f3c4a2410d35ac0331eaa`。新本机`gpu-release03` / `nodes-release03`直接引用本包，不复用前两包结果。9个实际加载组件逐一核发布清单与文件，原片前后摘要相同，两个辅助宿主0警告0错误。正式产品没有重编译或改动。[绑定](evidence/gpu/release03/binding.json) · [本轮完整结果](evidence/gpu/release03/result.json)

三工作域×五种混合十五组、连续5节点与负值/超白CPU float比较，最大绝对差9.54×10⁻⁷、按max(1,|CPU|)缩放4.18×10⁻⁷，无NaN/Inf；重开GPU hash相同。五类强制不可用/分配/dispatch/NaN/尺寸错误各到真实Preview入口一次并回CPU，结果逐float等、原文档不变；强制取消上抛，未转CPU。物理驱动复位和显存耗尽未制造。

|长边|CPU点算 ms|DX12整体 ms|上传 ms|主机dispatch ms|读回 ms|CPU含几何/ICC ms|Auto含几何/ICC ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|5.07|5.13|2.06|.32|.90|33.96|41.48|
|800|29.81|12.05|5.39|.63|2.31|137.70|118.65|
|1600|116.97|39.17|16.95|1.74|11.14|550.97|473.25|

每项分别取三次暖运行中位，保留冷轮和逐次数据，不将分段中位相加。320完整Auto仍比CPU慢；全量、DPI及业务并行，本轮不称独占性能、版本净收益、滑杆/实际绘制或屏幕刷新时延。[汇总](evidence/gpu/release03/summary.json)

预取消与在途分块取消通过，额外故障检查前冻结计时，本轮在途 **18.2213ms**，含主机设备/分配及瓦片边界等待，不等于内核抢占。1MiB低预算/2048像素上限32块、槽位峰197,092B、最大误差1.49×10⁻⁷；非GTX1650真机。进程exit0，2GiB guard未触发，私有峰1610.73MiB、工作集峰1417.60MiB，按PID专用显存40.89MiB、共享32.34MiB，采样可能漏短峰。[本轮守卫](evidence/gpu/release03/guard.json)

原RC6旧域RAW节点工具绑定第三包六组件。A550 4608×3072全幅两次TIFF16完整摘要均`6776cdb9f4e919db71c63ef1e8d0d78174ad4d943386d9b973080cc743ec87ca`，与历史及前两包一致；像素/方向/ICC逐字节相同，ICC仍空。800代理缓存/无缓存逐float等、命中0/2/4/0/4、独立串行相同。并发观测全幅3069.44ms、重载3434.38ms，私有峰1422.08MiB、工作集峰1440.20MiB，2GiB guard未触发。[节点绑定](evidence/gpu/release03/nodes-binding.json) · [本轮数值](evidence/gpu/release03/nodes-result.json)。仍限encoded-sRGB Graph2 CPU全精度，不能换称PV8 GPU全幅导出或客户ICC交付。

本组程序全部退出。仅本节和`evidence/gpu/release03`六份脱敏JSON更新；原片/工作文件/完整日志仅本机，不提交Git、不改产品。`verify-candidate.py`已对第三包锁与GPU/节点部分实际只读检查通过，业务/全量总自检由各对应证据完成后统一执行。

## 第三包逐算子误差与位置（补充证据）

**PASS，27条最小可达路径，不替换既有15组组合。** 同第三包`d5f856a8`，独立辅助宿主0警告0错误，直接引用发布包CPU float及真实DX12后端；9组件摘要再核包清单与解压文件。每条1次冷、2次暖，共81次真实DX12，均有非零瓦片。A550副本每223像素取1个，共63,479个D50线性RAW样点；另加12个明确标记的黑、近零、18%灰、白、类肤色、红衣、蓝紫、黑布、白衣、负值、超白及有符号近零数值点。后者并非实测肤色、布料、传感器数据或C1对照。[绑定](evidence/gpu/operators03/binding.json) · [完整逐路径/位置/逐轮](evidence/gpu/operators03/result.json) · [汇总](evidence/gpu/operators03/summary.json)

所有路径最大绝对差4.7684×10⁻⁷，按max(1,|CPU|)缩放最大1.1921×10⁻⁷，无非有限值；每路径分别保存RAW/数值点的max、mean绝对差，最大/平均相对差、近零通道数量和绝对差，以及最坏像素/通道、CPU/GPU值。绝对差最大位于ACEScg的Normal/Lighten路径超白数值点R（并列时结果保留首个）。真实RAW最大绝对差1.1921×10⁻⁷。绝对误差为0时位置仅是并列首通道，不能解释为异常像素。

相对误差只对|CPU|≥10⁻⁶计数，低于该阈值另报绝对差；最大相对差1.9125%，位于ACEScg Screen的RAW原像素(329,382) G，说明接近零的分母会放大比例；不得隐藏该比例或将其当作全图百分比误差。低于阈值通道最大绝对差2.0844×10⁻⁸。门禁仍按绝对/缩放误差与finite判断，没有降低原有精度要求。

路径边界：非D50曝光、对比、WB及混合包含产品D50→工作域→D50矩阵，发布API不能剥离矩阵误差与耗时。`identity-roundtrip`是恒等节点路径，输出槽等于输入时可直接保留原文档；其零误差不能证明独立矩阵往返精度。GraphMix最小不同输入为+0.5EV分支与原输入、混合强度0.37，含曝光及矩阵，不能换称纯混合kernel。曝光单路径+0.75EV、对比40、WB温度20/色调10；五混合为Normal/Multiply/Screen/Darken/Lighten。没有新增依赖、改产品或扩展GPU支持范围。

下表仅两次暖观测的分段中位；与全仓/DPI/业务并行，不作独占吞吐或版本净收益判断。主机dispatch不是GPU timestamp，分段中位不可相加为端到端，不含WPF绘制、显示器刷新或最终导出。

|工作域|最小路径|RAW最大绝对差|数值点最大绝对差|暖上传 / 主机dispatch / 读回 ms|
|---|---|---:|---:|---:|
|LinearProPhotoD50V2|identity-roundtrip|0|0|1.928 / 0.189 / 0.636|
|LinearProPhotoD50V2|exposure|0|0|2.994 / 0.480 / 0.914|
|LinearProPhotoD50V2|contrast|5.96E-08|1.863E-09|4.239 / 0.589 / 2.786|
|LinearProPhotoD50V2|wb|2.98E-08|2.384E-07|2.260 / 0.331 / 1.315|
|LinearProPhotoD50V2|mix-Normal|5.96E-08|1.192E-07|4.335 / 0.392 / 1.479|
|LinearProPhotoD50V2|mix-Multiply|2.98E-08|2.384E-07|2.340 / 0.306 / 1.486|
|LinearProPhotoD50V2|mix-Screen|5.96E-08|5.96E-08|1.433 / 0.305 / 0.607|
|LinearProPhotoD50V2|mix-Darken|2.274E-13|0|1.402 / 0.214 / 0.630|
|LinearProPhotoD50V2|mix-Lighten|5.96E-08|1.192E-07|3.006 / 0.513 / 0.968|
|LinearSRgbD65|identity-roundtrip|0|0|5.989 / 0.302 / 3.791|
|LinearSRgbD65|exposure|1.192E-07|2.384E-07|2.860 / 0.246 / 0.747|
|LinearSRgbD65|contrast|1.192E-07|2.384E-07|9.608 / 0.621 / 3.629|
|LinearSRgbD65|wb|5.96E-08|5.96E-08|3.696 / 0.424 / 1.385|
|LinearSRgbD65|mix-Normal|1.192E-07|2.384E-07|2.725 / 0.395 / 0.686|
|LinearSRgbD65|mix-Multiply|8.941E-08|1.192E-07|1.481 / 0.196 / 0.654|
|LinearSRgbD65|mix-Screen|1.192E-07|1.192E-07|1.517 / 0.194 / 0.649|
|LinearSRgbD65|mix-Darken|1.49E-08|1.49E-08|1.685 / 0.297 / 1.373|
|LinearSRgbD65|mix-Lighten|1.192E-07|2.384E-07|2.999 / 0.332 / 3.061|
|ACEScgAP1D60|identity-roundtrip|0|0|3.413 / 0.311 / 0.635|
|ACEScgAP1D60|exposure|1.192E-07|2.384E-07|1.121 / 0.161 / 0.580|
|ACEScgAP1D60|contrast|8.941E-08|1.192E-07|5.037 / 1.141 / 1.245|
|ACEScgAP1D60|wb|5.96E-08|2.384E-07|2.188 / 0.200 / 0.724|
|ACEScgAP1D60|mix-Normal|8.941E-08|4.768E-07|1.308 / 0.161 / 0.654|
|ACEScgAP1D60|mix-Multiply|5.96E-08|2.384E-07|4.267 / 0.947 / 3.245|
|ACEScgAP1D60|mix-Screen|8.941E-08|2.384E-07|1.179 / 0.201 / 0.679|
|ACEScgAP1D60|mix-Darken|1.49E-08|5.96E-08|1.333 / 0.178 / 0.579|
|ACEScgAP1D60|mix-Lighten|8.941E-08|4.768E-07|1.727 / 0.673 / 0.666|

本组guard exit0，2GiB停止器未触发，私有峰449.36MiB、工作集峰472.55MiB，非整机内存/显存；本组不新增显存实采，结果中的PeakDeviceBytes仅后端槽位预算。RAW摘要前后不变，辅助进程已退出，照片与中间像素仅保留本机隔离副本。[守卫](evidence/gpu/operators03/guard.json) · [复跑入口](evidence/gpu/operators03/run.ps1)。复跑仅要求已核验Release、授权RAW、新Root及既有psutil；结果/证据不包含私人路径与照片。
## 正式第四包 a654bd2d 复核

**PASS，独立新运行。** 源码`a654bd2dc92e1511fa240e637e28bd9072e9f884`，ZIP SHA-256`06bc297051a1522862abc509d2811503cb692fb93eb2fc9dc11564a5f83a144c`，853文件验包一致。新本机`gpu-release04` / `gpu-operators04` / `nodes-release04`，均直接引用第四包；实际加载9组件核包清单与文件，原A550副本摘要前后不变。三个辅助宿主各0警告0错误，不重编正式产品，不用第三包结果替代。[绑定](evidence/gpu/release04/binding.json) · [完整结果](evidence/gpu/release04/result.json) · [汇总](evidence/gpu/release04/summary.json)

原三域×五混合15组保持，连续5节点与负值/超白CPU float比较：最大绝对差9.5367×10⁻⁷、按max(1,|CPU|)缩放4.1723×10⁻⁷，无NaN/Inf；GPU同配方重开一致。真实Preview入口强制不可用、分配、dispatch、NaN及尺寸错误五类，各后端1次后从未改输入回CPU，结果逐float等；第六类取消上抛，未转CPU。物理驱动复位和显存耗尽未制造。

|长边|CPU点算 ms|DX12整体 ms|上传 ms|主机dispatch ms|读回 ms|CPU含几何/ICC ms|Auto含几何/ICC ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|8.90|18.12|5.43|0.31|0.80|33.44|59.39|
|800|30.28|11.87|5.96|0.70|2.48|138.12|122.25|
|1600|120.41|86.53|39.37|7.25|24.59|596.93|550.91|

每项为三次暖运行中位，另存冷轮与全部逐次数据。全量回归/DPI并行，不能作独占吞吐、版本净收益、滑杆或WPF实际帧率结论；320完整Auto比CPU慢，不隐藏。主机dispatch不是GPU timestamp，分段中位不能相加为总耗时。

预取消、在途分块取消通过；故障检查前冻结计时35.4242ms，包含设备/分配与瓦片等待，不等同GPU内核抢占。1MiB/2048像素低预算32块，槽位峰197,092B、最大误差1.4901×10⁻⁷，非GTX1650真机。GPU进程exit0，2GiB guard未触发；私有峰1436.64MiB、工作集1248.94MiB，按PID采样专用显存43.91MiB、共享33.46MiB，采样可能漏短峰。[本轮守卫](evidence/gpu/release04/guard.json)

同包逐算子27×3真实DX12再测通过，63,479 RAW样点和12个明确未校准D50数值点不变；最大绝对4.7684×10⁻⁷、缩放1.1921×10⁻⁷、非有限0，相对误差近零口径与最坏位置仍逐路径保留。相对最大1.9125%（ACEScg Screen原像素329,382 G），|CPU|<10⁻⁶改报绝对差，近零绝对最大2.0844×10⁻⁸。恒等槽短路不能证明矩阵独立往返；非D50算子含原产品进出矩阵，混合含+0.5EV分支，均不能剥离成纯kernel；不将数值点称实测肤色/C1。[逐算子绑定](evidence/gpu/operators04/binding.json) · [完整逐路径](evidence/gpu/operators04/result.json) · [汇总](evidence/gpu/operators04/summary.json) · [守卫](evidence/gpu/operators04/guard.json) · [复跑](evidence/gpu/operators04/run.ps1)。该进程exit0、私有448.72MiB/工作集453.20MiB，2GiB未触；槽位预算不是显存实采。

原RC6旧域节点工具绑定本包六组件，真实A550 4608×3072，两份全尺寸TIFF16完整摘要仍`6776cdb9f4e919db71c63ef1e8d0d78174ad4d943386d9b973080cc743ec87ca`，与前三包及历史一致；像素/方向/ICC逐字节相同，ICC仍空。代理缓存/无缓存逐float等、命中0/2/4/0/4、独立串行相同。并发全幅3062.12ms、重载3285.24ms；仍限encoded-sRGB Graph2 CPU全精度，非PV8 GPU导出或客户ICC交付。[节点绑定](evidence/gpu/release04/nodes-binding.json) · [节点结果](evidence/gpu/release04/nodes-result.json) · [外层守卫](evidence/gpu/release04/nodes-guard.json)。原工具内资源峰及外层包含构建/宿主的逐进程采样均保留，2GiB未触。

SelectionApi同源正式Release程序集使用`solution04`、`--no-build`无筛选执行，四项均通过：评论版本/幂等/跨相册隔离、业主授权再提交及重启保留双确认、被超越操作不可假恢复、操作不可复用于不同照片/评论。原2GiB guard+进程trace口径，exit0，4/4，结果仅本机`tests04/service/run.trx`与`run.json`，未修改solution04或既有tests04构建。此为服务测试，不能替代微信真机/正式上线。

本组所有辅助进程已退出，没有失败后抹除或额外重复压测。新增第四包独立证据，前三包完整保留。原片、TIFF、完整日志、服务数据库仅本机隔离目录；提交证据已核不含私人路径、图片、账号、链接或凭据。正式GPU/旧节点复跑仍使用前述发布脚本，独立新Root。
逐算子原工具的固定scope字符串仍写Third packaged，原结果未改写；第四包实际绑定以binding/result的Core与DX12摘要及sourceCommit为准，均已核对a654bd2d，不能只凭该旧标签认定包代。

## 正式第五包 6b5c42c5 复核

**PASS，独立新运行。** 源码`6b5c42c532e333beef0a3a280a065aa8d8a6ef47`，ZIP SHA-256`74c2b1cb2f311b4db3a64005a4349053d2e70c2fbc21942a79cead646fb90626`，853文件验包一致。显式新HEAD与release05、solution05锁定；新本机`gpu-release05` / `gpu-operators05` / `nodes-release05`直接引用本包，不复用第四包观测。实际加载9组件核包清单/解压文件，原A550副本摘要不变，三个辅助宿主各0警告0错误。正式产品与已有tests05/build未重编或修改。[绑定](evidence/gpu/release05/binding.json) · [完整结果](evidence/gpu/release05/result.json) · [汇总](evidence/gpu/release05/summary.json)

原三域×五混合15组保持，连续5节点与负值/超白CPU float比较：最大绝对差9.5367×10⁻⁷、按max(1,|CPU|)缩放4.1723×10⁻⁷，无NaN/Inf；GPU同配方重开一致。实际Preview入口强制不可用/分配/dispatch/NaN/尺寸错误，各后端1次后从未改输入回CPU，结果逐float等；取消上抛，未转CPU。物理驱动复位和显存耗尽未制造。

|长边|CPU点算 ms|DX12整体 ms|上传 ms|主机dispatch ms|读回 ms|CPU含几何/ICC ms|Auto含几何/ICC ms|
|---:|---:|---:|---:|---:|---:|---:|---:|
|320|4.57|4.22|1.59|0.25|0.81|32.75|38.75|
|800|54.36|57.47|24.39|1.82|12.18|233.61|255.88|
|1600|108.50|39.33|18.94|1.93|9.70|542.26|468.07|

以上三次暖运行中位，保留冷轮与全部逐次数据。全量/DPI并行，不能作独占吞吐、版本净收益、滑杆或WPF实际帧率结论；320及800完整Auto比CPU慢，如实保留。主机dispatch不是GPU timestamp，分段中位不能相加为总耗时。

预取消与在途分块取消通过，故障检查前冻结计时62.3377ms，含设备/分配及瓦片等待，非GPU内核抢占。1MiB/2048像素低预算32块，槽位峰197,092B、最大误差1.4901×10⁻⁷，非GTX1650真机。GPU进程exit0，2GiB guard未触；私有峰1611.47MiB、工作集1418.63MiB，按PID采样专用43.91MiB、共享33.46MiB，可能漏短峰。[守卫](evidence/gpu/release05/guard.json)

逐算子27×3真实DX12新测通过，63,479 RAW样点和12个明确未校准D50数值点不变；最大绝对4.7684×10⁻⁷、缩放1.1921×10⁻⁷、非有限0。相对最大1.9125%（ACEScg Screen原像素329,382 G），|CPU|<10⁻⁶改报绝对差，近零绝对最大2.0844×10⁻⁸。每路径max/mean及位置、两次暖观测和冷轮完整保存。恒等槽短路不证明独立矩阵往返；非D50算子含原产品进出矩阵，混合含+0.5EV分支，均不能剥离成纯kernel；不将数值点称实测肤色/C1。[绑定](evidence/gpu/operators05/binding.json) · [完整逐路径](evidence/gpu/operators05/result.json) · [汇总](evidence/gpu/operators05/summary.json) · [守卫](evidence/gpu/operators05/guard.json) · [复跑](evidence/gpu/operators05/run.ps1)。exit0，私有449.04MiB/工作集453.07MiB，2GiB未触；槽位预算不是显存实采。原工具固定scope仍写Third packaged，原结果未改写；新binding/实际Core与DX12 SHA已核为第五包，不能只凭旧标签判包代。

原RC6旧域节点工具绑定本包六组件，真实A550 4608×3072，两份全尺寸TIFF16完整摘要仍`6776cdb9f4e919db71c63ef1e8d0d78174ad4d943386d9b973080cc743ec87ca`，与第四包及历史一致；像素/方向/ICC逐字节相同，ICC仍空。代理缓存/无缓存逐float等，命中0/2/4/0/4，独立串行相同。并发全幅2996.81ms、重载3258.94ms；仍限encoded-sRGB Graph2 CPU全精度，非PV8 GPU导出或客户ICC交付。[节点绑定](evidence/gpu/release05/nodes-binding.json) · [节点结果](evidence/gpu/release05/nodes-result.json) · [外层守卫](evidence/gpu/release05/nodes-guard.json)。内外层资源峰保留，2GiB未触。

SelectionApi同源现有`solution05` Release，测试程序集ProductVersion与SHA先核，`--no-build`无筛选执行4/4通过：评论版本/幂等/跨相册隔离、业主授权再提交及重启保留双确认、被超越操作不可假恢复、操作不可复用于不同照片/评论。原2GiB guard+进程trace，exit0，guard 2.875秒，原始结果仅本机`tests05/service/run.trx`、`run.json`及`binding.json`，未修改solution05或tests05/build；不是微信真机/正式上线。

五阶段原验收与汇总核验全部通过，本组程序已退出，没有失败后抹除或额外重复压测。仅第五包独立证据与本节新增，前四包完整保留；原片/TIFF/完整日志/服务数据库只留本机。11份JSON已解析及脱敏核验，不含私人路径、图片、账号、链接或凭据。入口脚本在本机`artifacts/rc82-local/validate-gpu-service05.ps1`，需显式完整SourceCommit与新Root，不覆盖既有结果。
