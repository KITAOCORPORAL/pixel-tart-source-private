# Windows x64 候选交付

状态：PARTIAL，内部试用候选。源码冻结 `8bc42f8587f52e8362aedb66e17e015678868252`。普通快捷方式已实际打开工作台、正常关闭；五档逻辑DPI已完成；第一轮全量WPF触2GiB守卫中断，完整回归尚未完成。不要把此候选当作唯一商拍工作区。

桌面双击 **光镜 RC8.2 家庭工作流版**。独立数据根 `GuangJingRC82HomeWorkbench`，默认空工作台。原 RC8 等57个旧快捷方式摘要均未改，旧工作区保留。候选程序位于本机 `artifacts/gj-rc82/release01/unpacked/GuangJing-x64/KitaoPhotoSelector.exe`；工作台独立入口用本机已有 Python 隐藏启动器，包内两程序分别自带.NET运行时。独立选片服务另行配置和启动，快捷方式不会自动启动服务。

|项目|实际结果|
|---|---|
|WPF自包含Release发布|14.803秒，4行既有警告，0错误|
|SelectionApi自包含Release发布|4.472秒，0警告，0错误|
|程序版本|两程序均 `2.3.0+8bc42f8587f52e8362aedb66e17e015678868252`|
|ZIP|`GuangJing-RC82-8bc42f85-win-x64.zip`，161405016字节|
|ZIP SHA-256|`500f5ab67980755cf4752be094e400502e1d221a97ba77d22eabf6e6d6cbefc9`|
|展开内容|853文件，394724237字节，每文件摘要及长度独立二次核对通过|

[完整包清单](evidence/release/package01.json) · [二次验包](evidence/release/verified01.json) · [真实普通入口](evidence/release/entry01.json) · [只读安全截图](evidence/release/capture01.json)。照片、数据库、密钥、测试输出未入包；包和截图仅保留本机，不上传Git。

普通.lnk在私有非输入桌面打开真实自包含EXE：工作台可见，关闭按钮正常退出2349.0867ms，exit0，无启动hook、服务或回归内存停止器。active归属回执正常退役。新SQLite完整性/外键检查通过，Projects、ProjectSources、ShootBookings、TetherSessions、TetherAssets、FinanceTransactions均0行。

普通Win32 PrintWindow在此硬件返回内容不可验证的表面，已真实记录 `captureAvailable=false`，不将其当作画面通过。另在全新隔离runtime以相同候选EXE、只读WPF捕获hook生成安全工作台图，已实际目视原生菜单、项目导航、工作日历、任务中心、空项目区域。正常关闭2285.364ms、exit0；截图本机 `artifacts/gj-rc82/entry-capture01/run/workbench.png`。普通入口验证与带只读捕获hook验证分别记账，不混淆。

发布脚本 `evidence/release/publish.ps1 -Root <全新目录> -SourceCommit <完整40位提交>` 检查源码、干净产品区和版本，输出新目录，打包及解压逐文件核验。入口安装拒绝已有同名新入口，不覆盖其他开发成果。所有构建输出在独立外置路径。

回退使用旧版本既有入口及对应旧工作区；保留RC8.2数据副本，不让旧客户端回写唯一新版数据。此次不删除旧版本、不reset、不强推。后续文档及测试回执提交不改变已发布程序。

## 第二候选切换准备（尚未执行）

第一候选正式快切两轮仅18/32，父级已定位重开后相邻照片未准备的回归，第一包及结果保留。拟发布全新 `release02`，当前未绑定其源码、未构建、未切换。现有快捷方式仍指向第一候选，不将计划中的修复写成已完成。

新增 `evidence/release/update-workbench.ps1`、`check-idle.py`、`publish-profile.py`。执行时先核对前包、原profile、旧入口烟测、当前快捷摘要、四组件及启动器；检查active回执与精确候选EXE/本入口启动器仍在运行时拒绝，不终止任何进程。备份原profile、快捷方式和启动器，保存独立workspace逐文件摘要；仅在原数据未改变、归属仍匹配后同目录原子更新profile和本快捷图标，原包不改。之后从实际.lnk进行普通生命周期复验，其他57快捷继续逐项核对。安全截图另用新runtime，正式workspace及旧版本资料不搬移。

脚本仅准备并解析，未运行构建、入口切换或测试。后续须使用明确冻结源码的新manifest和全新entry02取证目录。回退依据entry02/backup恢复同一RC8.2配置和快捷组合前，仍必须先确认本入口无活动实例、保存数据备份；不能覆盖其他版本入口或客户资料。
