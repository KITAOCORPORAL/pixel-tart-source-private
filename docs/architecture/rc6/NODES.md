# RC6 专业节点与双模式审计

## 第七包节点复验

第七包 `6d133e28` 直接使用[发布组件](evidence/nodes/raw-final07/binding.json)与原 ARW 副本。[实际结果](evidence/nodes/raw-final07/result.json)中，800 像素长边的首算、改中间左支、改末端、改共享起点、保存重载依次命中 0、2、4、0、4 个缓存。改末端只重算末端，改中间左支则重算左支及末端，独立右支沿用。各阶段全部浮点像素与关闭缓存时相等，三段串行也逐位相等。

4608×3072 的 16 位 RGB TIFF 重载前后完整文件相同，且与第五包相同。进程私有峰 1423.53 MiB，工作集峰 1443.00 MiB，未触发 2 GiB 保护。这组输入是 encoded sRGB，测试图使用曝光分支和 Screen 混合，ICC 为空。不能据此推断三种线性工作域、其他工具或通过全部普通菜单建图也已验证。

[复验脚本](evidence/nodes/raw-final06/run.ps1)沿用第五包数值断言和源码，用发行清单给探针绑定版本并核对六个组件。第六包首次沿用旧脚本时发现回执固定写入第五包版本，弃用该回执，改为核对清单后重建探针并从头复测。[第六包复验](evidence/nodes/raw-final06/result.json)与第七包均通过。菜单与图算法覆盖见下文 30 项矩阵，尚未对色轮、曲线和肤色进行新的双参考数值验证，保留原处理版本。

## 前序审计与设计依据

日期：2026-12-14。基线 RC5 `a5148284605e6cc89f36040c45a4250d330fa568`（产品 `70b59411`）。延续 WPF、Stack schema 2/3、Graph1/2、既有色彩处理版本，未复制外部实现或引入运行库。这里的 PASS 限于列明的自动回归；真实鼠标、五档实体 DPI 和摄影样片颜色质量另验。

第五包源为 `ab0c8983d8c87851010f5ab9c61cf5d01846a5da`、普通Release win-x64；第四包 `117c79ce`、第三包 `d682de87` 及早期节点专项保留各自轮次。第五包全仓为 **4126项：3938 PASS、97 FAIL、91未运行**；第四包历史为4115项3929/95/91。Stage修复和长标题本轮仍PASS，Scene仍FAIL，另保留复杂蒙版预算及文件清理占用两项回退，详见 [逐行测试报告](07_TEST_RESULTS.md)，不能由节点专项PASS替代。

第五包延续下文两处第四包节点/Stage修复，仅另修复交互代理身份的强引用与复制发布归属。`InteractiveSources`输入键/小源别名改弱引用、大图代理物化同格式像素断开隐式母片持有，仍3项/24MiB；四项新增生命周期回归与既有旧代次拒绝用例不等于节点算法新增或全资源已统一。节点合成、图schema、处理版本、色轮/曲线/肤色和工作域准入均未改变，资源细节与早期守卫失败见 [资源报告](RESOURCES.md)。

第五包[同项目五态modes05](evidence/continuous/modes05.json)正常退出：简易/专业展开/收起/恢复/返回保持原图与调整图各自完整1600×1067 hash、胶片条可见、项目非布局字段相等，私有886.15MiB/工作集857.11MiB、守卫未触发。[十态view06](evidence/continuous/view06.json)另验原图按住/释放、曝光修改、撤销/重做/恢复、100%/平移/适应，项目除页签外相等且正常退出，私有1733.78MiB/工作集1554.70MiB。它们是本轮线性B、带观察器的普通EXE验收，不是复杂Graph2全精度所有组合、时延或物理屏幕测量；具体工作流另由06报告解释。第四包modes03/04及早期view守卫失败仍保留原身份，不用新PASS抵消。

## 第四包两处产品修复与实际模式核验

相对第三包，产品只改 `ReferenceColorWorkspaceViewModel.LightPrint.cs` 与 `StudioNodeGraphView.cs`，对应两份WPF测试保留并增强。未改节点合成/RAW/曲线/肤色/色轮算法、处理版本、图schema或缓存预算。

