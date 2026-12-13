# 普通RC3准备送选取消/重试：BLOCKED

## RC4一次新方法复测

[RC4.json](RC4.json) 为03f2d050独立结果，保留原RC3两次阻塞。新方法按按钮Name/HelpText直接查询，忽略UIA瞬态禁用/失效的无关元素，尝试通过真正可见的“工作台（旧版工作区）”侧栏按钮或“旧版工作区”按钮切到有StopExport绑定的正式工作区。没有通过反射、内部标志或直接改状态切换。

独立新根cancel-rc4-01先普通创建项目、导入两RAW、打星保存并正常关闭，再新进程重开。此次恢复布局未找到符合可见/可用/Invoke条件的普通旧版工作区按钮，故停止，不再机械发送或反复尝试。未执行准备/取消/重试，仍为BLOCKED/UNVERIFIED；**没有断言所有布局都缺此入口，也没有声称产品取消失败**。

两进程均正常关闭退出0，无强杀，2GiB守卫未触发；fresh私有峰858083328字节/OS工作集907104256字节，恢复进程787001344/741289984字节。原图及隔离副本摘要不变，未启动服务/浏览器、未上传、未操作用户数据。实际记录在本机artifacts/gj-arch-1213/cancel-rc4-01；Git只留脱敏结果和来源摘要。下一步应先取得该实际布局的可见入口证据，不通过程序状态注入制造取消通过。

## RC3原始阻塞

产品 `2f2d506b2a826087a6f5076669fa7aeb203a5108`，与最终测量的发布映像SHA逐项核对。结果见 [RESULT.json](RESULT.json)。仅使用新的cancel01/cancel02隔离工程及从授权Sony A330/A550复制的两份同名FRAME.ARW，未改原rc3/stress证据、未启动选片服务、未点击上传、未打开浏览器。源与复制文件摘要结束后复核均不变。

源码中 `ReferenceColorWorkspaceView.xaml:922` 有StopExportCommand按钮，显示条件IsExporting；`ReferenceColorWorkspaceViewModel.cs:159`创建导出CancellationTokenSource、294绑定取消、220捕获取消并报告停止。默认 `PhotoGradePageView.xaml` 有发送按钮，但没有StopExportCommand绑定；旧版工作区可经26/78行普通入口切换。源码可达性不能替代可见按钮操作，本次没有用反射调用命令或切换内部标志。

首次cancel01通过正常入口创建摄影项目、扫描两RAW、进入暗室、打星并保存。请求准备后在枚举控件时遇UIA ElementNotEnabledException；故障清单仍有保存菜单。这是工具入口阻塞，不能当作产品取消失败。之后获得一次合理恢复授权，在cancel02新根创建并正常关闭fresh进程，再用新进程及--workflow-project/--studio-resume重开；通过DeliveryWaitDarkroom及SelectionControl确认发送按钮可用后发起准备。随后控件枚举再次ElementNotEnabledException，故障清单有“准备中”，没有可验证的停止按钮。两轮最终本地选片workspace均有1项目、2素材、0确认结果，说明准备后来完成；**不证明停止按钮不存在，也不证明取消/重试成功**。

两轮均未取得“可见且可用的停止导出已按下”证据，cancelInvoked和retryInvoked均为false，取消与重试场景保持BLOCKED/UNVERIFIED，不计PASS。没有继续循环尝试。后续需要一个可稳定观察准备中控件的正常入口，或由摄影师在相同普通窗口人工确认按钮和操作，才能关闭此缺口。

所有产品操作在新建且不切换用户输入的Windows独立桌面执行，限制2GiB并采样。fresh恢复进程正常退出0；失败进程按启动记录核对PID、创建时间、映像和独立桌面后发Escape及WM_CLOSE，日志记录正常退出，没有强杀。失败驱动提前结束后的守卫采样并非完整关闭全程，结果保留这个限制；已捕获所有样本均低于2GiB。

复跑工具链接历史只读PhotoObserver和普通UI驱动，不写产品。`Cancel.csproj`仅设置自有入口；`run.ps1`要求不存在的新Case、相同RC3映像和匹配源摘要，创建fresh后在新进程重开。首次阻塞的原日志/清单留本机，不提交可能含路径的原文。当前工具保留第二次阻塞状态，不能用其成功编译代替交互验收。开始新的运行前应先修正UIA瞬态对象枚举的观察方法；不需要更改产品或降低取消验收要求。
