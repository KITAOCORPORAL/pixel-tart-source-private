# Windows x64 交付与回退

**PARTIAL，内部试用候选。** 双击本机桌面「光镜 RC8 工作流版」。已验证真实快捷方式能打开工作台、通过关闭按钮正常退出。为保护旧工作区，沿用独立的 RC8 体验区。默认是空工作台。PSYLOS1 验收照片和测试数据库只在隔离回放目录。核对了原有 55 个快捷方式，摘要均未变。保留 RC4、RC5、RC6、旧工作树以及前四轮 RC8 候选。

## 构建身份

|项目|实际值|
|---|---|
|分支|`integration/guangjing-rc8-workflow`|
|基线|`824a4e6e447ae5dd439441249842b4913895798d`|
|最终产品源码|`311c220b0759be854390d9c27ddaf1a89dfbf982`|
|包内两个程序的产品版本|`2.3.0+311c220b0759be854390d9c27ddaf1a89dfbf982`|
|完整 Release 解决方案|.NET 10.0.401，17.45 秒，0 错误，487 警告。RC5 为 530，RC7 为 489。当前含 440 条 MSTEST0037，详见[分类](evidence/tests/checks05.json)|
|自包含发布|普通 WPF 桌面 17.093 秒、4 行警告。独立选片服务 4.121 秒、0 行警告|
|本机 ZIP|`GuangJing-RC8-311c220b-win-x64.zip`，161,363,256 字节|
|压缩包 SHA-256|`4767ec1f95b72b1d788ad68673d24556903facfda4809dc5c2db104e2a52782d`|
|展开内容|853 个文件，394,613,490 字节。压缩包和解压目录逐项核验，无额外或缺失项|
|程序|`GuangJing-x64/KitaoPhotoSelector.exe`，`service/PixelTart.SelectionApi.Server.exe`|

[候选摘要](evidence/release/package05.json) · [逐文件校验结论](evidence/release/file-check05.json) · [真实入口](evidence/color/release05/entry-summary.json) · [窗口截图回执](evidence/color/release05/capture.json) · [实际产品与测试改动](evidence/source-changes.tsv)。包和截图只留本地，Git 交付源码、脚本及脱敏记录。后续验收资料提交不改动程序。

## 实际启动与验证

- 普通快捷方式无截图钩子，不自动启动服务器，没有使用回归停止器。正常关闭耗时 2,313 ms，进程返回 0，独立库完整性、外键检查通过，六张业务表为 0 行。该耗时只表示关窗时间。
- 另以同一自包含 EXE 在全新运行根中只读捕获工作台。目视可见原生菜单、工作日历、工作区导航、任务中心和空项目区。专业及简易暗室图来自同一源码构建的正式 WPF 控件测试宿主，见[节点截图回执](evidence/color/graph-page05-final.json)。两个版本的验证方式已分列。
- 第二轮更新曾遇跨目录备份替换出错，核验原件未改、备份与新配置一致后改为同目录原子替换。第五轮验证上一轮快捷方式、启动器、配置与版本归属后再更新。旧入口未改，RC8 入口和配置有对应备份。详见[入口和 GPU](GPU_AND_ENTRY.md)。本机隔离启动器依赖既有 Python 环境。ZIP 内桌面程序与选片服务分别自带 .NET 运行时。独立选片服务需另行配置和启动，微信小程序源码未部署。
- [全仓结果](10_PERFORMANCE_AND_REGRESSION.md)仍有 94 条失败及 101 条未执行。[同项目回放](11_END_TO_END_ACCEPTANCE.md)包含生产服务、原生编码器、版本及文件核验，仍有受控交接。普通菜单长链、真实相机、外网、实体手机、外置盘热拔插未完成验收。暂不建议把该候选当作唯一商拍工作区。

## 只读复核

在本目录用 Python 3.11 或更高版本运行 `python evidence/verify-candidate.py`，可选传入 `--archive` 和本地 Windows ZIP 的完整路径。这个[核对脚本](evidence/verify-candidate.py)只读现有回执，逐一核对产品身份、两组 32 个绘图窗口、15 次手势分位数、两个图库副本、恢复与节点结果、四个选片相册、成片、测试总数及失败清单。传入 ZIP 时还会核对整个文件的 SHA-256、853 个条目的完整性和关键程序的摘要。已用第五包运行通过。校验通过只表示证据内部一致，保留 94 项失败和 101 项未运行，不能代替重新测试。

## 重建和回退

从上述产品提交取得干净源码。使用随验收记录保存的[发布脚本](evidence/release/publish.ps1)传入全新的外置 `Root` 以及完整 `SourceCommit`。若在验证记录提交上操作，须把该脚本、[打包脚本](evidence/release/package8.py)和[二次校验](evidence/release/verify-archive.py)一起置于产品提交之外，从产品提交的根目录调用。脚本校验 HEAD、产品及测试目录，分别以 `-c Release -r win-x64 --self-contained true` 发布，核对两个 EXE 的版本和运行时，重新解压逐文件核验。不同环境或编译路径下须重新计算摘要。

当前机器应保留发布根的 `unpacked` 与独立启动器配置，不删除其依赖目录。要恢复原版本，先正常关闭，保留 RC8 工作区和服务数据副本，使用原有版本的独立快捷方式及原工作区。需要回退本轮入口时仅恢复本机已备份的同一 RC8 配置与快捷方式组合，先核对对应程序清单。不要用旧客户端回写唯一一份新版确认数据。工程侧按[分批提交](evidence/commits.tsv)回溯，不改写其他分支。
