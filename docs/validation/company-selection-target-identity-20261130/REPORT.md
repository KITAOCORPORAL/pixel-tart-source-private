# 公司选片回写：同名目标不能扩大客户确认范围

基点 `test/company-tether-client-export-20261126@459fa0c5c7dda8c2044382b0ef17ae7b2ecb6803`。看守目录稳定落盘后，`TetherLibraryHandoffService.HandoffAsync` 按内容摘要建立素材库关联，以 `TetherCapture` 角色指向原项目。在线结果先按相册及 ImageId 核对；原有 `AcceptOnlineSelectionWorkflowAsync` 随即丢弃身份，用文件名去扩展名勾选暗室的全部目标。两个子目录分别有 `FRAME.jpg`、只送选第二张时，第一个也被加入「导出所选」。归片匹配的候选冲突处理不保护这里的暗室勾选。

在 Release WPF 测试中直接调用从真实回写点原样提取的方法，先得到 `The unconfirmed same-name target was selected`。修复后，新送选的本地中间回执保存 `StudioTargetId`；回写核对来源 SHA 和可用的素材库身份。旧回执没有该字段时，可用来源 SHA 和编辑版本消歧；直接导入使用原路径。无侧车的旧准备目录仅在名称唯一时回退。先完成整批映射再改勾选，匹配歧义、旧回执失配或本批次缺少客户所选照片时，保留原选择，提示核对。未更改网络协议、评分或像素处理。

**本轮测试**：Windows x64，.NET SDK 10.0.302，Release，独立临时目录、数据根和构建输出。`ConfirmedStudioSelectionTests`、`TetherProjectRefreshTests`、`OnlineSelectionPersistenceWpfTests` 共 9 项通过。覆盖两张同名同扩展名、两个相同内容且编辑版本相同的不同目标、无侧车歧义不改动已选、唯一名 A/B、不同目录直接导入和部分批次拒绝。此测试没有启动普通产品窗口、真手机或相机。

**已有产品见证**：11 月 26 日的单图回执见[原报告](../company-tether-client-export-20261126/REPORT.md)。11 月 27 日公司双图记录为普通 EXE `2.3.0+05a9291f99f330f7159423616653f09189ccd47a`，功能修订 `0adea8a7`，客户使用桌面 Chrome 157 仅确认 B。11 月 30 日只读重算：首次和退出重开后各一张 B JPEG，396292 字节，SHA-256 均为 `f96b30a0f1b2749b2b9741ac7bb6977b2dcb1bae631e67751af5f9cc1ba70f92`。A 的工作文件会话星级保持 4；B 是 0。历史 B 中间回执的源 SHA 与编辑版本在原工作文件中唯一匹配 B。此双图结论属于旧普通版本。

**设备与界面断点**：真实看守落盘已验；A7M4 实拍未验；产品没有厂商远程快门入口。策划 `9b09e188` 的 11 月 30 日回执明确未追加手机选片。待普通 EXE 用两目录同名照片验证只送选 B 的首导和重开再导；另用获批实机相册验证手机只确认 B、桌面同步、重开只导出 B，A 保持四星。没有将旧链接、原片、数据库或服务凭据提交。
