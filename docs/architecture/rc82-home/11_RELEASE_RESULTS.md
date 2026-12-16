# Windows x64 候选交付

状态：PARTIAL，当前入口为第二候选 `53116ee796790196144caf9aaa2bf6d52457c623`。已完成自包含发布、逐文件验包、原快捷方式安全更新、普通启动关闭和独立安全截图。第一候选 `8bc42f85` 的快切18/32与WPF2GiB中断保留为历史失败。完整回归状态见 [10_REGRESSION](10_REGRESSION.md)。

桌面双击 **光镜 RC8.2 家庭工作流版**。独立数据根 `GuangJingRC82HomeWorkbench`，默认空工作台。原 RC8 等57个旧快捷方式摘要均未改，旧工作区保留。候选程序位于本机 `artifacts/gj-rc82/release02/unpacked/GuangJing-x64/KitaoPhotoSelector.exe`；工作台独立入口用本机已有 Python 隐藏启动器，包内两程序分别自带.NET运行时。独立选片服务另行配置和启动，快捷方式不会自动启动服务。

## 第一候选历史记录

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

第一候选正式快切两轮仅18/32，随后定位重开后相邻照片未准备的回归，第一包及结果保留。第二候选实际发布与切换结果见下节。

新增 `evidence/release/update-workbench.ps1`、`check-idle.py`、`publish-profile.py`。执行时先核对前包、原profile、旧入口烟测、当前快捷摘要、四组件及启动器；检查active回执与精确候选EXE/本入口启动器仍在运行时拒绝，不终止任何进程。备份原profile、快捷方式和启动器，保存独立workspace逐文件摘要；仅在原数据未改变、归属仍匹配后同目录原子更新profile和本快捷图标，原包不改。之后从实际.lnk进行普通生命周期复验，其他57快捷继续逐项核对。安全截图另用新runtime，正式workspace及旧版本资料不搬移。

安全切换脚本以明确冻结源码的新manifest和全新entry02取证目录执行，结果见下节。回退依据entry02/backup恢复同一RC8.2配置和快捷组合前，仍必须先确认本入口无活动实例、保存数据备份；不能覆盖其他版本入口或客户资料。

## 第二候选 53116ee7（当前入口）

实际源码 `53116ee796790196144caf9aaa2bf6d52457c623`，自包含普通桌面和服务版本均 `2.3.0+53116ee796790196144caf9aaa2bf6d52457c623`。WPF发布15.149秒、4行警告、0错误；服务5.096秒、0警告、0错误。ZIP `GuangJing-RC82-53116ee7-win-x64.zip`，161406897字节，SHA-256 `385497131ce3f5d5d326fb0936f272ce9b62cd9f7dbba7edcd8ea7875c0903f6`。展开853文件、394731917字节，逐文件解压核对和独立二次验包PASS。

[第二包](evidence/release/package02.json) · [二次验包](evidence/release/verified02.json) · [安全切换](evidence/release/switch02.json) · [实际入口](evidence/release/entry02.json) · [安全截图](evidence/release/capture02.json)。新程序位于 `artifacts/gj-rc82/release02/unpacked/GuangJing-x64`，桌面仍双击“光镜 RC8.2 家庭工作流版”。第一包release01和RC8各旧版本保留。

切换前验证旧profile、原快捷烟测与摘要、原启动器、四组件，精确检查无active回执或候选进程。将原profile/快捷/launcher备份至本机entry02/backup，只更新本RC8.2配置和图标。切换前后独立workspace逐文件摘要完全相同，其他57快捷方式摘要未变。未搬移、覆盖或清空照片、库或客户资料。

普通真实.lnk再次打开工作台、通过关闭按钮正常退出2311.8612ms、exit0，无hook、服务或回归内存停止器，active正常退役。Win32截图仍记录不可验证表面，不冒充通过图。相同第二包另用新runtime只读WPF捕获工作台，已目视，正常关闭2227.401ms、exit0，图仅留本机 `entry-capture02/run/workbench.png`。两次安全工作台图内容摘要相同符合空工作台未变，不代表产品二进制相同。

第二候选六工程全量4240项：4051通过、88失败、101未执行；服务另4/4，完整WPF未触2GiB。106图及175八态和91项DPI合同通过；失败、工具竞态与独立复验详见[回归](10_REGRESSION.md)。第一包18/32及WPF2GiB停止记录继续保留。
