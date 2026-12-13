# RC4组件级：准备送选取消、清理与重试

**PASS，仅组件公开命令层级。** [RESULT.json](RESULT.json) 绑定RC4 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b` 解压发布程序集。工具仅引用该包桌面/Core DLL，复制到独立宿主后的两DLL SHA再次与rc4-package.json逐项一致。没有启动真实软件窗口、重试UIA或访问网络，不替代 [../cancel/](../cancel/README.md) 中仍未验证的普通可见按钮操作。

参照仓库 `CustomerConfirmedRenderTests.CustomerSeesActiveEditAndReceivesThosePixelsAfterSameIdEditAndReopen` 的公开装配方法与 `BatchExportProcessedPixelsTests.CancelBatchKeepsCompletedFileAndCleansUnfinishedFile` 的停止合同，工具采用：

1. 在新隔离根生成两张不同内容、同名FRAME.png的1024×768 RGB图片，以正式公开LoadTargetAsync载入，BindWorkflowProject绑定合成项目，普通IsSelected选择两图。没有注入IsExporting、版本列表、取消token或隐藏状态。
2. 连接明确的No-UI IDialogService桩及ValidateOnlineSelection/交接观察桩。交接桩只读取并验证实际中间图和回执，返回成功；不会创建云项目、真实相册、HTTP请求或确认回执。
3. 确认PrepareOnlineSelectionCommand.CanExecute后调用ExecuteAsync。通过公开ExportStatus通知观察真实“准备发布1/2”进度，同时核第一张PNG与完成回执实际存在、StopExportCommand.CanExecute=true，再调用StopExportCommand.Execute。未反射查找/触发方法，没有放宽业务身份校验。
4. 等待同一准备任务退出：状态“已停止准备发布”，IsExporting=false、Stop禁用，首轮交接次数0，已创建lease为Released，其声明拥有的图像/回执/pending均不存在，没有.tmp残留。取消从Stop命令调用到任务结束约12.3137ms。
5. 确认同一PrepareOnlineSelectionCommand重新可执行，以相同输入重试。约98.9598ms后交接恰好1次/2文件；逐项校验工作项目、StudioTargetId、源摘要、活动编辑VersionId、SelectionVersion与输出摘要；WIC实际加载尺寸保持1024×768。第二次独立lease同样Released、owned产物清理，两个源摘要不变，模拟对话框无错误或提示。

这是在第一张完整中间结果已写好、第二张尚未开始的真实安全边界取消，**不证明在原生RAW解码内部/WIC编码中途可立即停止**。使用既有原尺寸合成图，不改产品尺寸、位深、像素算法、命令可用性和源检查。没有像素质量改动，本场景也不能当作全部RAW/胶片栈画质等价验证。

组件宿主正常退出0，9份约50ms资源样本含启动与两命令，取样私有峰58814464字节、工作集109834240字节，2GiB门限未超。单次极短合成组件不是普通EXE内存/延迟成绩。两个释放manifest及资源原文件摘要留RESULT.json，完整本机运行根为artifacts/gj-arch-1213/cancel-command02；正式文件/真实账户/用户目录均未读取或修改。

首个cancel-command01在工具入口因路径字符串斜杠形式不同而拒绝，未构造业务组件。只修正工具的路径规范比较后新根运行成功，旧记录保留；没有反复放宽产品断言制造通过。

复跑从仓库根执行，要求不存在的新Case；环境覆盖运行根、本地应用数据与临时目录，所有PublishingIntermediateLease产物必须仍位于Case内：

```powershell
& docs/architecture/20261213/evidence/cancel-command/run.ps1 `
  -Case '<新的隔离运行根>' -Product '<RC4解压GuangJing-x64目录>'
```

`Program.cs`只用公开命令和属性、模拟对话框与只读交接桩；没有引用/修改src或tests工程。打包程序集哈希、命令断言、清理、重试与源安全分别有实际证据，窗口可见性/客户页面验收继续保持原有未验状态。
