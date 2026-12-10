# 高分辨率服装工艺图与原始尺寸查看器验收

2026 年 12 月 10 日，在公司台式机 A 的 Windows 10 桌面会话完成本机浏览器验收。实体笔记本 B 未连接、未操作，相关结果明确记为 **NOT TESTED**。旧查看器基线来自提交 `a1a555bc6c69dcebcae2ba0d2f5071a86adc2f98`；新查看器从隔离分支 `review/planning-field-laptop-20261210` 的本轮工作树构建部署，实际 HTTP 文件哈希见[部署记录](DEPLOYMENT.json)。两次使用独立拷贝的同一《秋冬服装型录》、文档和 LAN 团队房间。正式团队房间没有参与。

## 默认浏览器的首个断点

先以本机安装的普通 Microsoft Edge 92.0.902.67，使用没有预置团队身份的浏览器，打开不含查询参数及 fragment 的公开成员入口。证书验证未跳过、未启用 SPKI 例外。Edge 首次停在 TLS 错误页，显示 `net::ERR_CERT_AUTHORITY_INVALID`；团队加入表单不可见。最终新服务保留同一证书，再次复测仍在此处停止。因此普通 Edge 的团队入口默认信任 **未通过**，警告页没有被点击继续。[脱敏错误码](media/edge-default-error-code.png) · [错误页标题](media/edge-default-error-heading.png) · [最终服务机器读数](TRUST_BROWSER.json)

后续功能验收使用 A 机两个独立的 Chrome 158.0.8127.108 上下文，分别为负责人「负责人 A」和既有合成成员「现场验收成员 B」。Chrome 仅针对该隔离候选精确绑定其证书 SPKI；该许可只用于 A 机产品功能测试，不能替代 Edge 系统默认信任，也不能证明真实笔记本 B 加入成功。[完整阶段报告](FINAL_BROWSER.json)

## 同一条目、三张图片

在旧查看器仍运行的候选页面中，先核对「棕色翻领外套」当前仅有原来的竖幅 `719×1080` 图片和横幅 `380×213` 图片。成员从条目自带的 **添加图片** 控件一次添加合法公开的 Cleveland Museum of Art CC0 藏品示例「面料工艺参考 · 刺绣亚麻领饰」。图源是独立的刺绣亚麻领饰，并非棕色外套的实拍，也未替换、覆盖或移除那两张旧图。

成员显式点 **保存修改** 后，负责人从自己的正常候选团队入口重开同一条目。两边均保留原两图，并各只有一份新资源。服务返回完整资源 `3400×2662`、`2,386,921` 字节；下载响应 SHA-256 与房间保存摘要一致，为 `d3947762930a1df5a5bb55975669889e29ddc2c1023fea364195d8facf34d1f1`。旧查看器在 900 CSS px 窄窗把原图按比例适合窗口，实际显示约 `877.32×686.89` CSS px，线性尺寸为原图的 `25.80%`，即约 `3.88` 个源像素对每个显示 CSS 像素。[成员添加并保存](media/baseline-member-shared-list.png) · [旧查看器适合窗口](media/baseline-member-fit-only.png) · [负责人读回同一资源](media/baseline-owner-fit-only.png) · [上传读回回执](HD_UPLOAD_BROWSER.json) · [旧查看器实测](BASELINE_BROWSER.json)

## 新查看器

更新候选静态文件后，在同一个隔离房间分别以成员和负责人身份重新打开衣领通告和第 06 镜，进入「棕色翻领外套」。两身份共用同一条目和同一高分辨率资源，原来的 380×213 衣领细节及 719×1080 长外套图仍在。[成员条目列表](media/final-member-item-list.png) · [负责人条目列表](media/final-owner-item-list.png)

