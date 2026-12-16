# RC8.2 PV8 DX12 正式有限子集

状态 **PARTIAL**。本轮新增正式ComputeSharp DX12入口；不是把WPF显示加速称作GPU调色。CPU算法、旧PV4/5/6、解码、ICC和导出数学不改。仅PV8、三线性工作域、无空间蒙版/范围限定的曝光、对比度、相对白平衡Bradford及Normal/Multiply/Screen/Darken/Lighten GraphMix可走GPU。曲线、高光/阴影/饱和等当前整图回退CPU，不遗漏参数，不重复转工作域。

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
