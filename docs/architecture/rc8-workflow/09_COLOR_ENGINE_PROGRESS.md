# RC8 色彩引擎与 RAW 进展

状态 **PARTIAL**。本轮在 RC7 公司成果上继续开发，保留其 PV8 线性 sRGB D65、ProPhoto D50、ACEScg AP1 D60、Bradford 和 CPU DAG。没有修改节点像素公式、前端 RAW 解码、原生依赖、ICC 变换或默认处理版本，没有将旧曲线／HSL／肤色解释成线性工具。RC7 已有证据见 [PV8 说明](../rc7-company/02_WIDE_GAMUT_PIPELINE.md)，不能作为 RC8 新发布包的验收。

## 本轮实际产品改动

- **PASS，产品边界。** `LinearRgbColorScience.Convert` 现在先校验来源和目标域，再返回同域恒等值。以往 `sRGB→sRGB` 或未知枚举同域会绕过支持检查。有效三域的同域转换仍逐值完全相等，有限负值和大于 1 的值仍保留。
- **PASS，色彩诊断。** 通过已经随包的 Little CMS 2.12 `cmsCIE2000DeltaE` 暴露 CIEDE2000 测量。新接口仅诊断同一参考条件下的 CIELAB 色对，不参与渲染；拒绝 NaN／无穷，继承现有本机库 SHA-256 检查和并发租约。没有引入新的 ICC 解析器或运行时依赖。
- **PASS，旧域肤色工具可用性。** 正式原生暗室的肤色面板增加「从照片取样肤色目标」。以已有取样坐标映射和当前节点之前的输入读取 sRGB 颜色，调用原有 OKLab 变换，设置范围中心、目标色相／色度／明度。三轴均匀度保持原值，一次取样进入一个撤销步骤。它没有改变肤色算法或皮肤判定，不自动排除同色衣物，不代表肤色已迁移到 PV8。
- **PASS，采样退栈。** 修复已有取样任务未释放 `RangeNodeInputResult.Processing` 的路径；新结果在释放前复制唯一 RGB 样本。返回前再次核对当前原片、变体、节点、堆栈、取样模式、代次、锁及只读，Esc 或切换后旧结果不得写回。近中性、过暗及高光端点取样保守拒绝。RAW 的采样使用已有 768 长边代理，空间滤镜不声称与全幅逐像素完全一致。

代码为现有正式工程的修改，界面并非另建演示。全部图片和私有工作文件只留本机隔离目录。

## 标准与独立检查

[公开资料和文件摘要](evidence/color/references.json)记录：DaVinci Resolve 20 官方 Beginner Guide 的串行节点、先选后改、单节点旁路；RawTherapee 固定 `ed85e662` 的 `rtgui/batchqueue.cc` 保存来源与参数文件、队列持久化和取消。前者为专有公开文档，后者 GPL-3.0，仅研究交互及任务身份，不移植实现。

新增 CIEDE2000 不自行重写公式，复用已许可、已部署的 LCMS 2.12 `924a020d`（MIT），对照 Colour 0.4.6 `0c6f868c` 的 `delta_E_CIE2000`（BSD-3-Clause）。本机研究依赖不进入发行包。Sharma、Wu、Dalal 的官方补充表共 34 对值，三者使用相同 Lab 数值和 kL=kC=kH=1。

|检查|本轮结果|
|---|---|
|产品 LCMS，34 对正向、反向、同值|PASS，逐对对照；非有限及已释放对象拒绝|
|LCMS 与参考表最大绝对差|0.00004949898，符合原表四位小数精度|
|Colour 与参考表最大绝对差|0.00004949898|
|LCMS 与 Colour 最大绝对差|4.44×10⁻¹⁶|
|D50／D60／D65 九个方向|PASS；已知白映射到目标白，普通／负值／超白 XYZ 与 LCMS 比较及逆向往返|
|旧三工作域、线性图及输出裁切回归|包含在开发期 Core 27/27，无失败|

[完整标准数值](evidence/color/ciede-reference.json) · [可复跑比较脚本](evidence/color/ciede-reference.py) · [开发期测试回执](evidence/color/development-tests.json)。复跑研究脚本需要本机 Colour 0.4.6、NumPy、SciPy、官方 34 对数据文件和已有受控 `lcms2.dll`。它不读取 RAW，也不是相机或 C1 精度验证。

