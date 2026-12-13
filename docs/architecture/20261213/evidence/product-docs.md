# 产品文档与分支谱系核对

分支 `architecture/guangjing-core-20261213` 从 `53bdddd1f531220d3b9b6f882f3393492fb2c7a4` 建立。以下 HEAD 和分叉数冻结在起点。完成静态盘点后已执行 fetch，并核对远端家用分支。未合并其他开发分支。构建、产品改动和回归见 [结果](../07_REFACTOR_RESULTS.md)。

## 文档权威与时间适用范围

| 文档 | 作用与版本/来源 | 本次使用方式与限制 |
| --- | --- | --- |
| `AGENTS.md` | 当前仓库开发/像素与数据安全规则；保留历史阶段决定和后续授权补充 | 先读；本次文档盘点不修改像素、不解除门禁、不重写旧结果 |
| `docs/design/r55/R55_SPEC.md` | R5.5用户定稿，日期2026-10-30，暗室/变体/即时胶片/画布/策划/灯箱目标；引用R5.3 HTML及R5.4/5.5草图 | 用作目标与交互合同，不当作当前实现或运行验收。研究中、后续、需授权边框分别保留 |
| `docs/design/PRIMARY_NAVIGATION_SPEC.md` | 2026-09-18导航规范，明确策划与选片一级入口、恢复规则 | 与当前MainViewModel/App注册及ProductToolboxPolicy交叉核对，不拿旧规范机械覆盖后续暗室入口 |
| `docs/design/PLANNING_PROPOSAL_FINAL_UI_AUDIT.md` | 2026-09-20基线be705528的策划审计，部分章节附10/30后续状态 | 说明旧七模块/列表与最终目标差异；不是最新策划协作分支的定稿或全部视觉通过 |
| `docs/roadmap/R54_DARKROOM_IMPLEMENTATION.md`、`R55_IMPLEMENTATION.md` | 累积实施路线及分阶段回执 | 保留各自source和测试层级，不把历史离屏布局/合成输入升级为普通EXE或实机 |
| `docs/roadmap/像素蛋挞_2.0.3至3.0.0总开发蓝图.md`、`PIXEL_TART_PLATFORM_ROADMAP.md` | 历史路线图和跨阶段依赖 | 用来发现目标，不以规划存在声明交付 |
| `HANDOFF.MD` | 顶部主要是11/11及更早Chrome/在线选片交接 | 历史背景；不能从开头“当前”推断12/13本体状态 |
| `docs/PIXEL_TART_HOME_DEV_HANDOFF.md` | 历史integration/developer-preview交接；正文引用早期Color Studio门禁、RAW语料与GPU状态 | 自身明确生成能力表和旧SHA是历史；不能覆盖12月新特殊RAW解码实证 |
| `docs/architecture/SOURCE_INDEX_20261123.md` | 11/23 f84/baa1及0ade的全产品源码/存储索引 | 有助确认多存储所有权与外部Eagle插件线索；本次对当前路径重新查找，不照抄旧“当前”状态 |
| `docs/validation/product-functional-closure-20261112/FUNCTION_STATUS.md`、`CURRENT_REPORT.md` | ea5b421b的42子流程总表，10实际、23自动、4阻塞、5未实现 | 完整性基线，不将它作为12月最新结论；已被后续明确证据更新的子项单列 |
| `docs/validation/company-functional-integration-20261116/CURRENT_REPORT.md` | e818整合，含49历史链与最终续验区别 | 用于说明来源策略/缓存/生命周期整合及历史完整链未同源码重跑的界限 |
| `docs/validation/home-acceptance-20261122/native-final/REPORT.md`、`PHONE_BIDIRECTIONAL_FINAL.json` | f84普通EXE/系统Chrome客户闭环与家用真人手机/PC修订往返 | 更新旧NeedsLogin状态；不推断公司部署环境或12月当前EXE整段重验 |
| `docs/validation/company-raw-darkroom-20261211/REPORT.md`、`BUILD.json`、decoder/gpu/exposure等子报告 | 报告HEAD5f58a48b，已验普通产品源码d28795e4；SonyRAW2、曝光输入/画布、客户Bayer交付、裁切、数值与GPU域边界 | 分离报告SHA与功能SHA；保留特定机型、输入/空间、公司机器和窗口/直接产品API证据层级 |
| `docs/validation/home-selection-delivery-20261212/REPORT.md`、`TIMINGS.json`、`DELIVERY.json`、`REPEATS.json` | 报告HEAD53bdddd1、产品8b11c26f，在同机同普通ARW测速及客户冻结交付 | 后续最晚主线证据；首图JPEG下载/解码不等于网页首图实际绘制，HTTP确认不冒称本次真人网页点击 |
| 策划旁支的 `docs/validation/planning-share-to-team-20261127/REPORT.md`、`planning-roundtrip-company-20261130/field-laptop-candidate-20261210/README.md` | 从remote-tracking ref用`git show`读取；当前HEAD没有这条最新协作线 | 记录旁支成果、实体第二机/证书/现场未完门禁；不写成当前本体已集成 |