1. **隐藏胶片页重拍后取消**：重拍明确记录当前目标身份；取消在没有像素预览快照但仍处于重拍状态时，也恢复reshoot标志、原配方控制和锁定通知。避免因隐藏页跳过预览而无法还原已提交Stage；不对其他目标套用旧快照。原Stage用例的切换/摘要退休/非法版本断言保留，增强隐藏页不启动新预览、取消后像素/配方不变与重复取消验证，第四包全量PASS。前三包FAIL和独立带行号证据没有改写。
2. **长节点名挤压混合与强度**：卡仍132×88、端口/命中矩形不变；按实际DPI创建单行省略文本，顶部保留强度/锁位置，底部给混合名称留宽，长名裁剪。`LongNodeNamesKeepBlendAndStrengthOnTheirOwnRows`覆盖100/125/150/175/200五档文本约束，第四包全量PASS；是排版修复，不改变像素计算或节点数学。

[四项第四包专项](evidence/targeted04.json)使用正式Release隔离WPF，全部PASS；不额外加进4115总数。第四包91项DPI及106张UiReview、独立175%八状态见 [DPI报告](DPI.md)，离屏/文本度量不能代替物理显示切换或完整鼠标验收。

[modes03](evidence/continuous/modes03.json) 与 [modes04](evidence/continuous/modes04.json) 是**第四包**普通EXE恢复同一已交付线性B配方的两次五态核验：简易→专业展开→收起→恢复→返回简易，胶片条始终可见；原图与调整图均1600×1067，各自整幅WPF像素hash在五态不变，两者不同；保存项目除`darkroom/r54GraphCollapsed`布局外完全相同。专业展开/收起的可用画面高度482/676，简易698；不以整窗截图hash不同误判像素变动。两次正常退出、守卫未触发，分别私有峰1022.07/863.79MiB，工作集1072.41/852.68MiB。

这证明该线性B的模式/布局往返保持同一配方与显示像素，**不是复杂Graph2跨模式全精度验证、交互时延或屏幕光子测量**。`modes02`仍为第三包，不将它重命名为第四包。view系列的缩放/对比/交互探针与模式核验不同；早期view02触发2GiB守卫、其余早期view异常退出均保留在 [资源边界](RESOURCES.md)，后续view05具体结果由工作流报告单列，不能用模式PASS抵消。

## 最终工作域与 GPU 边界

只读复审 `LinearRgbColorScience`、`ProfessionalRawPipeline`、`DocumentWorkingRendererV2`、`MatchV4ProductSession` 及正式 `LocalCompositeEditingAvailable` 门禁，未修改像素算法、处理版本或扩大准入。

| 工作域 | 正式能力与明确限制 |
|---|---|
| encoded sRGB / 历史 SDR | 现有 Graph1/2 与五模式混合走 CPU；本轮开放下文限定节点的强度/蒙版，未变为 GPU 节点图 |
| Linear sRGB D65 | 有公开标准矩阵/Bradford CPU 数学；不是任意工具、Graph2 或 Match V4 的正式全管线 |
| Linear ProPhoto RGB D50 | `ColorState.Version=2` 的 `LinearProPhotoD50V2` 文档 CPU 路径限已准入曝光/相对白平衡/对比度/高光/阴影；明确拒绝 Graph2，不把旧 SDR 工具硬套宽域 |
| ACEScg AP1/D60 | 有 CPU 矩阵数学与研究定义，未形成通用专业图或 GPU 全管线 |
| PV4 RAW Linear ProPhoto D65 | 既有 LibRaw 输入契约，与上行 D50 文档域不同；保留原处理及显示定义 |

第七包发布组件的 RTX5060Ti 数值/全幅/TIFF16/回退复验及保留的旧包数据见 [GPU 报告](04_GPU_BACKEND.md)。真正 DX12 加速仍限 Match V4 Beta 受支持冻结 sRGB 会话；Stable、色轮、曲线、肤色、蒙版和 DAG 仍 CPU。测试前拒绝线性/ACES 等错误标签不代表实现了对应 GPU 工作域。PV4/PV5/PV6 历史定义保持，PV7 与合成 ICC 研究关闭；不据一组参考仿色成绩宣称相机色彩科学或全部节点已完善。

## 本批实际变更

