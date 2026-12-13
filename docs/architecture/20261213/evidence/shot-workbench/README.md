# 普通窗口分镜现场闭环工具

## RC4 最终普通窗口：PASS

`03f2d0506722301cf874a66e9f8d8b9a79ddfc8b` 解压候选在全新 `shot-workbench-rc4-02` **12/12 正常界面阶段、14/14 只读身份/计数/安全断言通过，正常退出码0**。来源 EXE SHA-256为 `2b4cd53ef1957eb02f2ed1c467289d928fbccc68fa0dd070ceb7f974763f9f87`，匹配 `rc4-package.json`。完整结果：[RC4-RESULT.json](RC4-RESULT.json)。

末行乙按持久 GUID、顺序及创建时间确定；从策划“开始拍摄”进入后第一张 `SHOT_B.jpg` 冻结到乙，正式“上一个拍摄段落”切甲后 `SHOT_A.jpg` 冻结到甲。两张合成照片内容摘要不同，原文件/看守副本一致；两个 Ready 身份桥、两个图库 AssetId、两个同档期关联均一一匹配。**4 条原始关系（2 Tether + 2 Library）保留，实际项目概览显示“已拍素材 2 张”。** 分镜完成度仍为0/2，两张到片不自动把拍摄计划标为完成。

三张实际截图已逐张查看，未见个人资料、认证或绝对路径；原图未经处理直接复制并以 SHA-256 绑定：

- [先接收乙图](RC4-08-watch-receive-B.png)
- [切甲后两张不同照片](RC4-10-watch-receive-A.png)
- [项目概览显示2张](RC4-11-planning-count.png)

RC4 首场原始09阶段因 QA 只等700ms即读盘而记录 BLOCKED。其后同进程补验确认切甲已经提交，继续收A、查看概览也成功；正常关闭后驱动继续查 UI 触发异常，保留其不完整退出记录，见 [RC4-first-attempt.json](RC4-first-attempt.json)，不将该场改写为完整通过。随后工具等待确切持久状态并以全新第二场完成上述干净验收。原始 RC3 失败全部保留。两个 RC4 场次 PID 最终均不存在，无强制终止。

本验收使用正常 EXE、独立图库/项目/档期、两张合成 JPEG 和看守文件夹；不能外推为真实机身 SDK、RAW 处理或长时高并发到片已验收。

状态：**RC3 BLOCKED / 确认启动后镜头显示重置，尚未完成甲乙正常切换闭环**。只在独立新根、Windows 非输入私有桌面运行正常 EXE；项目、档期、策划、镜头和素材库均通过正式界面创建。工具不写数据库、不调用浏览器、不使用真实用户照片、不强杀进程。

工具复用 `../workbench/Program.cs` 的原生窗口/控件和文件选择器操作、`desktop.py` 私有桌面、只读截图 hook。构建时在全新 tools 根提取 Main 之前的基础方法并加入本目录 Scenario，原工具不改。数据库核对用 Python SQLite URI `mode=ro`。

## RC3 真实结果

前六场保留正常表格编辑的工具阻挡：生产 UIA peer 能找到 `PlanningEditableShotTable`，但行/数据项为零；原生单元格点击及键盘编辑未使甲乙名称落盘。没有改 JSON 或数据库制造成功；最新工具不依赖命名，使用已持久化 GUID、Order、CreatedAt 区分甲乙。

- `shot-workbench03` 曾完成 12 个普通控件阶段，真实收到两个不同内容的合成 JPEG、素材入库和正常退出；原始拍摄关系为 **4 条（2 Tether + 2 Library）**。当时工具未正确选择/命名甲乙，不能声称镜头切换成功。原失败结果见 [RC3-two-photo-relations.json](RC3-two-photo-relations.json)。
- `shot-workbench07` 按末行乙开始：已确认策划落盘 CurrentShotId 为乙 GUID。启动看守后，实际 UI 显示 `Shot 01 / 02`、上一个按钮禁用、下一个启用；首张 SHOT_B 的冻结上下文仍为乙。正式“上一个”阶段被阻挡，未接收第二张。见 [RC3-start-reset-observation.json](RC3-start-reset-observation.json)、[原始阻挡报告](RC3-blocked-start-reset.json)。这与 `StartAsync → ShotExecution.LoadAsync` 重置可见镜头的源码一致。
- 原报告里的 normalExit=false 是驱动最初 Close 后的观察。随后在同一私有桌面逐个核对 PID、创建时间、EXE 路径和摘要，通过正常保存/Close 清理；最终检查这七场原 PID 全部不存在，没有强杀。原始阻挡报告不覆盖改写。

## 下一版验收路径

1. 正常创建项目、档期、策划和两条不同 GUID 的镜头；用创建顺序称首行甲、末行乙。
2. 关联档期、创建独立图库，从策划更多菜单“开始拍摄”进入，明确核对 CurrentShotId=乙。
3. 看守接收内容不同的第一张 B；正式“上一个拍摄段落”切甲，核对保存 GUID；再接收 A。
4. 从联机“返回当前项目策划”进入“项目概览”，实际找到 **已拍素材 2 张** 才验证计数。
5. 只读核对两份冻结文件、主库/库的 Ready 身份桥、两个档期关联及源文件摘要。保留 **2 Tether + 2 Library** 原始历史关系；不以删成两行作为修复条件。未打开概览时计数为 UNVERIFIED。

```powershell
& docs/architecture/20261213/evidence/shot-workbench/run.ps1 `
  -Product '<候选解压根>/GuangJing-x64' `
  -Case '<尚不存在的隔离场次绝对路径>'
```

结果写场次 `VERIFIED.json`，私有控件清单/截图留本机，不整体提交。任一关键准备阶段被阻挡即停止后续，避免把发送消息等同于操作成功。需要补充正常关闭时，`cleanup.py` 只加入指定 KitaoQA 私有桌面，驱动按启动回执验证准确归属后正常保存/Close；不会按同名进程批量结束。