## Git 核对方法

全部Git调用使用 `git -c core.longpaths=true`，只读命令如下。`HEAD/ref` 两列来自 `--left-right --count HEAD...<ref>`：左侧是仅当前基线可达提交，右侧是仅目标引用可达提交；不表示文件差或功能数量。

```powershell
git -c core.longpaths=true rev-parse HEAD
git -c core.longpaths=true merge-base HEAD <ref>
git -c core.longpaths=true rev-list --left-right --count HEAD...<ref>
git -c core.longpaths=true merge-base --is-ancestor <ref> HEAD
git -c core.longpaths=true diff --name-status HEAD <ref> -- src tests
git -c core.longpaths=true show <ref>:<repository-relative-path>
```

## 当前主线与策划分叉

| 本地引用 | 引用完整SHA | merge-base完整SHA | HEAD/ref提交数 | 是否当前祖先 |
| --- | --- | --- | --- | --- |
| `origin/feature/home-selection-delivery-20261212` | `53bdddd1f531220d3b9b6f882f3393492fb2c7a4` | 同HEAD | 0 / 0 | 是，同提交 |
| `origin/feature/company-raw-darkroom-20261211` | `5f58a48bc8a0a573bdf7765ba7a49428f4098162` | `5f58a48bc8a0a573bdf7765ba7a49428f4098162` | 2 / 0 | 是 |
| `origin/integration/company-sony-portrait-20261210` | `83a67409e757fe27574ecc3a1ff1a36403cf836a` | `83a67409e757fe27574ecc3a1ff1a36403cf836a` | 21 / 0 | 是 |
| `origin/integration/company-full-candidate-20261209` | `dd3d24526ec01eeac29e684db7bc2cecbe021a31` | `dd3d24526ec01eeac29e684db7bc2cecbe021a31` | 47 / 0 | 是 |
| `origin/review/planning-field-laptop-20261210` | `7235e646f61a9027e1cd17b1c6693d020ba58811` | `baa1de690afb6215c6e25ca3d16880afab4caa1a` | 83 / 43 | 否 |
| `origin/review/planning-field-route-20261209` | `a1a555bc6c69dcebcae2ba0d2f5071a86adc2f98` | `baa1de690afb6215c6e25ca3d16880afab4caa1a` | 83 / 42 | 否 |
| `origin/review/planning-delivery-source-20261208` | `14f4950ffe6124da1cf779fc1e496de703d9fb6c` | `baa1de690afb6215c6e25ca3d16880afab4caa1a` | 83 / 41 | 否 |
| `origin/feature/planning-workbench-layout-20261130` | `8cf8538e6d9dc71dbd1683e20847f43f0f881e7e` | `baa1de690afb6215c6e25ca3d16880afab4caa1a` | 83 / 38 | 否 |
| `origin/feature/planning-share-to-team-20261127` | `16bc883006c64c3acd76d3ac524647d69a4bb7f7` | `baa1de690afb6215c6e25ca3d16880afab4caa1a` | 83 / 13 | 否 |
| `feature/planning-team-review-20261126` | `45f9b93b8c464e28dc09898c405ed11520d276c8` | `459fa0c5c7dda8c2044382b0ef17ae7b2ecb6803` | 80 / 1 | 否 |
| `origin/integration/pixel-tart-developer-preview` | `6a27e166af5c77f8455f44089aa9de5d38e86495` | `6a27e166af5c77f8455f44089aa9de5d38e86495` | 689 / 0 | 是 |

