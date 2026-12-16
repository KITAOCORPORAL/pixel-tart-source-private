# Windows x64 候选交付

## 第五候选 6b5c42c5

**PARTIAL。** 桌面双击 **光镜 RC8.2 家庭工作流版**。独立入口使用本机已有的 Python 隐藏启动器和 `GuangJingRC82HomeWorkbench` 数据目录。桌面程序和服务各自包含 .NET 运行时。入口不开启选片服务。旧版、用户工作区和 57 个其他快捷方式保留。版本绑定 `2.3.0+6b5c42c532e333beef0a3a280a065aa8d8a6ef47`，当前程序 `artifacts/gj-rc82/release05/unpacked/GuangJing-x64/KitaoPhotoSelector.exe`。直接运行包内 EXE 时不会获得本快捷方式的独立工作区设置。

[包清单](evidence/release/package05.json) · [核对结果](evidence/release/verified05.json) · [切换](evidence/release/switch05.json) · [实际快捷方式](evidence/release/entry05.json) · [另行取图](evidence/release/capture05.json)。

- 本地归档 `GuangJing-RC82-6b5c42c5-win-x64.zip`，161,412,593 字节，853 个文件解压后共 394,749,837 字节。ZIP SHA-256 为 `74c2b1cb2f311b4db3a64005a4349053d2e70c2fbc21942a79cead646fb90626`。解压及逐项核对通过。未上传二进制、照片、数据库或完整日志。
- 正式 WPF 发布 15.340 秒、4 行警告。服务 4.573 秒、0 警告。两者都没有编译错误。完整解决方案另计算，详见[回归](10_REGRESSION.md)。
- 切换前验证旧工作区文件、原图标与命令、二进制及无活动实例。保留 `entry05/backup`，只更新本快捷方式图标和同一版本的独立配置。用户工作区在切换前后、首次启动前按文件核对不变，其他 57 个快捷方式摘要相同。普通入口打开真实工作台，关闭耗时 2327.58 ms，进程正常退出。Win32 图像内容无法核验，另用同一 EXE 与临时空工作区只读捕获 WPF，已目视，关闭耗时 2369.69 ms。
- `release01` 至 `release04` 均保留。第四候选有手动导入后的保存故障，回退优先用此前独立版本与对应数据副本。任何恢复配置的操作应先正常退出、验证无活跃回执并备份当前数据，不能将旧版本直接指向唯一新版项目。

### 复核范围

[解决方案构建](evidence/workflow/release05/build.json)显式传递 Release 配置，16 个项目全部为 `release` 或 `release_win-x64`，MSBuild 21.68 秒，0 错误、488 警告。相比 RC8 多一条新保存测试内的可空警告。测试补强后[另行重建](evidence/tests/warning05.json) 0 错误、487 警告，6 项复验通过，发布程序未改。桌面和服务的 `publish`、普通解决方案编译、逐工程测试、诊断 DPI 版均有各自输出目录，不能将相同提交下的 DLL 视为逐字节相同。业务回放中的收片使用单独的回放构建，暗室和在线选片另用同版解决方案组件。由包内生产组件另验 GPU、文件发布、选片服务及受保护的交付历史。

[第五版汇总校验](evidence/release/audit05.json)已在家庭机使用本地 ZIP、实时入口配置、桌面快捷方式、同源工作台截图和逐项测试证据运行。853 个 ZIP 成员逐一对比了名称、长度与 SHA-256。校验器的 PASS 表示各类记录和实物对应。发布状态仍为 PARTIAL，全量含服务 4,068 通过、88 失败、101 未运行。[全量](10_REGRESSION.md) · [DPI](evidence/tests/dpi05/README.md) · [公司接手](12_COMPANY_HANDOFF.md)。第四版的 [5,440 份原有证据](evidence/tests/dpi04-backup.json)已逐项核对路径、长度与 SHA-256 并独立保留。

## 第四候选 a654bd2d（历史，有保存故障）

[发布](evidence/release/package04.json)、[二次核对](evidence/release/verified04.json)、[切换](evidence/release/switch04.json)、[快捷方式](evidence/release/entry04.json)、[取图](evidence/release/capture04.json)、[证据核对](evidence/release/audit04.json)。853 文件，归档 SHA-256 为 `06bc297051a1522862abc509d2811503cb692fb93eb2fc9dc11564a5f83a144c`。普通入口与另行取图均可正常退出，分别 2443.20 与 2348.17 ms。两次真实 A550 手动导入后建立 PV8 的首次项目保存失败，故由第五包取代，详见[保存故障](05_PROFESSIONAL_NODES.md)。

## 第三候选 d5f856a8（历史）

冻结产品 `d5f856a8d6bebf41e4a9148be0aac1747d397f71`，普通WPF和服务版本均 `2.3.0+d5f856a8d6bebf41e4a9148be0aac1747d397f71`。Release自包含发布：桌面18.054秒、4行警告、0错误；服务4.371秒、0警告、0错误。ZIP `GuangJing-RC82-d5f856a8-win-x64.zip`，161407991字节；展开853文件、394733965字节。逐文件解压核验及独立二次验包PASS。

[第三包](evidence/release/package03.json) · [二次验包](evidence/release/verified03.json) · [安全切换](evidence/release/switch03.json) · [真实普通入口](evidence/release/entry03.json) · [只读安全截图](evidence/release/capture03.json)。归档SHA-256：`53ab569daf990381f2e66d7361a1d087bb2c10aac26f3c4a2410d35ac0331eaa`。

