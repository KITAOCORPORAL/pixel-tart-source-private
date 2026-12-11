# 光镜 RAW 暗室交付候选桌面入口

在公司台式机双击「打开光镜 RAW 暗室交付候选」。入口用普通自带运行时的 Windows x64 Release `d28795e4` 打开 `bayer-confirmed-full01/project.ptstudio.json`。胶片条有两张同名 Sony A7 IV ARW，打开时活动照片是竖片 B，只有 B 有客户确认标记。浏览器已锁定 r5 只确认 B 的「客户送选纹理亮版」(+1.25 EV)，B 的当前主变体仍是「摄影师暗版」(−1.5 EV)，手选的是 A。 [实际快捷方式验收](SHORTCUT_RESULTS.json)

公司机的隔离 Windows 桌面用 ShellExecuteEx 实际打开快捷方式两次，复用同一窗口及同一选片服务。运行中映射的 EXE、主 DLL、Core DLL 均与发布清单给出的摘要一致。点击可见关闭按钮后，光镜退出码 0，候选启动器终止自有服务，服务退出码 1，监听端口释放。私有字节峰值 1388.4 MiB，Windows 记录的峰值工作集 1318.2 MiB，均低于各自的 2 GiB 守卫。原片、确认数据以及五个原桌面入口通过前后摘要核对。

入口沿用 12 月 9 日的安装和复用逻辑。配套本机选片服务使用已有同源码普通发布的独立副本。它只按需使用这个示例项目的服务状态，依赖准备示例时的 Windows 账户解封 DPAPI 保存的入口凭证。在公司机可用现有脚本复验已有入口。

```powershell
$runRoot = 'E:\Kitao-IsolatedRuns\company-raw-darkroom-20261211'
$entry = 'docs/validation/company-sony-raw-delivery-20261209/entry'
$link = '打开光镜 RAW 暗室交付候选.lnk'
$case = Join-Path $runRoot 'bayer-confirmed-full01'
& "$entry/install.ps1" -RunRoot $runRoot -Case $case -DeliveryResult (Join-Path $case 'DELIVERY.json') -ProductDir candidate-d28795e4-release -ServiceDir selection-service -ShortcutFileName $link
& "$entry/smoke.ps1" -RunRoot $runRoot -OutputRoot $newSmokeDirectory -Dotnet $dotnet10 -ShortcutFileName $link
```
