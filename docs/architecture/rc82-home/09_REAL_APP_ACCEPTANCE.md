# Windows 实际运行验收

## 第三候选 d5f856a8

**PARTIAL。** 当前桌面入口为“光镜 RC8.2 家庭工作流版”，绑定普通自包含第三候选 `d5f856a8d6bebf41e4a9148be0aac1747d397f71`。使用独立非输入桌面和隔离数据。没有访问用户图库、自动打开浏览器、发送邮件或联系真实客户。截图、原始TRX、图像和数据库仅留本机；文档路径均相对本报告目录。第一、二候选结果在后文保留。

|层级与路径|真实结果|证据与局限|
|---|---|---|
|普通EXE与实际桌面快捷|PASS|[入口03](evidence/release/entry03.json)实际打开工作台、正常关闭2307.198ms/exit0；无hook、服务或回归停止器。原工作区和其他57入口保留。Win32抓取空表面原样记false，另新runtime只读WPF捕获工作台并目视，[截图03](evidence/release/capture03.json)。不混淆普通入口与带只读捕获hook画面。|
|普通EXE浏览及调色|PASS，限定范围|[第三版正式测量](06_INTERACTION_PERFORMANCE.md)两轮各32/32正确绘图，15工具手势及保存重开通过；冷暖取证文件替换首次失败保留，temperature02完整重跑另列。仅两张授权RAW和四项工具，不是全部场景帧率/物理扫描。|
|普通EXE画布导出及独立重开|PASS / PASS|[原生流程](evidence/workflow/canvas03/README.md)、[汇总](evidence/workflow/canvas03/summary.json)：可见菜单、系统选择器、导出按钮及所属SaveFileDialog；两次1920×1080，透明2072064、有色1536像素、ICC3144字节，完整PNG相同，源不变，产品正常退出。未用导出图片冒充窗口截图。|
|正式WPF专业节点页面|PASS，控件与像素范围|[控件专项](evidence/tests/graph-controls03.json)为测试窗口承载正式页面，授权A550、PV8线性ProPhoto D50；+1EV分支使预览均值由52.4073变64.5778，连接、Undo/Redo、保存重开和模式切换关系保持，简单模式专业组38 DIP。不是普通EXE全菜单/鼠标验收或C1对照。|
|实际RAW基础曝光与蒙版|PASS，独立补验|[scene03](evidence/tests/scene03/README.md)绑定tests03同源普通生产组件，A550一节点一笔画笔、锁定/Undo/Redo/变体/缩图/保存；第二独立进程重开配方/变体/预览像素一致。两份4608×3072 TIFF16完整文件相同，正式Inspect最大误差0。只读WPF图已目视。不是复杂画笔实时吞吐，也不冲抵旧SceneExposureV1 FAIL。|
|五档逻辑DPI|PASS，逻辑合同；物理未验|[全量与DPI03](10_REGRESSION.md)，106图及175八态、91合同通过，17张启发式重叠提示保留。已查看五档工作台和175八态联系图；真实Windows缩放切换、跨屏和显示扫描未验。|
|项目/客户/交付链|PARTIAL|[第三轮回放](08_MODULE_INTEGRATION.md)为正式服务/组件分进程、独立SQLite与真实文件通知，同项目身份保持。不是单普通窗口全流程；实体相机、Eagle、微信真机、外网、邮件发送和外盘热拔插未验。|
|大图库|PARTIAL|[暗室/图库](07_DARKROOM_WORKFLOW.md)列源内容数、重复路径、5000条页面与内存条件；不能将混合合成/重复样本当5000独立真实RAW或商拍实测。|

## 第三候选补充回归与原FAIL

[独立应用](evidence/workflow/release03/isolated-app.json)15/16，[图像](evidence/workflow/release03/isolated-imaging.json)34/35，[正式Release CMS](evidence/workflow/release03/managed-final.json)24/24。图像使用两份授权JPEG派生6000×4000及7008×4672、方向1/6/8，源摘要未变，不能冒称对应相机RAW。两项硬编码的旧外部CMS媒体未提供，未读未经授权来源。专项不加入全量分母，也不替换[全量88失败和101未执行](10_REGRESSION.md)。

- 收藏与使用记录第三步的原NativeExport专项仍在Windows保存对话框UIA提供程序处失败，未留下足够证据定位具体控件。[原生Canvas03](evidence/workflow/canvas03/native-save-dialog.json)及[独立重开](evidence/workflow/canvas03/native-reopen-save-dialog.json)通过所属Win32字段/确认方式成功，证明正式路径可导出且重开一致，不证明旧UIA调用已修复。原异常保留。
- [原画布后端两项](evidence/workflow/canvas03/backend-summary.json)为1 FAIL/1 PASS。生产方法主动Unloaded后仍要求SourceErrors刷新而失败；独立进程重开/导出通过。[读回](evidence/workflow/canvas03/readback.json)三份160×120PNG字节相同、ICC3144字节。不能用像素通过抹掉卸载后缺失源提示的FAIL，也未证明再次显示时提示已覆盖。
- [旧SceneExposureV1空引用](evidence/tests/scene03/legacy-failure.json)发生于普通Release测试设SceneLocalExposureEv后直接取仍为null的SceneExposure.Mask，诊断setter在该构建为空；测试源码17行，RawLocal63–81行，默认null定义23行，详情见[根因与边界](evidence/tests/scene03/README.md)。保留原FAIL，不改断言、不改为跳过。正式PV8曝光节点真实RAW补验使用另一条可达产品路径，未启用诊断开关，不能改变此旧测试结果。
- [复杂画笔原全量与独立对照](evidence/workflow/release03/complex-mask.json)：20笔/20000点，原全量28路并发首帧未早于1000ms，原FAIL保留；同一未改程序集单独重跑首帧183.3623ms、过程中71帧、末值99、并发上限1，通过原断言。该数据为合成输入后台覆盖图计算，不是手写笔/物理屏幕或真实RAW交互。第三版区域剪枝与逐点参考保序证据另见[蒙版比较](evidence/mask/README.md)。

## 编译和资源口径

第三候选[正式方案构建](evidence/workflow/release03/build.json)487警告、0错误；另新输出根显式 `ShouldUnsetParentConfigurationAndPlatform=false` 的完整Release仍487/0，[配置传播和CMS](evidence/workflow/release03/explicit-release.json)单列。普通发布包、测试宿主、解决方案组件及诊断DPI各按其实际摘要核对，不互换来源。所有本组辅助和产品进程已退出，2GiB守卫未为达标调高；第一候选超额停止与辅助设置失败留在各自证据中。

---
# 历史候选实际运行验收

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