桌面“光镜 RC8.2 家庭工作流版”当时指向release03。切换前再次核验二包profile/快捷/启动器/四组件及无active归属和精确候选运行进程；entry03/backup保留二包原profile、lnk和launcher。原包release01/02、独立workspace和其他57快捷方式完整保留，切换前后workspace逐文件摘要相同。

普通真实.lnk打开工作台、通过关闭按钮正常退出2307.198ms、exit0，无hook、服务或回归停止器，active正常退役。Win32捕获仍不可验证并原样记录false。相同第三包另用新runtime只读WPF捕获工作台，已实际查看原生菜单、模块导航、日历和空项目区域，正常关闭2219.4654ms、exit0；图只留本机 `entry-capture03/run/workbench.png`。第三候选完整六工程4243项：4054通过、88失败、101未执行；服务另4/4，完整WPF未触2GiB。新源106图、175八态和91DPI合同通过，仍保留17张重叠提示；详细源绑定差分及原失败见[回归](10_REGRESSION.md)。

### 第三候选构建核对

运行 `dotnet build RAWSelectionAssistant.sln -c Release` 时，未在解决方案列出的两个引用项目 `PixelTart.MatchV4.Dx12` 和 `PixelTart.BrowserCapture.Contracts` 输出为 Debug，源于 SDK 的父配置传播默认行为。第三轮分阶段业务回放使用这组解决方案组件。自包含发布及直接按 WPF 工程构建的全量测试依赖均为 Release。另在全新输出根显式传 `-p:ShouldUnsetParentConfigurationAndPlatform=false` 后，核实全部 16 个工程为 Release，21.65 秒，0 错误、487 条警告，含 440 条 MSTEST0037，CMS 24/24。警告总数与默认构建及 RC8 相同。

[配置与逐项结果](evidence/workflow/release03/explicit-release.json) · [项目联动](08_MODULE_INTEGRATION.md) · [第三包综合证据核对](evidence/release/audit03.json)。证据核对通过不抵消测试失败。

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

## 第二候选切换准备（历史记录）

第一候选正式快切两轮仅18/32，随后定位重开后相邻照片未准备的回归，第一包及结果保留。第二候选实际发布与切换结果见下节。

新增 `evidence/release/update-workbench.ps1`、`check-idle.py`、`publish-profile.py`。执行时先核对前包、原profile、旧入口烟测、当前快捷摘要、四组件及启动器；检查active回执与精确候选EXE/本入口启动器仍在运行时拒绝，不终止任何进程。备份原profile、快捷方式和启动器，保存独立workspace逐文件摘要；仅在原数据未改变、归属仍匹配后同目录原子更新profile和本快捷图标，原包不改。之后从实际.lnk进行普通生命周期复验，其他57快捷继续逐项核对。安全截图另用新runtime，正式workspace及旧版本资料不搬移。

安全切换脚本以明确冻结源码的新manifest和全新entry02取证目录执行，结果见下节。回退依据entry02/backup恢复同一RC8.2配置和快捷组合前，仍必须先确认本入口无活动实例、保存数据备份；不能覆盖其他版本入口或客户资料。

## 第二候选 53116ee7（历史保留）

实际源码 `53116ee796790196144caf9aaa2bf6d52457c623`，自包含普通桌面和服务版本均 `2.3.0+53116ee796790196144caf9aaa2bf6d52457c623`。WPF发布15.149秒、4行警告、0错误；服务5.096秒、0警告、0错误。ZIP `GuangJing-RC82-53116ee7-win-x64.zip`，161406897字节，SHA-256 `385497131ce3f5d5d326fb0936f272ce9b62cd9f7dbba7edcd8ea7875c0903f6`。展开853文件、394731917字节，逐文件解压核对和独立二次验包PASS。

[第二包](evidence/release/package02.json) · [二次验包](evidence/release/verified02.json) · [安全切换](evidence/release/switch02.json) · [实际入口](evidence/release/entry02.json) · [安全截图](evidence/release/capture02.json)。新程序位于 `artifacts/gj-rc82/release02/unpacked/GuangJing-x64`，桌面仍双击“光镜 RC8.2 家庭工作流版”。第一包release01和RC8各旧版本保留。

切换前验证旧profile、原快捷烟测与摘要、原启动器、四组件，精确检查无active回执或候选进程。将原profile/快捷/launcher备份至本机entry02/backup，只更新本RC8.2配置和图标。切换前后独立workspace逐文件摘要完全相同，其他57快捷方式摘要未变。未搬移、覆盖或清空照片、库或客户资料。

普通真实.lnk再次打开工作台、通过关闭按钮正常退出2311.8612ms、exit0，无hook、服务或回归内存停止器，active正常退役。Win32截图仍记录不可验证表面，不冒充通过图。相同第二包另用新runtime只读WPF捕获工作台，已目视，正常关闭2227.401ms、exit0，图仅留本机 `entry-capture02/run/workbench.png`。两次安全工作台图内容摘要相同符合空工作台未变，不代表产品二进制相同。

第二候选六工程全量4240项：4051通过、88失败、101未执行；服务另4/4，完整WPF未触2GiB。106图及175八态和91项DPI合同通过；失败、工具竞态与独立复验详见[回归](10_REGRESSION.md)。第一包18/32及WPF2GiB停止记录继续保留。
