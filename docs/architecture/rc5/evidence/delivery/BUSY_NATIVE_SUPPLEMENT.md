# 一次原生观察方法改进后的补验

第三包相同EXE/source SHA，独立`busy-selection-native01`和`busy-tiff-native01`副本；原busy实验和workflow06未改。本次只各执行一次，不改产品/tests、不打开浏览器、不强制终止。

方法调整：启动后预核主窗HWND/PID，TIFF独立观察线程仅枚举自己的输出目录，发现非JSON/非锁、没有完成收据的实际文件开始写入即记录QPC并PostMessage WM_CLOSE；送选仍观察真实disabled。原生读取MessageBox标题/正文后不调用Inventory/UIA枚举，使用WM_COMMAND IDOK=1请求正常确认。

## 实际观察

- **TIFF在途关窗保护PARTIAL（新增可信在途证据）：** 专属目录的stage `.tmp` 已有199,959字节，完成收据不存在；QPC 4602660123661、频率10,000,000 Hz，观察线程核PID43036后立即发WM_CLOSE。普通产品出现“光镜未关闭”和完整“正在读取照片、送选或导出，请待任务结束后再关闭。”正文，窗口当时仍存活。不能再归为未观察TIFF在途。
- **送选保护PARTIAL：** 实际disabled后向预核主窗发WM_CLOSE，同样出现完整OutputBusy提示和存活窗口。
- 两组均按IDOK=1发送后提示框8秒内未消失，驱动据实BLOCKED；未改成重复其他按钮以制造本方法PASS。本次不证明“提示正常消失并能继续编辑”的完整交互。
- 后台生成完成记录独立校验：送选新2输出、TIFF新1输出有CompletedAt晚于本次启动且OutputHash匹配实际文件。TIFF预期2张未完成整体，不能以1张输出替代完整导出成功。

## 安全收尾

原生确认超时后，仅为安全收尾，用先前验证过的本机MessageBox正常确定消息（实际ID2）及WM_CLOSE。清理再次核创建UTC、EXE SHA、专用非输入desktop、窗口PID，未访问其他实例。两个owned PID40940、43036已退出，产品日志均记录退出；附加等待无法取码则保留null，不冒充0。没有强杀。

BUSY_NATIVE_SUPPLEMENT.json为脱敏回执，含实际窗口文本、QPC/相对文件/大小/未完成标记、后续成品摘要及清理。当前结论：两类真实OutputBusy保护分支已观察；完整提示确认后继续工作的UI流程仍BLOCKED。保留此前实验结论，不追逐重试，也不把本次受阻归为无证据的产品缺陷。
