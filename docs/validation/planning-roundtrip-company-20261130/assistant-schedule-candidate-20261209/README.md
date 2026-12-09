# 现场助理通告的执行时间

2026 年 12 月 9 日，公司 A 机从隔离《秋冬服装型录》的负责人团队页导出现场助理通告。WPS 重开后，第 1 页「当天时间表」和第 3 页原手填表所在位置，衣领近景都写 **10:27–10:52 UTC**。第 1 页的另一个 10:00 是「试装与校灯」的结束时间。[最终现场通告 Word](team-evidence/assistant-linked-latest.docx) · [WPS 第 1、3 页实读对照](team-evidence/wps-r21-pages-1-and-3.png)

## 从旧表到执行表

项目 `#a91cc285`、文档 `#e1b7eec1`、隔离房间 `#6c310632` 的修订 18 有两份时间。当天时间表的「衣领近景通告」从 10:17 开始、10:52 结束，记录有稳定的页和行标识。摄影师另外在「策划正文」的三列表内写了「衣领近景 10:00」。该块保存单元格、文字和排版，没有保存通告来源页或行标识。第 6 页原有的 08:30 来自另一张自建表「拍摄通告 · 副本」。[原版 Word](../delivery-audience-candidate-20261208/team-evidence/team-assistant.docx) · [保存字段、原文摘要和对象标识](team-evidence/ASSISTANT_SCHEDULE_BROWSER.json)

负责人进入 **交付与审阅 → 现场助理通告预览 → 设置本次通告用表**，逐表决定用途。默认「保留手写参考」在原表旁标出「作者手写｜参考资料」，首页指明以当天时间表为准。选择「使用当天时间表」可引用整张表，也可在「指定通告」勾选衣领这一行。「移出本次通告」只影响这一次导出的选中表。三种操作均保留项目里的原表和摄影师写的段落。[实际选择界面](team-evidence/assistant-table-selection.png) · [默认参考、替换与移出各自的实物](TEAM_BROWSER_PROOF.md)

| WPS 打开的实际文件 | 第 1 页衣领通告 | 第 3 页原表位置 |
| --- | --- | --- |
| 已审候选，修订 18 | 10:17–10:52 | 手填 10:00，旧表旁缺少来源 |
| [本轮默认保留原文，修订 18](team-evidence/assistant-original-r18.docx) | 10:17–10:52 | 10:00，表旁标明「作者手写｜参考资料」 |
| [负责人选用当天时间表，修订 18](team-evidence/assistant-linked-r18.docx) | 10:17–10:52 | 10:17–10:52，列出所选通告的来源及九个字段 |
| [成员更改开始时间，负责人重新预览，修订 21](team-evidence/assistant-linked-latest.docx) | 10:27–10:52 | 10:27–10:52，仍为先前选中的衣领通告 |

WPS 文字 12.1.0.29690 只读重开原版和七份新下载件。修改前后同一页的图使用相同缩放。新 Word 将执行表的名称、日期、开始、结束、时区、地点、负责人、备注、关联镜头逐行排在两栏，便于在纸面分清时分和地点。保留独立 08:30 参考附表时，替换稿共 7 页，附表落在末页；明确移出该附表的样本为 6 页。[第 3 页修改前后](team-evidence/wps-page-3-before-after.png) · [逐份 WPS 回读](WPS_PROOF.md) · [页码与原文件 SHA-256](team-evidence/WPS_READBACK.json)

## 同一行、同一次修订

本次选择绑定时间表页 `6b9ab5cf-2f4c-fe9e-af2e-bf07a1924372` 和行 `7535c68f-b293-44cb-89ba-e462314b662d`。目标正文块为 `54172a34-913a-d61e-e0c8-0655a82e40fb`。预览和下载都依据该房间确认的项目、文档、团队修订和选中范围。负责人在修订 20 预览后，已入席成员从当天时间表将衣领开始时间改为 10:27。旧下载返回 409，浏览器没有生成文件。点「重新预览」保留原来勾选的衣领行，下载修订 21 成功。[旧预览提示](team-evidence/assistant-stale.png) · [重新预览实图](team-evidence/assistant-linked-refreshed.png)

同一份合成项目的原生排版没有通告引用。另用有明确原生 `Resources.SourceIds` 的夹具，核对资源 ID 能对应 `PlanningScheduleSlot.Id` 时才把它读为时间表行。协议回归覆盖两条同一时刻的通告、调序、已归档或失效的行、普通手写段落、重复下载以及成员的预览和导出权限。Release 构建和九个回归阶段通过。[引用映射](../../../../tools/PlanningReview/NativeWorkbenchProjection.cs) · [交付取数与范围](../../../../tools/PlanningReview/WorkbenchDelivery.cs) · [回归记录](team-evidence/SHARE-PROTOCOL.json)

## 客户与内部审阅

| 修订 21 成品 | 场地地址、结构化拍摄时段 | 两处结构化场地许可 | 内部讨论、留言人署名 | 摄影师手写时间 |
| --- | --- | --- | --- | --- |
| [客户提案](team-evidence/client.docx) | 有 | 均无 | 均无 | 正文 10:00、附表 08:30 均保留 |
| [本次现场助理通告](team-evidence/assistant-linked-latest.docx) | 有 | 均有 | 默认关闭 | 正文改用 10:27 的执行表，08:30 作为参考 |
| [内部审阅稿](team-evidence/internal-review.docx) | 有 | 均有 | 均有 | 正文 10:00、附表 08:30 均保留 |

客户 Word 实际含场地与人员的联系方式、设备规格、预算和自写附表。这些字段是否应默认发给客户，分别待审。通告里的「摄影 A」是任务负责人；内部讨论的留言人另有署名。[客户字段审阅表与 WPS 页码](CLIENT_FIELDS.md)

本次取样、编辑和导出均在隔离副本中完成。负责人和验收成员使用 A 机的两个浏览器身份。候选分支为 `review/planning-delivery-source-20261208`，基线为 `3ff7cd3b402daa77e71d9b6962c4ced0b7656742`。正式协作房间继续使用原部署。实体 B 的界面审稿待现场回传。