1. `StudioGraphRenderer` 的交互依赖包含处理版本、工作空间、来源位深和显式外部依赖。传入任意坐标或编译蒙版委托，却未提供可验证的依赖身份时，跳过跨请求节点缓存。`ProfessionalRawLocalRenderer.Fast` 的正式调用用冻结几何、原始宽高及现有蒙版契约声明依赖；节点自身蒙版仍在内容签名中。
2. `GraphInteractiveCache` 不再因改名、标签、编辑锁或字典插入顺序丢失命中；启用状态、工具参数、类型、混合、强度、蒙版和父端口签名仍决定失效。命中计数使用原子读写。
3. `LeasedPreviewBufferCache` 从插入顺序淘汰改为最近使用淘汰。源代理缓存也复用该类。清空、驱逐和项目关闭后，正在借用的图像到最后一个租约释放才释放资源。上限不变；节点最多 8 张、最长边 800，最坏像素量约 58.59 MiB，不包括临时渲染、托管对象和 GPU。没有强制 GC。
4. 图画布右键新增“自动排列节点”。按真实依赖深度分列，避让锁定节点，保留连线、节点参数和选中节点。使用共享撤销历史；只是布局，不触发像素重算。

## 原有引擎与数学边界

`StudioNodeGraph.Freeze` 检查 Graph1/2、64 节点/192 边、唯一输入、rgb/base/layer 端口和环路。`RoutedIds` 从输出向上游遍历得到依赖顺序；共享祖先只计算一次。断开的草稿仍保存；任一必需输入未连完整时回到源图，不冒充有效混合。

Graph2 真实执行显式 base/layer DAG，不把分支转成列表。现有 `StudioLayerComposite` 为 **encoded sRGB D65** 浮点、不透明分支结果合成：`base + opacity × mask × (blend(base, layer) − base)`。GraphMix 支持 Normal/Multiply/Screen/Darken/Lighten；旁路 Mix 返回 base。此处“并行”是分支结构，不等于 CPU 同时运行，亦不等于 Resolve Parallel Mixer 的专有合成语义。线性宽域 Graph2 明确拒绝，不能称为三工作空间全图支持。

既有两份固定实现与 4,000 样本对照见 [R54 数值记录](../../validation/r54-node-system-20261028/NODE_COMPARISON.md) 和 [结果](../../validation/r54-node-system-20261028/BLEND_TWO_REFERENCE_RESULT.json)。本批不改变合成、色轮、曲线、肤色或 RAW 数学，未升级其科学准入。新缓存与无缓存逐浮点完全一致的断言实际通过。PV7 与合成 ICC 仍默认关闭研究。

## 30 项节点能力矩阵

“有实现”表示找到正式源码入口；不把源码存在视为该项完整实机通过。

| # | 能力 | 现状及真实计算边界 |
|---|---|---|
| 01 | 创建 | 有：串行插入、并行分支与 GraphMix；显式用户操作 |
| 02 | 删除 | 有：Graph2 下游接 primary/base；不会压平其他分支 |
| 03 | 复制 | 有：普通节点，混合节点及复杂子图复制未实现 |
| 04 | 重命名 | 有：画布 F2，缓存不再因此失效 |
| 05 | 颜色标记 | 有：6 种青绿色系，缓存不再因此失效 |
| 06 | 缩略图 | 有：实际节点输出与已有蒙版缩略图，缺输出显示等待 |
| 07 | 自由拖动 | 有：二维位置持久化；锁定不可移动 |
| 08 | 输入输出端口 | 有：rgb 与显式 base/layer；无通用多格式端口 |
| 09 | 连线/断线 | 有：真实渲染路由，环路/非法端口拒绝 |
| 10 | 串行 | PASS 回归：连线顺序决定像素，列表和布局不决定 |
| 11 | 并行分支 | PASS 回归：共享上游只算一次；目前串行调度分支 |
| 12 | 并行混合器 | PARTIAL：现有 GraphMix，不冒称 Resolve Parallel Mixer |
| 13 | 图层混合器 | PASS Core：五模式、强度、旁路、蒙版现有数值路径；交互限制见下 |
| 14 | 分离/合并 | 未实现通道 splitter/combiner；已有扇出与 GraphMix 不能代替 |
| 15 | 节点分组 | PARTIAL：简易整栈专业组；不支持任意可编辑子图分组 |
| 16 | 复合节点 | 未实现子图封装与展开 |
| 17 | 节点旁路 | 有：普通返回输入，混合返回 base |
| 18 | 整体旁路 | 有：GroupEnabled，关闭返回源图 |
| 19 | 强度 | 有存储/渲染；专业组 UI 可用，支持的显示域节点 UI 已开放；线性/其他类型保留限制 |
| 20 | 独立蒙版 | 有持久化/渲染；支持的显示域节点 UI 已开放；非任意节点 |
| 21 | 范围限定 | PARTIAL：旧取样颜色编辑；独立 HSL/luma 限定器未实现 |
| 22 | 锁定 | 有：仍参与计算，禁止参数/位置/邻边更改；显隐可撤销 |
| 23 | 多选/批量节点操作 | 未实现画布节点多选与批量编辑 |
| 24 | 画布缩放/平移 | 有：0.25–2 倍、适应、布局保存，原生指针本批未验 |
| 25 | 自动排列 | RC6 新增：锁位避让、依赖分列、共享撤销，Core/WPF PASS |
| 26 | 撤销/重做 | PASS WPF：共享历史，自动排列及专业组不另建历史 |
| 27 | 树保存/复用 | 有：schema3 保存 Graph2，旧 reader 明确拒绝未知图；实际保存重开导出 PASS |
| 28 | 跨照片复制 | PARTIAL：整体方案支持；复杂图按类别同步明确拒绝，保留原图 |
| 29 | 节点单独预览 | PARTIAL：实际节点卡输出；未实现任意节点隔离到主画面 |
| 30 | 当前节点前后对比 | PARTIAL：诊断输入/输出可取；尚非正式独立主画面对比入口 |

