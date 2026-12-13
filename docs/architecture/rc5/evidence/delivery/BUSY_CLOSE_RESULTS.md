# 第三包普通窗口在途关窗增量实验

产品 `2.3.0+ef460de5740f22be916b6eda9e546b7580823d39`，EXE SHA `f192386df6c65784937e23dd0b46c4ac768cd2560aa43a97c24a5e73c4e91fb2`。只在独立busy-*临时副本、独立非输入桌面运行；拷贝已获准A/B测试RAW、数据库和工作文件，工作文件路径改为自己的副本。没有改产品/tests，没有读其他照片，没有触碰workflow06成功目录，没有浏览器或强制终止。

**实证：送选生成期间的OutputBusy保护PARTIAL；TIFF导出在途保护UNVERIFIED。** 不能据这组实验宣称两类在途关窗均完整PASS。

## 真实操作与观察

正常窗口打开副本工作文件，勾选两张照片。送选组点击“发送客户选片”，实际观察按钮disabled后点击主壳“关闭窗口”；TIFF组通过“导出主变体→导出所选→本机文件夹选择器”启动，尝试立即点击“关闭窗口”。未反射执行命令、未修改ViewModel或人为设置Busy。

| 独立case | 真实结果 |
|---|---|
| busy-tiff-01 | 快速选择文件夹首次提交只导航到目录，驱动未等到选择器关闭即超时；没有证实TIFF在途。之后普通取消/关闭退出。 |
| busy-selection-01 | 驱动Find helper本来过滤disabled，无法观测送选按钮disabled；实际送选完成2份新冻结输出，错过忙窗口，随后正常关闭。 |
| busy-selection-02 | 实际观察按钮disabled并点击关闭，完整“正在读取照片、送选或导出，请待任务结束后再关闭。”及“光镜未关闭”标题可见，窗口仍活。UIAutomation对MessageBox确定按钮Invoke不支持，后续驱动BLOCKED；后台已完成2份新冻结输出。正常原生确认MessageBox后WM_CLOSE，独立等待退出码0。 |
| busy-tiff-02 | 文件夹提交后导出一份新TIFF并有匹配摘要回执，关窗UIA遇COM E_UNEXPECTED；产品随后日志退出，未观察OutputBusy，无法证明点击时仍在途。 |
| busy-selection-03 | 修disabled观测后再次实际命中同一完整OutputBusy提示，原生窗PID/标题/文本独立保存，windowStillAlive=true；后台完成2份新冻结输出。UIAutomation枚举在MessageBox期间阻塞，未能完整确认“消除提示后继续操作”；随后只对同PID/桌面普通WM_CLOSE安全退出。 |
| busy-tiff-03 | 再次正常TIFF导出一份新输出及匹配摘要回执；关窗时已结束/正在结束而正常退出，没有OutputBusy消息，仍不能计在途保护通过。 |

两个selection真实忙窗口证明保护分支确实运行、没有关闭窗口；两个新prepared输出都有Completed回执及完整OutputHash匹配，说明后台任务继续完成。它们不能替代后续用户可继续编辑/重试的完整UI验收。TIFF窗口太短、普通文件夹/模态框操作时序和UIA限制导致未获得可信的“点击时仍正在导出”证据，保留UNVERIFIED。

## 安全退出

所有清理仅使用创建回执匹配PID、创建UTC、正式EXE SHA和明确KitaoQA非输入桌面，EnumDesktopWindows再核窗所属PID；文件夹选择器普通取消、MessageBox正常确定、主窗口WM_CLOSE。没有Kill/TerminateProcess，不操作其他窗口或进程。

目前已核实验相关Driver和产品进程均不存活；相关产品日志均有退出。busy-selection-02独立等待得到exit0；部分从附加Process对象无法读取退出码，保持null，未冒充normal0。清理不将BLOCKED实验改写为PASS，完整原始UI清单/日志和运行根均保留本机。

`BUSY_CLOSE_RESULTS.json`为脱敏逐次记录（无本机绝对目录/凭据）。BusyClose.cs为增量普通UI驱动，仅独立busy模式使用，未走原正常工作流的失败强杀路径；失败时保留owned实例并正常消息收尾。本轮不继续叠加重试来追逐PASS，也不降低在途证据要求。
