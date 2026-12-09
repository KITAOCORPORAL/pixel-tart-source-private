# WPS 实机复核现场助理通告

公司 A 在独立 WPS Office `12.1.0.29690` 进程中只读打开八份 DOCX 的本机副本。WPS 的 Word 兼容接口报告 `12.0`；由 WPS 输出的 A4 PDF 作者工具为「WPS 文字」，再用 Poppler 以 130 dpi 按真实页码转 PNG。文件均为隔离的《秋冬服装型录》`#a91cc285`，不来自正式房间。七份候选文件均逐字节匹配普通浏览器实际下载回执；打开后八份副本的 SHA-256 均未变。[逐文件完整 SHA、页码、许可及批注覆盖](team-evidence/WPS_READBACK.json)

[修订 18：第 3 页同尺度前后实图](team-evidence/wps-page-3-before-after.png) · [修订 21：第 1 页与第 3 页实图](team-evidence/wps-r21-pages-1-and-3.png)

| WPS 实开文件 | 页数 | 实际读回 |
| --- | ---: | --- |
| 旧基线 [`team-assistant.docx`](../delivery-audience-candidate-20261208/team-evidence/team-assistant.docx)，`3ff7cd3b`，r18 | 6 | 第 1 页「衣领近景通告」10:17–10:52 UTC；第 3 页原手填衣领仍为 10:00。 |
| [`assistant-original-r18.docx`](team-evidence/assistant-original-r18.docx)，保留 | 6 | 第 1 页正式项 10:17–10:52 UTC；第 3 页紧邻手填表标「作者手写｜参考资料」，保留原 10:00。 |
| [`assistant-linked-r18.docx`](team-evidence/assistant-linked-r18.docx)，指定替换 | 7 | 第 1、3 页均为 10:17–10:52 UTC；第 3 页原表位置改为「来源：当天时间表 · 当前修订（本次替换）」。 |
| [`assistant-omit-r18.docx`](team-evidence/assistant-omit-r18.docx)，正文表移出 | 6 | 第 3 页所选表移出，前后的策划原文与参考图图注可读；第 1 页正式项和第 6 页无关手填参考 08:30 保留。 |
| [`assistant-custom-omit-r18.docx`](team-evidence/assistant-custom-omit-r18.docx)，替换并移出独立参考 | 6 | 第 1、3 页仍为 10:17–10:52 UTC；第 6 页独立手填参考 08:30 不再出现；主场地与另存场地的许可仍可见。 |
| [`assistant-linked-latest.docx`](team-evidence/assistant-linked-latest.docx)，r21 | 7 | 第 1、3 页的衣领近景通告均为 10:27–10:52 UTC，仍是 A 棚北窗、摄影 A、`03 · 细节 · 衣领纹理`；第 7 页仍保留独立手填参考 08:30。 |
| [`client.docx`](team-evidence/client.docx)，r21 | 6 | 客户提案，正式项第 2 页 10:27–10:52，第 3 页手填原文仍是 10:00。两处结构化场地均无许可；无内部讨论。 |
| [`internal-review.docx`](team-evidence/internal-review.docx)，r21 | 6 | 第 1 页手填原文 10:00，第 5 页正式项 10:27–10:52；第 4、6 页有许可，第 6 页有两条可读的作者、时间和内部讨论。 |

替换后的第 3 页用两列按字段纵排。日期、起止时间、时区、地点、负责人和镜名可分别读取，未见不可读字段、裁边或空白页。两个替换稿由 6 页变成 7 页，最后一页只有独立手写参考表，留白较多。所有现场助理稿均保留主场地与另存场地两条许可，不含内部讨论。第 1 页仍出现的 `10:00` 是另一条「试装与校灯」的**结束**时间，不是衣领近景通告的旧开始时间。无关手填 `08:30` 只在它自己的参考表被单独选中移出时才消失。
