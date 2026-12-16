# 二包画布导出补验

源码固定53116ee796790196144caf9aaa2bf6d52457c623。该专项没有修改产品、已有测试、断言或基线。只操作全新合成工程、自有PID、专用非输入桌面，无浏览器/资源管理器。原始失败保留。

## 正式EXE真实导出 PASS

NativeCanvas.cs复用已有WindowDriver的PID/桌面窗口枚举、可见UIA动作及2GiB guard；所有控件查找限所属进程。普通release02自包含EXE执行：素材库可见导航→新建素材库→系统目录选择器→新建自由画布→可见导入→系统OpenFileDialog→合成PNG→保存→可见CanvasExport→真实SaveFileDialog。

系统保存对话框类别#32770、文件名控件1001、确认控件1，写入后读回路径，使用所属窗口WM_COMMAND IDOK。输出目标事先不存在，不覆盖。读取导出PNG：1920×1080，透明2,072,064像素，有色1,536像素，ICC3144字节，合成源摘要不变。正式产品正常exit0，私有峰544,727,040字节、工作集峰450,404,352字节，2GiB guard未触发。证据native-result/native-save-dialog/native-guard/native-launch/readback.json。

此为真实产品入口+原生UIA/Win32消息验收，不声称物理鼠标、高DPI或真实摄影样片验收。未新拍窗口截图，不以输出PNG冒充窗口截图。未清除两个历史UIA自动化失败。

## 原测试后端补验：1 FAIL、1 PASS

原Release测试程序集摘要和tests02候选绑定均核对。TransparentImportTransformGestureSaveExportAndMissingSource使用全新合成根，已完成PNG尺寸、透明度、ICC、取消及ExportTransparentTo字节一致性检查，但总测试FAIL于缺失源预览状态断言。源码显示此前主动RaiseEvent(Unloaded)调用SuspendPreviews，后续LoadPreviewsAsync因_suspended返回，测试没有Resume/Loaded前置；不能把隐藏页面停止计算当作可见页面缺失源恢复已通过。既有断言原样保留，没有修改。

保存工程的IndependentProcessReopenAndExportPixelsMatch在另一个进程PASS，160×120三个输出PNG文件摘要完全相同，ICC3144字节。producer私有峰83,517,440字节、reopen68,759,552字节，两者guard均未触发。backend-summary.json包含逐项TRX摘要。原始TRX/test.log保留本机canvas-backend03；首次辅助guard观测进程退出竞争未形成摘要的canvas-backend02也保留，不把它报成通过。

## 第二包已有专项失败比较

app-extra02 Favorite第三阶段、imaging-extra02 Usage第三阶段均与首包同一NativeExport第二Task.Run中的UIA provider InvalidOperationException；前两阶段PASS，最终PNG/NativeExport回执未产生。没有从现有堆栈推断精确是查找、SetValue还是Save Invoke。新增正式EXE Win32方法成功证明导出入口、系统对话框和PNG编码在本隔离案例可用，但不修改两个原测试FAIL。

## 复现辅助

backend.py接tests02、新根、仓库根，先produce再独立reopen，单项失败仍保留并继续可用保存工程，最终退出码反映整体失败。NativeCanvas.csproj仅构建外部原生驱动，包含既有WindowDriver源码，无产品引用或注入；由现有desktop.py启动，参数是全新根及正式EXE。运行前核对release02 package.json各binarySha256。readback.py只读取指定合成导出与摘要。summary.json记录源码/工具/包绑定。
