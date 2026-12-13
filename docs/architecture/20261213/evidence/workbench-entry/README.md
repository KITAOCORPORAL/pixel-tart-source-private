# 独立持久工作台体验入口

## RC4 当前入口（已实际安装验收）

桌面 **“光镜 1213 RC4 工作台”** 已安装并在新非输入桌面打开真实lnk验收通过。正式源码 `03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`，从 [rc4-package.json](../rc4-package.json) 读取并重算四个产品文件摘要，另核对raw_r.dll，版本为 `2.3.0+03f2d0506722301cf874a66e9f8d8b9a79ddfc8b`。使用新 `%LocalAppData%/GuangJing1213RC4Workbench/runtime` 持久根，未使用RC3根或测试目录。

[RC4.json](RC4.json) 为本轮脱敏实际回执：首次启动前数据库不存在；普通WorkbenchRoot可见，无启动hook/回归内存停止器/外部服务；正常关窗2360.43ms、exit0，active回执退役。新生成主库integrity=ok、foreign-key0；项目、来源、档期、联机会话/照片、收支均0；天气关闭、LastPrimaryPage=Workbench。两个旧RC3快捷方式安装前后SHA完全一致，未覆盖。

本机可直接双击桌面“光镜 1213 RC4 工作台”。它依赖当前RC4解压包及本机Python路径；后续导入的个人项目仅留在新持久数据根。下文RC3是历史入口记录，继续保留，不将其回执冒充RC4通过。

已安装本机新快捷方式 **“光镜 1213 RC3 工作台”**，指向本轮解压RC3正式EXE。独立数据根为 `%LocalAppData%/GuangJing1213RC3Workbench/runtime`，持久保存后续使用的数据；`local`、`temp`也独立。此前“光镜 1213 完整候选版 RC3”双RAW回归入口保留，未覆盖。

新入口不装入演示项目、不启动选片/档期服务、浏览器或网络测试代理，不设2 GiB停止器，不配置任务回归预算；启动前校验EXE和三个核心程序集SHA及目录。只设置本次子进程环境，不改变系统/用户环境。明确隔离运行根，清除继承的验收、服务端点、启动hook等变量；新工作台天气与自动天气关闭。未导入旧授权或旧用户数据，免费版功能边界保留。安装器和启动器不发起HTTP请求；这不是Windows全局断网规则，今后用户主动启用联网能力应按产品自身配置处理。

## 真实快捷方式验收

使用 Windows ShellExecute 打开桌面实际 `.lnk`，在新建非输入桌面完成普通工作台可见检查，通过正常“关闭窗口”退出。**未注入启动钩子、未设置回归内存约束、未操作真实用户桌面。**

[RESULT.json](RESULT.json) 记录最终PASS：实际快捷方式启动、WorkbenchRoot及关闭按钮可见、正常退出码0，关闭约2344.26ms，launcher active回执正常退役。关闭后独立主库存在且 integrity=ok、外键0；项目、来源、档期、联机会话/照片、收支均0，新体验根保持空业务数据，LastPrimaryPage=Workbench、天气禁用。EXE/三个程序集摘要完整保存在结果。

验收器前两次在产品已经正常退出后，尝试对按PID打开的.NET Process读取ExitCode触发工具异常，失败材料保留；产品本身两次均有launcher exit0回执。改用关闭前持有Win32查询句柄后第三次实际lnk验收通过。未重建/清空体验根制造“全新”状态；最终回执如实 `databaseExistedBeforeSmoke=true`，同时首轮前数据库确实不存在、最终六类业务计数均0。

本机桌面旧RAW入口摘要（检查时）为 `c527177d211654315499090018213a915e6f07205c210807843fc9e58cef2a6c`，新入口摘要为 `04452c954656134045b3357282c2ca99f4fd229af4a4ce9b7181d0029ed9b214`；仅用于本机对账，不将lnk或含绝对路径profile上传Git。

## 可安装后续候选版的脚本

`install.ps1`支持从显式包清单读取路径安装**新的**独立工作台，已使用真实RC4清单完成上文安装。调用需提供完整源码commit、正式解压产品目录、包清单文件路径、新ExperienceFolder和新ShortcutName。任何目标已存在即拒绝，保留RC3及其用户数据。

清单须由实际包核验过程生成，结构为：`sourceCommit` 等于指定完整40位源码SHA，`binarySha256`提供 `KitaoPhotoSelector.exe`、`KitaoPhotoSelector.dll`、`RAWSelectionAssistant.Core.dll`、`PixelTart.Modules.AssetLibrary.dll` 四个真实小写SHA256。安装器逐文件重算并核验程序集/EXE内嵌产品版本以后缀 `+完整commit` 结尾；不从未知包自动接受或填造摘要。既有ZIP摘要清单若只含两个executables不足，须补齐四文件实际校验清单。

后续由主任务给出RC4真实参数后可调用：

```powershell
& docs/architecture/20261213/evidence/workbench-entry/install.ps1 `
  -Product '<已核验正式解压产品目录>' `
  -SourceCommit '<完整40位实际源码提交>' `
  -PackageManifest '<已核验包清单JSON路径>' `
  -ExperienceFolder 'GuangJing1213RC4Workbench' `
  -ShortcutName '光镜 1213 RC4 工作台.lnk'
```

脚本静态解析检查通过，RC4实际安装和快捷方式验收已执行。`EntrySmoke.cs`可以复用，无启动hook，结果另用新文件；首轮数据库不存在检查由安装前后证据与只读数据库核对共同完成。安装目标是本机持久体验路径，不是可跨账户复制的通用安装器，包移动或文件改变会拒绝启动而不改旧数据。