`5f58a48b..HEAD` 恰好两提交：

- `8b11c26f`：对已有RAW影调TIFF输出的点独立条带并行，保留16行结果预算。
- `53bdddd1`：普通Windows送选分段计时及锁定亮B/暗主B/手选A重开导出回执。

`git diff --stat 5f58a48b HEAD -- src` 仅一份产品源码 `Core/Services/Projects/HighPrecisionExportRows.cs`，55行新增、12行删除。故家庭新主线包含公司5f报告以前整条代码历史，但没有通过这两提交带入策划旁支。

## 已进入基线的功能与未进入的成果

| 功能线 | 核对所得事实 | 不可扩大解释 |
| --- | --- | --- |
| 公司完整候选→SonyRAW交付→竖片→暗室响应与RAW2→家庭送选交付 | 对应company-full/sony-portrait/raw-darkroom引用均是当前祖先；12/12产品差异仅HighPrecisionExportRows | 祖先关系不等于同一运行机器/输入/二进制；公司特殊RAW单张和Bayer交付不能拼成特殊编码混合交付已验 |
| 原生策划、15区、文档、画布固定快照与镜头上下文 | 当前HEAD有PlanningCenterViewModel、PlanningProjectStore、PlanningDocument/ProjectCopy等实现 | 不等于后来的四席评审、Web工作台与共享交付都已集成 |
| 11/26四席评审、11/27共享、11/30工作台布局、12/08交付受众/来源、12/09现场路线、12/10笔记本原图细节 | 均在策划分叉可审查；上表双向提交差非零，当前基线未包含对应分支 | 不是“没做过”；也不能仅因策划分支比当前晚就直接整树覆盖或宣称当前可见 |
| 旁支产品新增文件 | HEAD→laptop差异中 `PlanningTeamShareClient.cs`、`PlanningTeamSharePreparation.cs`、`PlanningShareRichProjection.cs`、`PlanningCenterViewModel.TeamShare.cs/.Delivery.cs`、`PlanningShareRichSnapshot.cs` 为旁支新增 | 当前本体没有这些接线；文件名出现于git diff不是当前存在 |
| 暗室/客户确认与策划分叉冲突面 | 同一HEAD→laptop差异中SonyYcc原生目录/decoder、StudioConfirmedVersionBinding、CustomerSelection、ExposureBrush、Clipping等在旁支显示删除，多个Studio版本/工作文件/渲染文件不同 | `D`是在“从HEAD变成旁支树”的文件差，不能解释成旁支曾有意删除这些后来功能；说明机械覆盖会丢当前成果，集成需基于共同祖先审查 |

## 策划旁支的实际成果与剩余验收

从 `origin/feature/planning-share-to-team-20261127` 读取的报告绑定功能SHA `4900732c8ea643401bfaea41f5477142cd7bd874`：同一台公司实体机，A普通EXE保存并共享，B独立署名Chrome编辑，A正常重开点击继续团队协作到原线上项目，通告与署名衣领批注保留；本地后改副标题未覆盖线上。附件只带名称、外链及未授权原件不上传、旧画布采用固定快照；线上改动回写原生编辑器留第二阶段。另一台实体电脑访问、证书信任与局域网入站未由这份同机回执证明。

从 `origin/review/planning-field-laptop-20261210` 的候选README读取：同一条目支持3400×2662授权工艺参考原图、适配/原始尺寸查看、滚动/焦点和未提交输入恢复；两种身份及专用证书绑定进程有候选实测。普通Edge默认信任实测停在 `ERR_CERT_AUTHORITY_INVALID/UntrustedRoot`；真实B笔记本本人加入、触控板操作、保存约定备注并由A读回仍待现场。该报告不能代替当前本体UI、实体B操作或默认信任通过。

## 可追溯性结论

本体当前主线与策划工作台是共同祖先之后的两条功能线，代码与验收各自有成果。当前架构文档应同时呈现“当前基线实现”和“旁支已做待集成”，并保留UI定稿的目标性、旧交接的时间性、历史测试的源码/机器/输入范围。Eagle独立插件、手机服务、选片服务、素材库和Studio工作文件的数据所有权不能用一张总功能表合并成不存在的统一云。
