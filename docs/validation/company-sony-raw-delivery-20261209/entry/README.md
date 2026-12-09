# Sony RAW 示例桌面入口

在 Windows 上使用已完成的普通 EXE 交付案例，运行 `install.ps1 -Case $case -DeliveryResult $receipt`。其中 `$receipt` 是此案例经 `delivery/verify.py` 逐像素核对产生的结果 JSON。安装脚本复查同名 A/B 原片的路径及 SHA-256、确认相册、B 的冻结及当前主变体、首导与重开成片以及配套服务状态，然后建立桌面快捷方式 **打开光镜 Sony RAW 示例项目**。本机运行目录默认 `E:\Kitao-IsolatedRuns\company-sony-raw-delivery-20261209`。复取到其他机器并重新运行时，请使用该机器实测产生的项目及回执。

可用 `smoke.ps1 -OutputRoot $newDirectory -Dotnet $sdk` 验收入口。在独立 Windows 桌面用 ShellExecute 打开实际 `.lnk`，从程序窗口核对当前 B 与客户确认标记，再打开同一快捷方式核对窗口和两个进程复用。验收驱动读取运行中的 EXE、主 DLL、Core DLL 映射及实际项目命令行，按同一工作文件核对两个 ARW、当前主变体和确认版本。最后点击可见关闭按钮，核对程序和本次专属服务句柄、双 2 GiB 守卫及退出回执。输出保存在新目录 `SHORTCUT_RESULTS.json`。

同一运行根可并存初版与修复版。安装时用 `-ProductDir candidate-c50a9ed4/ordinary-published -ServiceDir selection-service` 选择对应发布目录。路径可相对于运行根或使用根内绝对路径；写入配置时保存为相对路径。烟测默认读取安装所用目录，显式传入这两个参数时会先核对与快捷方式是否一致。

公司机已在 `full07` 实际双启这个桌面快捷方式。窗口显示两张同名 ARW，第一行是活动 B，只有 B 显示客户确认标记。工作文件仍保存手工只选 A、B 确认「客户送选纹理亮版」与当前主变体「摄影师暗版」。第二次打开复用同一窗口与服务。点击关闭后光镜退出码为 0，启动器终止本次专属选片服务，服务退出码为 1。守卫全程 244 次采样，两项指标均低于 2 GiB。旧完整候选快捷方式在安装前与关窗后的 SHA-256 一致。[实际桌面回执](SHORTCUT_RESULTS.json)