在 **适合窗口**，原图显示约 `853.99×668.62` CSS px，原像素不变；列表缩略图和查看器均依据图片比例呈现。在 **原始尺寸**，查看器实际给出 `3400×2662` CSS px，线性比例 `100%`，每个源像素对应一个 CSS 像素。成员和负责人均用方向键、PageDown、自动化浏览器的 wheel 输入与拖动原图进行局部平移。wheel 输入验证浏览器滚动处理，不代表实体笔记本触控板已操作。图本身拖动 `100×70` CSS px 后，视口滚动位置相应改变；点击图像不关闭查看器。[成员原图局部与拖动](media/final-member-original-detail.png) · [负责人原图局部与拖动](media/final-owner-original-detail.png)

关闭验证另有实际坐标与 DOM 目标：在适合窗口状态点击 CSS 坐标 `(19,52)`，`elementFromPoint` 返回 `DIV.wb-prop-stage` 且位于图片矩形之外，排除了右侧滚动条、外层框架或图片本身。随后查看器关闭，仍回同一外套、原滚动位置和未提交备注。Esc 再次独立验证关闭。[成员关闭后原位](media/final-member-closed-original-position.png) · [负责人关闭后原位](media/final-owner-closed-original-position.png) · [鼠标坐标和实际目标](FINAL_BROWSER.json)

Chrome 可视缩放为 1，`devicePixelRatio=1.5`；窄窗实际内容宽 `901 CSS px`，宽高为 `901×840 CSS px`。实际浏览器识别的显示器为 `2560×1440`，可用区 `2560×1400`。这些结果来自 A 机显示设置和浏览器窗口，不代表 B 的物理屏幕或显示缩放。[最终查看器像素读数](FINAL_BROWSER.json)

成员与负责人均再次走「10:00 衣领近景通告 → 当前镜号 06 → 外套 → 看图 → 返回」。正常短列表返回后，地址片段确为 `timeline`，搜索词仍为 `06`，原通告行高亮且行内同一镜头链接恢复焦点。回到同一外套，保存原备注后重新加载，实际页面片段为对应的 `field/prop/页ID/条目ID`，三张图片仍存在。[成员重开衣服](media/final-member-reopened-clothing.png) · [负责人重开衣服](media/final-owner-reopened-clothing.png)

另将当前版本浏览器窗口调至目标 `901×400`，实测内容区为 `902×400 CSS px`，以浏览器 wheel 输入把原通告滚至 `y=172`。进入分镜、外套、原图后用页面返回按钮逐级回去，实际仍为 `timeline`、`y=172`、搜索 `06` 和相同行内焦点。[当前版本非零滚动返回](media/final-current-nonzero-scroll-return.png) · [实际几何与焦点](FOLLOWUP_BROWSER.json)

结束时房间保存文本已恢复到原空备注，原 06 镜序与 10:00 通告值保持原样，前日的合成讨论署名仍保留。负责人通过正常「项目成员」入口只移除旧的合成成员「排版验收成员 九」，不创建真人 B 邀请。保存席位为 `2 / 3`，没有待加入邀请，留出一个席位给真实 B。截图见[负责人项目成员页](media/final-synthetic-seat-reserved.png)。

为单独验证旧 Edge 的产品兼容性，又在 A 机的 Edge 92.0.902.67 新进程中使用已批准的该候选精确 SPKI 绑定，从正常合成成员入口只读走通通告、06 镜、外套和 `3400×2662 CSS px` 的原始尺寸，Esc 关闭正常。没有插入 JavaScript shim，也没有上传或修改数据。此结果只证明旧 Edge 在受控候选绑定下的兼容流程，不改变默认 TLS 失败结论。[Edge 92 只读兼容实图](media/edge92-bound-original-size-compatibility.png) · [兼容性读数](FOLLOWUP_BROWSER.json)

本轮产生的数据均属于隔离候选项目 `#a91cc285` 和文档 `#e1b7eec1`。Chrome 专用绑定下的查看器和协作流程通过；普通 Edge 默认 TLS 信任仍被证书权威性拦截。没有在 B 的笔记本操作，也没有声称实体双机、默认信任、B 身份或摄影师主观可辨性已验收。
