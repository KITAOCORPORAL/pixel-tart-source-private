# 档期未保存内容拒绝关闭：真实 OnClosing 补验

状态：**PASS，限定补验范围；原失败严格保留。** 2026-12-13，在全新 `booking-close01` 隔离根、Windows 非输入 KitaoQA 私有桌面实际执行。未改产品或原测试，未重跑全量，未使用真实账户、浏览器或强制结束。

产品为 RC4 `2.3.0+03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`，实际产品 DLL SHA-256 `7f7f1018bb7d3708505b88835957c90c744ff4bfa1c2d9c889a8c5fe31082210`，匹配候选包。使用现有 Release WPF 测试程序集内 `BookingCalendarSafetyClosureTests` 的原私有 `CreateEditorAsync`、`DialogStub`、`DocumentWorkflowStub`，实际测试程序集摘要保存在 [RESULT.json](RESULT.json)。

工具创建正常 `App` 并加载完整资源，真实调用 `new MainWindow()` 完成 InitializeComponent、`Show()` 建立 WPF 窗口。通过正式编辑器请求处理方法安装原合成 editor，然后调用 **`window.Close()`**，实际经过 `OnClosing → Dispatcher 排队 → CoordinateCloseAsync → TryCloseBookingEditorVisual`，等待公开 `PendingClose` 完成。没有创建未初始化 Window，也没有调用空的 `Window_Closing`。

| 场景 | PendingClose完成后窗口仍显示启用、同一编辑器保留 | 仍可编辑 | 原文档字节及mtime不变 | 持久文档变更调用 | 合成窗口最终正常关闭 |
| --- | --- | --- | --- | ---: | --- |
| 未保存排期标题，拒绝放弃 | PASS | PASS | PASS | 0 | PASS |
| 仅Reference文档草稿，拒绝放弃 | PASS | PASS | PASS | 0 | PASS |

两场均实际存在 `HasUnsavedChanges`，仅文档场调用原 editor 的 `Documents.HandleDroppedFilesAsync` 形成真实待保存操作；不是仅设置一个模拟布尔值。每场拒绝关闭前仅发生一次确认；关闭拒绝后仍能更改 editor 标题。原文档为隔离根新建的合成文本，摘要见结果，不含用户资料。

结束时只对本工具创建的合成 editor 将确认结果改为允许放弃，第二次真实 `Window.Close()` 正常完成；两窗口 `Closed` 均触发，宿主进程退出0，无强制终止。

## 与原失败的关系

原两项 `UnsavedEditor_CancelReplacementAndWindowCloseKeepCurrentInput`、`DraftDocumentOnly_CancelReplacementAndWindowCloseKeepSourceFileSafe` 通过反射调用现在为空的 `Window_Closing`，其 `closing.Cancel` 断言失败仍原样保留。此次补验解释的是**实际当前关闭生命期分支的安全行为**，不修改 TRX、失败清单或测试条件，不把两项原 FAIL 改成 PASS。

目标两个窗口本身完整初始化，原编辑器/对话框/文档工作流组件复用原测试，编辑器服务仍为原合成 stub。**事后检查隔离日志发现：创建 App 并启动 Dispatcher 同时触发了实际 App.OnStartup，已在新场次根初始化应用自己的主库与服务。** 因此不声称“没有启动或创建数据库”；工具没有直接写 SQL，也没有触及已有用户数据库。隔离日志实际到达 STARTUP_OK，但此副作用不升级为完整启动/所有服务的验收通过。

随后为避免启动副作用尝试资源专用派生 App，使用全新 `booking-close02`，在资源加载时抛 Exception，尚未进入两个安全场景，记录 BLOCKED。未覆盖第一次成功结果，工具恢复为已实际通过的初始化路径并明确上述范围。两次宿主均已退出，无强杀。本证据不扩张为真实账户、完整产品或所有关闭压力均通过。

## 重跑

需要 Windows x64、.NET10 SDK、RC4解压产品及现有 Release WPF 测试输出目录。所有工具生成物写入新场次旁边，不覆盖旧场次；不调用测试运行器：

```powershell
& docs/architecture/20261213/evidence/booking-close/run.ps1 `
  -Product '<RC4解压根>/GuangJing-x64' `
  -Tests '<Release WPF测试程序集所在目录>' `
  -Case '<尚不存在的隔离场次绝对路径>'
```

结果只导出布尔安全断言、合成源摘要和程序集摘要，不导出异常原文、绝对路径或用户信息。首次工具构建0警告0错误，两安全场景一次运行通过；资源专用工具的后续阻挡单独保留，不用重试替换原失败。
