# 第三候选原生画布导出复验

绑定正式自包含release03，源码d5f856a8d6bebf41e4a9148be0aac1747d397f71。全新隔离canvas-native03、canvas-backend04，不覆盖二包结果。产品清单所有二进制先核摘要；驱动仅操作自身PID所在非输入桌面，合成PNG，自有新素材库，无浏览器/资源管理器、客户文件或输入桌面。产品、已有测试和断言均未修改。

## 正式EXE生产与独立重开：PASS / PASS

生产流程保持二包原断言：可见素材库导航→新建库→真实系统目录选择器→新建自由画布→可见导入→真实OpenFileDialog→合成PNG→保存→可见CanvasExport→真实SaveFileDialog，按所属HWND控件1001写入/读回文件名、IDOK确认。目标文件必须不存在。

第一次产品正常关闭后，新驱动/新产品进程仍使用本隔离runtime，通过可见素材库菜单“打开已保存画布”→“自由画布”恢复，再由CanvasExport+系统SaveFileDialog导出独立新文件。两次1920×1080，透明2,072,064像素、有色1,536像素、ICC3144字节。输出文件字节/摘要完全一致，合成源未变，与二包同合成结果亦相同。没有重建配方、直接调用产品API或注入ViewModel。

生产产品PID19832正常exit0，私有峰547,631,104字节/工作集450,318,336字节；独立重开PID41828正常exit0，私有峰536,911,872/工作集429,170,688字节。两次2GiB guard未触。native-result/reopen、guard、launch、save-dialog和summary/readback包含脱敏证据。此为真实窗口UIA+Win32原生消息验收，非物理输入/DPI/真实摄影样片验收；没有用导出图片冒充窗口截图。

## 原后端测试：保持1 FAIL / 1 PASS

第三包tests03普通Release绑定原测试：TransparentImportTransformGestureSaveExportAndMissingSource仍在先主动Unloaded后要求SourceErrors刷新处FAIL；此前PNG/ICC/alpha及直接view导出一致性都已过。既有生命周期使SuspendPreviews后LoadPreviews不执行，原断言保持不变，不能报此测试总PASS，也不能用本补验冲销该失败。新独立进程IndependentProcessReopenAndExportPixelsMatch PASS。三个160×120PNG字节完全相同、ICC3144字节。guard均未触；backend-summary给出TRX摘要。

## 原失败边界与复现

二包和三包的原NativeExport UIA SaveFileDialog专项由统一全量/额外回归统计，未在此修改或标成修复。本专项证明相同正式入口经已有所属Win32字段/确认方式可导出且重开一致，不证明其旧UIA provider调用方式已修好。二包canvas02全部证据保持。

辅助NativeCanvas相对canvas02仅改包绑定并增加reopen分支；NativeCanvas.csproj引用原WindowDriver，保留其2GiB guard和所属PID窗口枚举。backend.py仍调用原Release测试；readback.py仅读取指定合成导出。所有本组驱动/测试/产品进程已自然退出。后台全量和DPI由其他独立目录并行，资源峰值属本进程，不当作独占性能结论。