## 正式控件与保存回归

新肤色套件及既有颜色范围／节点回归，普通 Release WPF 测试宿主中 **10/10 PASS**，私有 Win32 桌面执行，不操作输入桌面。新页面用例通过真实按钮 AutomationPeer 启动吸管，经照片视口映射的正式处理函数取样，设置色相均匀度 35，保存、完全重读同一工作文件并核对活动变体及完整渲染 RGB 字节相同。输入为隔离的 96×64 合成色块，**不等于摄影肤色质量验收或实体鼠标点击**。[取样参数与重开摘要](evidence/color/skin-page-result.json)

首次页面测试遗漏按钮异步调用后的 Dispatcher 等待而失败，补 ApplicationIdle 等待后在新根运行通过。原失败保留，未混成最终成绩。第一次 WPF 启动命令被既有只接受 `dotnet test` 的工具拒绝，没有启动测试；随后修正参数另建目录。前两次构建遇到并发工作流代码尚未补完，错误与后续成功分别保留。本节是开发期专项，最终全仓和自包含包来源见发布报告。

## 未完成与限制

- PV8 曲线、HSL、肤色、胶片仍需各自的域／算法版本、两份固定源码的独立数值准入，以及真实输入的预览／重开／导出回归；不因新增吸管放开旧工具。
- 未获得可信同片 C1 成片及完整配方，不能宣称达到 C1 色彩水平或相机色卡精度。
- 真实 A7 IV、特殊 YCbCr、低显存 GTX1650 是 RC7 公司机已有结果，本轮家用机未据旧结果冒称重验。当前本机已核对 i7-14700KF、约 64GB、RTX5060Ti；冻结后的 GPU 复验另见末节。
- 本轮未更改高光重建或恢复已被解码器裁切的通道，没有绝对 Kelvin、实体相机、HDR 屏或物理色卡新增结论。

专业节点进展见 [节点及交互附录](NODES_AND_INTERACTION.md)。

## 发布候选复核

第五候选 `311c220b` 的 [GPU、CPU 回退和入口专项](GPU_AND_ENTRY.md)覆盖 RTX 5060 Ti 上的 Match V4 Beta。相同变换、输入及参数，1600 长边预览从已有像素到位图的 CPU / Auto 中位为 282.88 / 107.86 ms，全幅算法单次 2251.10 / 1060.00 ms。TIFF16 读回最大差 1 码，三个故障回退逐 float 相同。设备初始化、解码和普通窗口绘制不在这两组数值内。此次有其他回归负载，不能用该数据推断 PV8 或屏幕帧率。PV8 三种线性域仍由 CPU 处理。

[第五版真实节点控制](evidence/color/graph-page05-final.json)在 A550 的线性 ProPhoto 变体执行并行分支、改线、混合、撤销、模式切回及重开。另一个全幅编码 sRGB 图的 TIFF16 重开保持[字节一致](evidence/color/nodes-release05/result.json)。该探针未嵌 ICC。项目交付中 60 份嵌入 ICC 的图片来自[另一条已验输出路径](evidence/delivery/independent-check05.json)，不能把两个结论互换。

## 旧文档色彩风险

第五版[独立图像复核](evidence/tests/isolated-imaging05.json)为 28/34。与公司 [RC7 旧 CMS 记录](../rc7-company/09_TEST_RESULTS.md)相比，12 个合成 CMS 仍有相同的 5 个失败。涉及 Display P3 预期读为 sRGB、旧文档缺颜色状态及版本、叠加混合读为正常、即时输入缺颜色文档。`CreateManagedColorVariantAsync` 的部分路径仅在 `WHOLE_APP_DIAGNOSTIC` 下编译，未开启此开关绕过普通发行行为。旧工作文件未生成，无法继续它的独立重开。两项硬编码的历史 Canon 样本测试没有可核验的准入资料。含旧配方、指定 P3 交付或复杂混合的订单，应先核对成片色彩空间和外观，勿直接覆盖原方案。

[固定输入与方向检查](evidence/tests/imaging-metrics05.json)在三份嵌入 sRGB 的大图副本上覆盖方向 1、6、8，WIC 原生缩放、ICC、方向变换后的像素与实际画布读取一致。固定输入 PNG 和 TIFF 解码像素摘要相同，JPEG 单独记录。没有据此推断相机色彩科学或 C1 等效。