## 调色工具实际情况

| 工具 | 当前实际路径与缺口 |
|---|---|
| RAW 基础显影 | 既有高精度 RAW 引擎，非任意中间节点可重复解码 |
| 白平衡/曝光 | 已有工具；RAW 链与显示域局部工具分开，不宣称同一物理数学 |
| Primary/四轮 | 现有 OKLab 分区色相/强度（暗、中、高、全局）；不是标准 LGG 或 HDR 轮 |
| Lift/Gamma/Gain、Offset、Log/HDR 分区轮 | 未形成独立参数和算法契约；不得用色阶 gamma 或现有四轮充数 |
| RGB 曲线 | 有 RGB/R/G/B、可移动点、保形三次插值及 LUT 加速 |
| 独立亮度曲线/五种 Hue/Luma/Sat 对曲线 | 未形成独立正式节点 |
| Color Warper | UI 禁用说明“尚未实现”，未接实际网格计算 |
| HSL/亮度限定器 | 独立范围页禁用；旧 ColorRange 为正负取样 OKLab 颜色编辑 |
| 肤色 | 有色相/色度/亮度均匀化，非相机实测肤色校准 |
| 色彩平衡 | 有既有 OKLab 分区实现，与 Primary 命名区分 |
| 清晰度/结构/降噪/锐化 | 既有 Details；专业 RAW 局部链明确不接空间 Details |
| 胶片模拟/参考仿色 | 既有 Film/ReferenceMatch/独立冻结即时胶片路径；新节点库不能代表全部后端准入 |
| LUT/CST/输出变换 | 有其他既有处理及输出管理；当前可编辑图没有独立通用 LUT/CST 节点类型 |
| 局部蒙版 | 已有精确笔迹与源坐标采样；RC6 开放受支持显示域；其他节点继续限制 |

## 双模式与正式入口的关键缺口

`PhotoGradePageView.R54.cs` 将 Graph2 在简易模式安全显示为 38 DIP 锁定专业组，只可显隐和整组强度，点击“专业”返回图编辑。完整 DAG 不会展平；切换工具类别仅改变展示，不能自动创建/选择节点。新 WPF 测试实际验证往返模式后整份序列化数据不变。

**本批定位并修复普通 Release 原有静默功能门禁。** `LocalCompositeEditingAvailable` 先前只有 `WHOLE_APP_DIAGNOSTIC` 为 true，造成图层强度/混合/蒙版看似有入口却不改参数。RC6 在现有显示 sRGB 局部引擎中开放 BasicTone、WhiteBalance、ColorBalance、Levels、Curve、Details、SkinTone、Preset、GraphMix，保留原版数值和持久化格式；只提供已有两参考验证的五种混合。ReadOnly 仍只读、锁仍保护参数、LinearDocumentEditing 仍禁用、独立 RAW 未进入局部模式仍禁用。ReferenceMatch、ColorRange、Film、Develop 和 TransitionBlend 仍不开放新蒙版/强度，避免将全局统计/胶片等未经专门验证的组合扩张。已有历史高阶混合配方仍按原定义渲染，没有迁移。

