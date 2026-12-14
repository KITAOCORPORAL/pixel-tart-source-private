# 光镜 RC6 Windows x64 交付记录

**PARTIAL，内部试用候选。** 双击本机桌面「光镜 RC6 工作台」。保留原始照片和交付备份。当前仍有失败测试，滑杆跟手程度和部分机型的 RAW 缩略图能力不一致，不建议直接替换商拍现场的唯一工作台。

## 版本与完整性

|项目|实测与依据|
|---|---|
|Git 工作分支|[performance/guangjing-rc6](https://github.com/KITAOCORPORAL/pixel-tart-source-private/tree/performance/guangjing-rc6)，由 RC5 报告 `a5148284605e6cc89f36040c45a4250d330fa568` 建立，RC5 产品 `70b59411ce74b2f0da855d9b1bb18d552c5c412f`|
|产品提交|[6d133e2822490decfa6683c59e8288187ea2ae15](https://github.com/KITAOCORPORAL/pixel-tart-source-private/commit/6d133e2822490decfa6683c59e8288187ea2ae15)，已从远端回读核对。其后的验收文档提交不改变产品版本|
|代码范围|[28 个涉及产品或测试的提交](evidence/source-commits.tsv)，[40 个产品文件及 36 个测试文件](evidence/changes.tsv)，相对 RC5 新增 2247 行、删除 177 行|
|运行环境|Windows 10.0.26300 x64，i7-14700KF，约 64 GiB 内存，RTX 5060 Ti 16 GB，PowerShell 7.7，.NET SDK 10.0.401|
|解决方案|**PASS**。[Release](evidence/solution-build.json) 12.67 秒，0 错误，486 警告，RC5 为 530。437 条为 MSTEST0037。日志末尾汇总重复不再计数。构建使用 `NuGetAudit=false`，本次未做依赖安全审计|
|自包含发布|**PASS**。桌面 8.608 秒、6 行警告，服务 2.666 秒、0 行警告。两个入口的版本都是 `2.3.0+6d133e2822490decfa6683c59e8288187ea2ae15`。未制作安装器或进行发行签名|
|本机 ZIP|`release07/GuangJing-RC6-6d133e28-win-x64.zip`，161237736 字节。解压 853 文件、394282177 字节。对照 [清单](evidence/package.json) 再读包内与解压件，逐项核对路径、长度、SHA-256，无缺漏、重复或额外文件|
|启动验收|**PASS**。[实际快捷方式](evidence/workbench-entry.json)在非输入桌面显示普通工作台，正常关窗约 2.30 秒，退出码 0。启动前后独立库 6 张业务表均为空，完整性及外键检查通过，启动器没有启动服务或安装测试钩子。RC4 与 RC5 入口摘要未变|

包 SHA-256 为 `70165b00667d832c35083a298502ca9f4080ae4389bf20f7a3b681261a0c7046`。清单自身 SHA-256 为 `9d8a5f12b9ef2f0fbda28b5ae076a6fa25c15ca26bf4224455357d279dd112eb`。旧候选保留[第一](evidence/package01.json)、[第二](evidence/package02.json)、[第三](evidence/package03.json)、[第四](evidence/package04.json)、[第五](evidence/package05.json)和[第六](evidence/package06.json)的独立清单。各报告明确区分不同轮次。

ZIP 包含自带 .NET 运行时的 `GuangJing-x64/KitaoPhotoSelector.exe` 和 `service/PixelTart.SelectionApi.Server.exe`。本机快捷方式另用既有 Python 启动器指定隔离目录，依赖本机 pythonw 和保留的 `release07/unpacked`，不要移动这份解压目录。直接运行另解压的 EXE 不会自动使用本机快捷方式指定的隔离配置。截图、授权原图、数据库、服务凭据及候选包均留在本机，Git 只交付产品、测试及脱敏记录。

## 全仓与显示验收

**FAIL，仍有 96 项失败**。[全仓逐项对照](07_TEST_RESULTS.md)含 6 个工程。4134 项中 3947 通过、96 失败、91 未运行。RC5 的 4081 项没有缺项，原失败 118 项中 23 项恢复，原通过中有 1 项新失败，清理临时图片时报告文件占用。[单独运行三次均通过](evidence/tests/recheck-seventh.json)，仍按全仓失败计。新增 53 项全部通过。失败集中在 Core 16 项、WPF 80 项，其中 56 项涉及宿主隔离、权限或输入输出前提，不能计为已通过。另有行为或像素断言、Scene 空引用和文件占用等实际风险。[全量数据](evidence/tests/final07/summary.json)

**PASS，限定逻辑 DPI**。[91 项 DPI 全通过](DPI.md)，主清单 106 张图和另测 175% 的 8 个状态覆盖 100%、125%、150%、175%、200%。保留 17 张启发式重叠提示。实拍专业画面右侧窄栏仍有文字显示不完整的情况。物理跨屏拖动未验证。

## 实际浏览与调色

**PASS，限定原方向键场景**。[快速选片](02_PREVIEW_AND_CACHE.md)沿用两张已解码的 Sony RAW 副本，按键实际间隔中位 125.76 ms。RC5 的 16/32 次变化提升至第七包的 32/32 次正确绘图。首次和最慢均为 81.21 ms，P50 / P95 为 58.12 / 72.40 ms。[逐键记录](STAGES.md)保留全部时间，终点为 WPF 保留绘图。没有在 32 张从未打开过的 RAW 上验证这一速度，也没有测屏幕扫描。按方向仅预取一张已有母片，没有以相机 JPEG 代替调色结果。

**PARTIAL**。[调色实测](03_DARKROOM_PERFORMANCE.md)中，相对冷暖滑杆的响应最快，曝光起步有等待，高光与阴影拖动不连续。表内每格为 P50 / P95，单位毫秒。每项只有 3 或 6 次，按原方法 P95 取本组最大值。

|项目|拖动到首次变化|松手到最终预览|拖动期间观测|
|---|---:|---:|---|
|RC5 曝光，6 次|85.67 / 183.62|279.13 / 299.79|原标准对照|
|第七包曝光，6 次|181.28 / 216.53|337.71 / 560.08|每次观察到 4 至 8 次探针变化|
|第七包冷暖，3 次|69.46 / 115.88|162.48 / 167.96|每次 9 至 11 次变化|
|第七包高光，3 次|182.11 / 393.04|591.05 / 686.18|每次仅 1 次变化|
|第七包阴影，3 次|203.92 / 395.47|612.80 / 617.08|每次 2 至 3 次变化|

冷暖滑杆调整显示色彩，未测试 RAW 传感器白平衡或绝对色温。15 次手势的最终值和目标照片正确，保存重开核对通过。相邻像素探针变化不等同完整帧率，未获得过期帧丢弃总数。第五包的曲线原生拖动未能稳定到达目标，尚未确定原因。未完成 HSL、蒙版连续笔刷、快速预设及所有复杂变体的整套交互验收。

[独占资源](evidence/interaction/release07/measurements.json)中，方向键进程峰值私有内存 987.48 MiB、工作集 1006.05 MiB、累计 CPU 28.55 秒。曝光进程两套采样取较高值，私有 1526.11 MiB、工作集 1410.00 MiB、累计 CPU 38.92 秒。CPU 统计含启动、准备、等待与退出。五组整卡最高 67% 和 2896 MiB 分别来自冷暖与曝光组，无法归为单进程占用。以上回放未触及 2 GiB 保护。

## 主要结果与限制

- **PASS，限定新归片任务**。[异常恢复](01_RECOVERY.md)八个隔离退出场景通过，包括正式文件已发布但未记账及恢复中再次退出。核对任务、文件身份、令牌、长度及内容后才能补写。归属不明保留冲突，RC5 旧现场仍需人工核对。为避免误删和误接管，30 × 8 MiB 的复制中位耗时从 1.45 秒升到 2.37 秒。未做硬断电、实体盘写满或 exFAT 实机验收。
- **PARTIAL**。[图库和批处理](05_LARGE_LIBRARY.md)第五包从 100 条就触发 2 GiB 保护，修复后四档均可往返滚动到尾再返回。使用 100 种内容扩展至 5000 条。独占时从第六到第七包，5000 条首页布局从 10.26 秒降到 0.88 秒，缩略图仍另等约 3.87 秒，大步滚动 P95 从 121 升至 166 ms。后台补尺寸没有解决格式识别问题，单独复查时 2500 条缺尺寸记录仍为 0 条更新。另用 RC5 同口径的 5000 条小 JPEG 对照，完整重扫中位从 762 降至 486 ms，单项目加索引重开从 28.72 变为 29.46 ms，首次扫描和部分滚动仍慢。12 份成片、8 份代理与 RC5 文件、像素一致。未证实 A7M4、A7S3、5000 个独立 RAW 或完整工作日负载。[内存预算](RESOURCES.md)尚未涵盖全部原生及显存资源。
- **PASS，限定两个实拍样本和本机服务**。[同一项目收片到历史](06_WORKFLOW.md)及[客户冻结版](BOUNDARY.md)重导出验证通过，后改摄影师主版未改变客户版。没有连接客户手机、拍摄相机或拔插外置盘。联机 RAW 无配对 JPG 仍有占位。
- **PARTIAL**。[30 项节点和调色工具审计](NODES.md)记录简易图层、专业二维画布、真实分支混合、缓存局部失效、自动排列与撤销。真实 RAW 的测试图改末端复用前 4 项，重开导出 TIFF16 完全相同。专业组保留复杂图。任意复合节点、多选批改、分离通道、独立限定器、Color Warper 及宽域 Graph2 尚未完成。没有换用未经本仓双参考验证的色轮、曲线、肤色或相机色彩算法。
- **PARTIAL**。[RTX 5060 Ti](04_GPU_BACKEND.md)在指定冻结 sRGB 仿色会话内有效。1600 像素 CPU 到位图约 298 ms，Auto 约 115 ms。上传与读回已计，屏幕显示未计，GPU 不可用可回退 CPU。GTX 1650、全管线 GPU 与真实相机色准仍未验收。

## 本机交付文件

- 在桌面双击「光镜 RC6 工作台」。RC4、RC5 的原快捷方式和数据保持不变。
- 交付目录 `delivery` 内单独保留 8 张实拍界面图，按收片、核验、暗室、简易版、专业版、归片、历史、图库编号。截图包为 `RC6-screenshots-6d133e28.zip`，含授权照片，只供本机核对。
- 报告压缩包 `RC6-reports-<报告提交短号>.zip` 包含本目录文档和脱敏证据。包外源码、历史文档链接和验收依赖需在同一仓库检出中访问。`SHA256SUMS.txt` 的相对路径从 `delivery` 目录起算，包含候选包、报告、截图归档和 8 张原截图。

## 复验与回滚

在产品提交的干净独立检出上，使用全新输出目录。普通 Release 测试与 UiReview 图像生成分别见 [全仓验收](07_TEST_RESULTS.md) 和 [DPI](DPI.md)。原生 WPF 回放均使用非输入桌面。测试所需原图和输出目录依照各分项文档准备，未授权的外部照片不纳入回归。

```powershell
$sha = '6d133e2822490decfa6683c59e8288187ea2ae15'
if ((git rev-parse HEAD).Trim() -ne $sha) { throw 'Use an isolated checkout of the product commit.' }
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('RC6-' + [guid]::NewGuid().ToString('N'))
$solution = Join-Path $scratch 'build'
$release = Join-Path $scratch 'release'
$tests = Join-Path $scratch 'tests'
dotnet build RAWSelectionAssistant.sln -c Release --artifacts-path $solution -p:NuGetAudit=false --nologo
if ($LASTEXITCODE) { throw 'Build failed' }
& docs/architecture/rc5/evidence/publish.ps1 -Root $release -SourceCommit $sha
python -B docs/architecture/rc6/evidence/package.py $release "$release/package.json"
if ($LASTEXITCODE) { throw 'Package failed' }
# 全仓前应按 DPI 报告准备同源验收图像。
& docs/architecture/rc6/evidence/run-release.ps1 -Root $tests -SourceCommit $sha -Stage All -SkipSupplements
```

上述脚本已包含在产品提交 `6d133e28` 中。发布和全仓脚本会核对实际 HEAD，直接在后续文档提交上运行会被拒绝。DPI 依赖当前检出下由同版本 UiReview 生成的 `artifacts/current-run-visual/current-run-visual-evidence.json` 及图像，普通构建不会生成。全量是否通过须看六工程各自回执，脚本会继续收集失败后的工程。重新打包可能因时间戳而改变 ZIP 摘要，应核对该次清单。

回退时先正常关闭 RC6，保留其数据和本地交付文件。可以直接双击原 RC5 工作台并使用原版本的数据副本。回到先前 RC6 第五包时可恢复 `release07/entry-backup` 内的快捷方式与 `profile.json`，不覆盖运行库或唯一项目。更新桌面前另备份了独立空库。RC5 不识别新发布凭据，勿让旧版撤销唯一 RC6 工程。没有合并主分支、改写 RC4/RC5 入口或改写 Eagle 主库。
