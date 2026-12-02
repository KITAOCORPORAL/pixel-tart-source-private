# 2026-12-01 · 跨表镜头关联与灯位图回执

**状态：部分完成。** 这是打开审稿页和核对隔离样例后的断点。起点为 `ecfdc8ac16dcb50fae2d38adc1a410b080671a9a`；补交前已 fetch，当前策划分支与远端一致，无重复回执或本分支未推送提交。候选源码为 `210cda1afd6475102338bbb88c66c0355761f13a`，[交付目录](#接手第一步)的五项产物均匹配本机 `build-receipt.json` 所列 SHA-256。原稿和正式产品界面未改动。

## 审稿入口与实际断点

- **本轮实机观察：** Chrome 打开了[原离线审稿 HTML](SHOT_LINK_REVIEW_20261201.html)，窗口标题为「光镜 · 镜头关联设计审稿」。通过 Windows Computer Use 选中该窗口、尝试激活并读取控件时，工具无法可靠确认当前 Chrome 窗口的本地 `file:` URL，停止了本轮界面操作；没有取得编辑表单或焦点状态。
- **尚未实际操作：** 未点「编辑详情：银色领针」，也未聚焦「关联镜头」搜索框、输入 `03` 或「衣领」、勾选多镜、取消或应用、更改左右栏宽度。[原稿说明](SHOT_LINK_REVIEW_20261201.md)记录的是设计玩法。人工入口是「银色领针 → 编辑详情 → 关联镜头」；关闭详情后可拖动左右分隔线。

## 跨表关联：原生样例已核对，换序后读回待验

**本轮本机文件读回：** 隔离主项目《秋冬服装型录》`#f5770f0c`（副标题「首轮样例｜北窗衣领」）是原生 Revision `2`。候选 `_private/host-data/publications` 有 **0** 个房间，尚未首次发布。镜头清单第三项是「细节 · 衣领纹理」（原生 `Order=2`，从零计），`ShotId` 为 `c322c3c7-19b1-486a-a4ed-8c44613e6c13`。

| 原生分区 | 记录 | 本轮读回的 `ShotIds` |
| --- | --- | --- |
| 服化道与道具 | 棕色翻领外套 | 仅第三镜 |
| 人员 | 造型 B | 空，尚未关联 |
| 设备 | 全画幅 A | 空，尚未关联 |
| 灯位图 | 北窗主光 | 仅第三镜 |

本机证据位置（相对交付根；仅发布合成字段摘录）：`_private/desktop-data/Data/ProjectShots/f5770f0cde66449b87b55c154456222d.shots.json` 的 `Shots`，以及 `_private/desktop-data/Data/ProjectPlanning/f5770f0cde66449b87b55c154456222d.planning.json` 的 `Document.Resources.Items`。同名对照项目是 `#cbd2dcb5`，不要打开它做验收。

**源码映射：** [NativeWorkbenchProjection.cs](../../../tools/PlanningReview/NativeWorkbenchProjection.cs#L21) 将三个分区的原生 `ShotIds` 写为线上 `cells.shots` 的逗号分隔 GUID 文本，跟镜号位置是两回事。**已有文档：** [道具](PROPS_COLLAB_20261201.md)、[人员](CREW_COLLAB_20261201.md)、[设备](GEAR_COLLAB_20261201.md)的同机回执分别来自三个项目；当前网页窄列可能截断 ID，无正式的「镜号 · 名称」关联显示。离线稿的 `03 → 06` 为模拟。**待验：** 在本项目从团队端将第三镜移至第六，成员独立浏览器和负责人从原项目各自重开后，逐条核对这三张表是否仍指向同一 `ShotId`，并记录网页实际能显示什么。没有发现可直接引用的同版本、同项目回执。

## 灯位图：字段范围与待验项

| 结论 | 依据 |
| --- | --- |
| 合成项目原生记录「北窗主光」的横／纵坐标为 `0.20 / 0.35`、方向 `22°`、功率 `65%`、修饰器「柔光布」，并关联第三镜。 | **本轮本机文件读回。** 同上 `ProjectPlanning/…planning.json` 的 `Document.Resources.Items`；没有在原生编辑器里重新填写这些值。 |
| 团队首发映射将活动灯具的坐标和方向转换为箭头位置与旋转，箭头沿用灯具 GUID；另生成独立文字「名称 · 功率%」。符合条件的参考图／画布快照可作为独立图像随页发布。 | **源码映射。** [NativeWorkbenchProjection.cs](../../../tools/PlanningReview/NativeWorkbenchProjection.cs#L68)；[coverage.md](coverage.md)将证据标为样例／源码，非本项目发布观察。 |
| 团队页没有结构化灯具清单、修饰器字段或该灯的镜头关联。名称和功率是文字，箭头移动不代表桌面灯位数据同步，也不会自动回写桌面。 | **源码映射与已有文档。** [结构化灯具清单仅用于非团队分支](../../../tools/PlanningReview/NativeWorkbenchProjection.cs#L90)；[coverage.md](coverage.md)说明团队副本与原生文件的边界。原生可编辑字段见 [PlanningCenterView.Resources.cs](../../../src/RAWSelectionAssistant/Views/PlanningCenterView.Resources.cs#L24)。 |

**待实测，未计入通过：** 同项目发布后成员实际能看见和编辑哪些对象，包括箭头位置、方向和独立文字；网页保存、成员重开、负责人从原项目重开各自能读回什么；原生记录是否保持首发值。本轮未进入该项目的团队灯位页，无实机截图。

**功能缺口：** 一盏灯在线上只是箭头和文字两个对象，没有随灯保留的修饰器和镜头关联，也没有可回写的桌面灯具参数。

## 接手第一步

复用 `E:/Kitao-Deliveries/planning-cross-table-light-20261201/Start-PlanningShare.cmd` 和 `#f5770f0c`，无需重新建项目。普通 EXE 进入「策划中心」并打开主样例：分别在「人员」「设备」选中「造型 B」「全画幅 A」，进入编辑，在「关联镜头（多选）」勾选「细节 · 衣领纹理」并各自保存；核对原生两行后，从「共享到团队」走预检并点「发布到团队」。之后再检查房间和做成员换序、双方重开及灯位页保存读回；后续结果单独追加。已有 [AD600Pro 双机待验](GEAR_COLLAB_20261201.md)和 [实体键盘选字待验](LISTFIX_IME_FOLLOWUP.md)属于其他房间；手机选片与档期也不能证明策划成员入口。

## 当日续验：普通 EXE 已到项目选择

先推送并回读初始回执 `763a56662300accb170948161aa2363bb40b1fb2`，再启动同一候选的普通 EXE（PID `57184`，文件为交付根下 `Desktop/KitaoPhotoSelector.exe`）。**本轮实机观察：** 键盘进入「策划中心」，原生可访问性树确认显示 `#f5770f0c` 和同名对照 `#cbd2dcb5`。窗口截图调用报 `window capture timed out: timed out waiting on channel`；尝试点目标卡片报 `coordinate input geometry is unavailable`，键盘未能将焦点移到目标卡片。随后工具报告现场按了实体 Escape，已停止界面操作。当前停在「选择一个策划案开始」；未打开主样例、未保存关联、未发布，没有得到截图。

**停止后的本机读回：** 主样例仍为原生 Revision `2`；「造型 B」「全画幅 A」的 `ShotIds` 仍为空；团队目录仍是 `0` 个房间。首个接续动作是在已开的「策划中心」点《秋冬服装型录》`#f5770f0c`，继续上节的两项关联和发布。上一轮审稿 `file:` URL 无法识别是另一个阻塞；本次尚未进入团队网页，没有新增 HTTPS 或网页操作结论。

**2026-12-02 追加：上述项目选择断点已解除。** 普通 EXE 成功打开同一主项目并保存两项关联，首次发布只生成一个房间。第三镜移至第六后，成员和负责人分别重开，三张表仍指向原镜头；灯位箭头的团队改动也已由双方读回。参见[同项目实测、截图与待审缺口](CROSS_TABLE_LIGHT_20261202.md)。保留以上文字作为 12 月 1 日的历史记录。