相应状态通知由预览调度改动在 `TetherReferenceModeViewModel.cs` 共同补齐。Core 算法未改；不把开放既有交互描述成新 RAW 数学、全工作空间蒙版或全精度 GPU 节点。

## 早期节点专项真实验收（原轮次保留）

- PASS：最终 Core 34 通过、0 失败、1 原参考语料缺显式路径跳过（35 总）。其中新增 6 项覆盖中段分支/末端修改局部失效、处理版本隔离、未知委托拒绝复用、UI 信息不失效、LRU 与借用生命周期、自动布局/保存读回逐浮点一致。保留原有全部断言。
- PASS：5 项 WPF，包括新增共享撤销/双模式用例，原图路由、真实预览/保存/重开/PNG 导出一致、四色轮所选节点与示波取消/布局。测试使用 RC6Graph 自定义构建（无 WHOLE_APP_DIAGNOSTIC），不代表正式 Release 全仓成绩。
- PASS 受支持编辑：解除上述有范围的门禁后，4 项旧原样用例通过，包括此前 RC5 的两项蒙版失败，以及 synthetic RAW 的局部蒙版/强度/变体/撤销/重开和 TIFF16 `MaximumError==0`。另外分进程独立重开和新支持域/锁/禁用高阶混合边界随 R53 Stage 组共 15 通过、1 显式图像夹具未配置跳过。最终收紧后再次复验：支持域/锁/RAW TIFF/保存导出 4 通过、旧两项 UI 2 通过、独立进程重开 1 通过。旧失败及首轮输出未配置失败均保留在证据，不混算为最终全仓成绩。
- PARTIAL 视觉：实际查看生产 WPF 控件的 [专业布局](evidence/nodes/OFFSCREEN-pro-1366.png) 与 [四色轮](evidence/nodes/OFFSCREEN-wheels-1366.png)。节点在照片下方、胶片条上方，右侧参数；后者是合成图。另补有合成照片的实际节点预览见 [带照片专业图](evidence/nodes/OFFSCREEN-pro-photo-1366.png)。前者无加载照片不代表黑屏故障。均离屏测试输出，不是普通最终 EXE 实机截图或 DPI 验收。
- 未测：新 GPU 图执行、多分支 CPU 并发、超过 800 的持久节点缓存、真实摄影大图增量的端到端收益、任意节点隔离/子图/分组。最终导出仍执行原有精度路径。

原始 TRX 和日志本机保留 `artifacts/rc6/nodes/tests/`，脱敏逐项结果和哈希见 [tests.json](evidence/nodes/tests.json)。首轮失败与配置复跑分别保留，不相抵。

## 新研究与复用决定

[固定源码及 SHA-256](evidence/nodes/references.json) 是实际 GitHub 文件读取，不是项目名清单。早期公开 Resolve 20 参考手册 URL 仅 HTTP HEAD 验证 200（约 209 MB），不能算阅读手册。最终另以命令行 HTTP GET 实际读取官方 Color 页面正文的 **Work with Nodes**、**Share Grades on Multiple Clips** 及 RAW 段落；[小型引用清单](evidence/nodes/resolve-public-reading.json) 记录响应、正文指纹、章节与简短原句。官方本次把 HTTPS 请求跳到同域 HTTP，回执如实保留，因此不能把该正文指纹称为 TLS 认证的发布签名；未将网页或私有数学移入产品。

已读公开资料可证实的交互仅为：节点编辑器以流程图表达从左输入到右输出；从一个节点输出拖到另一节点输入完成连接；共享节点通过右键保存并命名，再从 Add Node 复用；默认锁定以防跨片误改，解锁后的更改传播到共享片；RAW 解释发生在节点编辑器输入之前。这里只参考显式连线、命名、锁定和前置 RAW 边界，**不据网页推断 Resolve 的并行混合公式、像素精度、缓存或 GPU 调度**。光镜尚无上述共享节点跨片联动，整体方案复制不能充数；保留下文 PARTIAL。

