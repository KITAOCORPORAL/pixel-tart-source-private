# 光镜策划中心改版审稿｜《秋冬服装型录》

[打开可操作原型](index.html) · [12 月 8 日验收回执](ACCEPTANCE_20261208.md) · [按现场后果排序的问题](AUDIT.md) · [旧 15 区 → 新入口](ENTRY_MAP.md)

这是独立离线审稿，入口默认打开《秋冬服装型录》团队稿副本的项目首页。保留 `index.html`、`prototype.css`、`prototype.js` 和 `media/` 的相对位置即可用 Chrome/Edge 直接打开。原型不用私人 GitHub 权限、团队账号或房间连接；审核期间可以继续在原光镜和笔记本使用团队协作。

1. 首页先核日期、场地和稿源。点顶部项目名，按副标题、12 月 2 日和北窗摄影棚辨认同名的本地稿与团队稿。首页下一场按试装与校灯已结束的审稿情境呈现。
2. 点「核对服化道 · 棕色翻领外套」，在条目写一行备注，再点任一图。点图外或按 Esc 返回原条目、原滚动位置和发起控件，保留未提交内容。点「查看原条目的无图状态」看真实记录缺图时的样子。点服装名称开详情。
3. 进当天通告，搜 `06` 或 `细节 · 衣领纹理`，从第二行 10:00 通告的镜头链接进入。查看拍摄要求、参考图、反馈和准备信息。进外套再回镜头，点「返回当天时间表」复原输入、选中行和滚动。点「查看北窗主光」，展开原生来源看 22°、柔光布及发布时的关联。灯位图表达相对位置。可在「镜头与分镜」试排第 03 镜，再按 `03` 搜通告并复验关联，最后恢复第 06 镜。
4. 点「交付」。客户提案首段是拍摄方向，隐藏场地许可原文和内部批注。现场助理通告首段是时间表，可看场地许可。选本地稿可看到第 03 镜与空许可，选团队稿可看到第 06 镜和已记录许可。「下载演示稿」生成离线 HTML。「摄影提案」的补充说明属于当前文稿，现场时间在「当天通告」维护。

| 12 月 8 日浏览器实图 | 1920 × 1000 | 897 × 418 |
| --- | --- | --- |
| 项目首页 | [宽窗](evidence/acceptance-20261208/proto-wide-home.png) | [窄窗](evidence/acceptance-20261208/proto-compact-home.png) |
| 棕色翻领外套 | [宽窗](evidence/acceptance-20261208/proto-wide-coat.png) | [窄窗](evidence/acceptance-20261208/proto-compact-coat.png) |
| 从 10:00 进到第 06 镜 | [宽窗](evidence/acceptance-20261208/proto-wide-shot.png) | [窄窗](evidence/acceptance-20261208/proto-compact-shot.png) |
| 现场助理通告 | [宽窗](evidence/acceptance-20261208/proto-wide-delivery.png) | [窄窗](evidence/acceptance-20261208/proto-compact-delivery.png) |
| 客户提案 | [宽窗](evidence/acceptance-20261208/proto-wide-client.png) | [窄窗](evidence/acceptance-20261208/proto-compact-client.png) |

[同一件外套的宽窄窗对照](evidence/acceptance-20261208/proto-coat-widths.png)。宽窗和窄窗用台式机 A 的 Chrome 模拟内容区，实体 B 使用原型待验。照片放大效果可参照 12 月 7 日的[整件原图](evidence/proto-original.png)和[翻领原图](evidence/proto-original-detail.png)。

在 Chrome 通过 [32 项流程检查、10 组布局核对](evidence/acceptance-20261208/proto-verification.json)。可在 PowerShell 运行 `node verify-prototype.cjs --review --out "$env:TEMP/guangjing-review-qa"` 重跑两档验收，需 Node、Playwright（或 `PLAYWRIGHT_PACKAGE`）及 Chrome（可设 `CHROME_PATH`）。正式策划源码基线 `feature/planning-workbench-layout-20261130@8cf8538e`。公司部署清单的普通 EXE 为 `210cda1a`，团队工作台为 `9b73b60f`。此审稿位于 `review/planning-center-product-20261207`。正式格式、实体 B 和实际系统缩放的验收边界见[验收回执](ACCEPTANCE_20261208.md)。

项目参考图是已许可的 Petr Kratochvil 三张 CC0 派生副本，见[项目样片出处](../../../../tools/PlanningShareFixture/ApprovedSamples/LICENSE.md)。原外套记录无实物照片；这里使用[芬兰航空博物馆授权馆藏照片及其横幅裁切](media/COAT_PHOTOS.md)验版。馆藏原图 719×1080，细节 380×213；列表横图宽限 245 CSS px，原图弹层不捏造分辨率。
