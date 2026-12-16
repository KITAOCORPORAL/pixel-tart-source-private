# Windows 实际运行验收

## 第二候选 53116ee7

**PARTIAL**。实际流程区分普通程序、正式组件、诊断程序和后端。使用独立非输入桌面及新目录，未触发浏览器、发送邮件或访问真实客户图库。截图和原始输出只留本机。所有相对取证路径从 `artifacts/gj-rc82` 起算。

|环节|结果|目视或数值证据|
|---|---|---|
|正式 EXE 与桌面快捷方式|PASS|[入口](evidence/release/entry02.json) 正常打开、关闭退出 0。直接窗口抓取空白，另在隔离工作区通过只读捕获钩取得 `entry-capture02/run/workbench.png`。可见菜单、导航、日历和空工作台。两处任务空状态重复，开始分片旁问号含义不清，底部较紧。|
|正式 EXE 浏览和滑杆|PASS，限两张 RAW、四项工具|[原生测量](06_INTERACTION_PERFORMANCE.md) 两轮各 32 个正确绘图，15 次拖动、保存及重开一致。未直接测屏幕扫描。|
|普通程序画布导出|PASS|全新合成工程，点击可见导出后在所属进程系统保存窗口确认，实际读回 1920×1080，透明 2,072,064 像素，非透明 1,536，ICC 3,144 字节。源未变，正常退出。见[导出记录](evidence/workflow/canvas02/README.md)。|
|正式 WPF 暗室|PARTIAL|`tests02/full/RAWSelectionAssistant.WpfTests/outputs/rc82-real-raw/real-page.png`。中央完整照片、右侧基础滑杆、预设缩图与双照片胶片条可见。右上直方图在取证时仍为空，未选节点。`qualifier/qualifier.png` 见色相 358°、柔化、反选和实际黑白检查图。不能由这两图判断显示校准精度。|
|图库页面|PARTIAL|`gallery02-01/5000/page.png` 实际 5,000 条，图格和集合总数一致，中途有 X3F 失败占位。滚动与内存见 [07](07_DARKROOM_WORKFLOW.md)。|
|五档逻辑 DPI|PARTIAL|[诊断版复核](10_REGRESSION.md)，106 图与 175% 八态，91 项断言通过，保留 17 张重叠提示。物理跨屏和 Windows 真实缩放切换未知。|
|同项目商拍|PARTIAL|[回放与交付](08_MODULE_INTEGRATION.md) 分进程正式组件，未从单个普通窗口逐菜单贯穿，也未验证实体相机、Eagle 服务、微信真机或外置磁盘拔插。|

## 额外专项与冲突证据

第二候选的[独立应用](evidence/workflow/release02/isolated-app.json) 15/16、[图像](evidence/workflow/release02/isolated-imaging.json) 34/35、[正式编译 CMS](evidence/workflow/release02/managed-final.json) 24/24。第一候选[应用](evidence/workflow/isolated-app.json)、[图像](evidence/workflow/isolated-imaging.json)和 [CMS](evidence/workflow/managed-final.json) 分母及结果相同。图像使用两份授权 JPEG 派生三张 6000×4000 或 7008×4672 测试图，方向 1、6、8。不能替代相应分辨率的相机 RAW。未将这些专项计入全量。

两项失败在收藏与使用记录的第三步。同一 `NativeExport` 进入 Windows 保存对话框后，UI 自动化提供程序报 `InvalidOperationException`，没有留下足够证据定位具体控件。另用同一普通 EXE 经 Windows 原生文件名框和确认动作成功导出，说明该路径能导出，原两条失败仍保留。额外画布后端两项中，生产步骤在主动卸载后仍期待收到丢失源预览错误而失败，独立进程重开导出逐像素相同。未核实页面重新可见时所有缺失文件提示。详见[后端原始断言及边界](evidence/workflow/canvas02/backend-summary.json)。

复杂画笔原用例 20 笔、20,000 个点，512×342 覆盖图，约每 20 ms 请求一次。28 路并发的常规 Core 测试首帧未早于 1,000 ms，单独用原程序集重跑首帧 262.62 ms，过程中 41 帧，最后值 99。此为合成输入后台处理，未测实体手写笔和屏幕显示。[原失败和隔离结果](evidence/workflow/release02/complex-mask.json)同时保留。