本机设计资料的本轮读取为仓库已有读回，不冒称重新打开全部原始设计包：[R5.4 设计读回](../../validation/r54-node-system-20261028/DESIGN_READBACK.md) 明确第9章与节点 v2 优先，R5.3 外壳延续；[R5.4 实施大纲](../../roadmap/R54_DARKROOM_IMPLEMENTATION.md) 保留 Graph1/2、专业组及历史边界；[R5.5 设计实施映射](../../validation/company-r55-20261030/DESIGN_IMPLEMENTATION_MAP.md) 明确原 ZIP 与另导出 DOCX 不同，并保留未完成视觉项；[R5.5 实施记录](../../roadmap/R55_IMPLEMENTATION.md) 为历史接续。原 R5.3 HTML、R5.4 ZIP/v2 图及 R5.5 设计原件本次未重新定位并逐页检查，不能将历史阅读记录升级为 RC6 原件复验。

**后续本机定向补查更新上述范围。** 在已授权项目设计目录找到 R5.3 解压定稿与暗室 HTML，实际读回双模式、底部节点/胶片顺序、右栏参数与共享蒙版规则，HTML 只读源码未运行。R5.4 历史解压件找到三张 v2 原图并实际目视：简易 `ref-04`、专业 `ref-06`、右键菜单 `ref-08`；三者 SHA 与历史 manifest 完全一致。画布确实在照片下方、胶片条上方，专业右栏是选中节点工具；简易右栏为图层，专业组锁定；菜单明确串行/并行/图层混合/外部节点与局部蒙版。灰色块是设计占位，不能当故障或摄影成片；图中的透明层、填充、外部节点、AI 蒙版等仍按上表列缺口，不能因设计存在就称已实现。没有打开网页或 UI 预览，没有复制原图进仓库。[脱敏原件核对](evidence/nodes/local-design-reading.json)

实际完整读取仓库 [R5.5 定稿第9章](../../design/r55/R55_SPEC.md)，并对照 R5.4 当时提取的正文第9章：简易为线性图层、专业为自由二维串/并联图；六类节点是调色、透明层、填充、混合、外部、系统锁定即时胶片；青绿同系边框，节点编号/重命名/标签/缩略图/端口/旁路/锁/强度；1366 默认收为22px且记忆高度，大屏默认展开216px；右栏只有所选节点工具，图下无工具页签；复杂并行部分回简易显示锁定专业组，仅显隐/强度，组调色暂缓。第9章还规划范围限定、蒙版组合/精修、剧照及2–4变体比较，未实现项保留矩阵的 PARTIAL/未实现。R5.5 指定此章与 v2 图覆盖节点设计，其他外壳延用 R5.3 HTML；不恢复被否决的304px右栏节点图。

范围仍有限：本次找到的是本机解压设计原图及定稿副本，未找到并重新核验 R5.4 原 ZIP/DOCX 或 R5.5 原 ZIP 全包；R5.5 仓库定稿指纹与历史包内MD指纹不同，不将其称为逐字节原包核验。下载目录仅检查目标名，发现的“光镜-全功能演示”不是指定 R53/R54/R55 包，未继续读其中摄影素材。其他私人目录未扫描。

| 参考 | 已核入口/技术 | 许可与局限/决策 |
|---|---|---|
| Blender | `node_tree_evaluator.cc`、schedule/operation；C++ 图合成 | GPL-2.0-or-later，研究依赖调度/结果生命周期；不复制或捆绑 |
| Natron | `Engine/Node.cpp`，节点 age 进入 RAM/disk/viewer hash | GPL-2.0；参考失效语义，不引入其 Qt/OpenFX 宿主 |
| OpenColorIO | `Processor.cpp`/`getCacheID()`；C++ CPU/GPU 色彩处理 | BSD-3-Clause；不是相机显影/DAG 编辑器；未替换已有色彩管理 |
| OpenFX | `ofxImageEffect.h`，宿主缓存/时序与输出契约 | BSD-3-Clause；插件 API 不是现成图引擎；未新增插件执行 |
| vkdt | `src/pipe/graph.c`；C/Vulkan 图和资源调度 | BSD-2-Clause 主许可，同时仓库有 GPL3 部件；只研究图布局/依赖，不将 Vulkan 移入 WPF |
| darktable | `pixelpipe_cache.c`；C/OpenCL pixelpipe cache | GPL-3.0；参考缓存生命周期/失效，不移植算法 |
| Resolve | [官方 Color 页](https://www.blackmagicdesign.com/products/davinciresolve/color)正文实际 GET 阅读；[公开手册](https://documents.blackmagicdesign.com/UserManuals/DaVinci_Resolve_20_Reference_Manual.pdf) 仍仅早期 HEAD | 专有软件公开资料；只参考所列节点交互，不宣称阅读完整手册、源码研究或相同像素数学 |

本次适用方法均独立实现于既有 C# 架构，不增加发行许可负担。本批没有重新执行上述参考软件的数值对照，因此不能据本研究改色轮/肤色/曲线算法或作色准结论。既有合成/蒙版对照、正式交互开放范围及本批逐位回归另见 [交互开放记录](evidence/nodes/EXISTING_COMPOSITE_ENABLEMENT.md)。

## 第五包实际RAW节点独立验证附录

使用允许的工作流B之ARW只读副本，SHA为`5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd`；未读写原项目、未改样片，所有新配方/TIFF只在专用实验目录，照片与真实路径不入仓。直接加载第五包Core/LibRaw/native组件，6组件SHA逐一与解压包相同。独立探针构建0错0警告，无UI、浏览器或WPF输入。[实际回执](evidence/nodes/raw-final05/result.json) · [组件/输出指纹](evidence/nodes/raw-final05/binding.json) · [探针](evidence/nodes/raw-final05/Program.cs) · [新目录复跑](evidence/nodes/raw-final05/run.ps1)。

本次实际RAW无需退到客户TIFF：走既有`RawMatchTiff16ProductPipeline`专业RGB16 **encoded sRGB** 解码，4608×3072、方向1转float32；随后正式`StudioGraphRenderer`/`ColorStudioRenderPipeline.ApplyPointEffect`及Graph2合成，**不是PV4线性ProPhoto母片直接混合**。没有绕过工作域标签或支持工具门禁，也未经过普通菜单创建节点；这是产品服务层实际路径，非屏幕验收。

图为共享基础曝光→左右曝光分支→显式base/layer Screen混合（强度.35）→末端曝光，另验三节点串行与逐个相同工具运算的逐浮点相等。缓存只在800边既有准入范围，全尺寸不借用该缓存；每阶段另跑完全无缓存oracle，完整float序列逐位相等。

| 操作 | 本次缓存命中 | 实际重算的普通节点 | 与无缓存逐浮点 |
|---|---:|---|---|
|首次|0|共享、左、右、末端|完全相同|
|修改中间左分支|2|左、末端；共享/右未重算|完全相同|
|修改末端|4|仅末端；共享/左右/混合命中|完全相同|
|修改共享首节点|0|共享、左、右、末端及下游混合|完全相同|
|保存新方案并重载|4|仅未缓存的输出末端|完全相同|

方案使用现有serializer保存/读回，新文件不覆盖旧配方。随后对同一4608×3072母片独立重算两次（原方案与重载方案），完整float hash相同，通过既有`AtomicTiffWriter`生成两份全尺寸16位RGB TIFF；`TiffStreamValidator`逐行检验，像素/方向/ICC一致，**两份完整TIFF文件hash也相同**。首轮全图计算+编码约7915.81ms，重载轮约7590.50ms（后者包含末尾读回核对），不是独占性能基准或UI时延。

20ms进程采样私有峰 **1422.75MiB**、工作集峰 **1442.85MiB**；任一达到2GiB停止，实际未触发，正常退出。缓存计算源/中间图和导出先后释放，无强制GC。此PASS只证明上述RAW/sRGB/曝光/Screen图的串行、分支、局部失效、保存重载与全尺寸确定性；两导出ICC同为空，不证明通用ICC或相机色准。未新增混合模式、肤色/曲线算法、线性宽域Graph2、GPU节点或物理屏幕能力，未将本次独立PASS加入4126全仓总数。

## 回退

按对应提交逆向恢复本批缓存/排列文件即可；无数据库迁移、无配方版本改写，未触及用户图库或原片。自动排列是可撤销布局操作；节点旧保存文件继续保留原布局和像素定义。
