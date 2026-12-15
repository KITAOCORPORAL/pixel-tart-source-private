# 光镜 RC7 公司机第一阶段交付

**状态为可运行评审候选，回归部分通过。** 2026-12-15 在公司 Windows x64 台式机完成自包含发布、真实 Sony 工作流、专业节点页面回放、交互和 GPU 复测。主线与旧入口保留，候选使用独立工作分支 color/guangjing-rc7-company。

## 从哪里开始

1. 公司机桌面打开「光镜 RC7 色彩工作台」。启动器进入独立的 RC7 工作区，保留其已有状态。未把回放项目或客户会话设成启动项目，未自动启动协作服务。
2. 用隔离副本进入暗室，在「文件与编辑操作 → 新建线性变体 · PV8…」选择工作域，再点「从原片新建 PV8 线性变体」。原版与客户确认记录保留。简易模式直接调整右侧参数，专业模式在照片下方、胶片条上方编辑节点。复杂路由切回简易后保留 38 DIP 锁定组。
3. 本机发行目录的 review/index.html 可离线查看 B 的调色前后、浏览器卡片、专业与简易模式、原像素局部和客户导出。查看页内的 TIFF 和 JPEG 链接相对于隔离运行根目录。它不在分发压缩包或 Git 中。公司照片及衍生文件请保留在本机。

## 身份与构建

| 交付项 | 可核对值 |
|---|---|
| RC6 报告基线 | 4ed2a1eee263026bd9b0167f7ed76dd2997fc707 |
| RC6 产品源码 | 6d133e2822490decfa6683c59e8288187ea2ae15 |
| RC7 产品源码 | 9dd1d00a40b2ee4a6f9215174c320ad06b995873 |
| 主程序与服务 ProductVersion | 2.3.0+9dd1d00a40b2ee4a6f9215174c320ad06b995873 |
| 本机压缩包 | GuangJing-RC7-9dd1d00a-win-x64.zip，161,085,030 字节 |
| ZIP SHA-256 | bcd13b13b808515eb5194c82f70ad3f9d43e7b507621a4e05ae672faab517af9 |
| 解压 | 853 个文件，共 393,915,086 字节，实际 ZIP 成员和解压目录逐个与发布清单核对，无缺失、多余或内容差异 |
| 普通入口 | GuangJing-x64/KitaoPhotoSelector.exe，SHA-256 为 4eb2ce18f0c62a0b9c00a4b598dfcf7960a84b4cce5c1a466f2e229e3e9ce024 |
| 配套服务 | service/PixelTart.SelectionApi.Server.exe，SHA-256 为 a1b76f1d5add88f23e06862b4f869c1307fa16c9159277e4da3b26c2e3cae1b5 |

源树与验证工具分开。产品和 tests 以 9dd1d00a 冻结，之后的提交包含回放工具、验收结果与文档，分支 HEAD 不能用作已签收产品的版本号。干净源码在 .NET SDK 10.0.302 下执行完整解决方案 Release 构建，29.24 s，0 错误、489 个警告。两个 win-x64 自包含发布分别用时 15.370 s、8.696 s。主程序日志 6 行警告，涉及未读参数、未用事件及未赋值字段，服务 0 行。包内含分别运行的 .NET 运行时及前端资源。本次没有生成安装器。[发布摘要](evidence/release/package.json) · [逐文件校验](evidence/release/file-check.json)

### 本机入口与数据隔离

原 RC7 快捷方式指向中间版 180a6c13。更新之前核对旧配置、摘要和运行状态，备份快捷方式及 profile，再指向本次解压目录并更新图标。本机启动器使用已有 pythonw.exe 和独立工作区配置。压缩包内的普通 EXE 可直接启动，不依赖这个桌面启动器。实际通过 .lnk 打开并看到工作台，正常关窗耗时 2492.565 ms，退出码 0，未加载回归启动钩子，未启动配套服务。另六个旧入口的 SHA-256 与原清单一致。原公司工作区、正式客户数据及独立协作服务未作为本轮运行根。

[快捷方式实开回执](evidence/release/entry-smoke.json)对应本机真实入口。用于更新的 [PowerShell 脚本](evidence/release/update-workbench.ps1)会写入 RC7 启动配置和桌面快捷方式，要求已验证的上个工作台、旧回执及完整仓库工具目录。新机器直接解压运行 EXE 即可。请保留公司机当前使用的解压目录，移动它会使入口失效。

## 实验结果与限制

| 领域 | 已验证 | 尚未通过或未测 |
|---|---|---|
| [引擎审计](01_ENGINE_AUDIT.md)与[宽域](02_WIDE_GAMUT_PIPELINE.md) | 独立 PV8、float32 线性 sRGB D65、ProPhoto D50、ACEScg AP1 D60、Bradford，保留旧处理版本。独立参考比较共 24,609 个 RGB、54 项数值检查，色相角最大偏差 0.000711°，其余最大 4.77×10⁻⁷。 | 数学对照不代表相机绝对色准。旧曲线、HSL、肤色和胶片未全部迁移到 PV8。 |
| [Sony 与客户交付](03_SONY_RAW.md) | A7 IV Bayer 横竖片完成评级、PV8 亮版、浏览器确认、暗主版、重开及 TIFF16/JPEG。三份客户 TIFF 与确认版一致。特殊 Sony 竖幅 3080×4624 原态与独立解码全等。旧库 2,500 条缺尺寸记录全部补齐。 | 50 种内容各 50 个文件名。特殊编码走独立解码链。客户页使用桌面 Chrome，联机回放使用真实监看目录中的独立文件，手机与实体相机未验。 |
| [C1](04_C1_BENCHMARK.md)与[肤色](05_SKIN_TONE.md) | 已清点安装、输入配置和基础曲线，明确同片对照条件。实片测到过强明度均匀化会压缩局部纹理。 | 未取得可信同片 C1 TIFF、完整配方与实体色卡，无法给出外观或色卡 ΔE00。肤色目标绑定及独立可调保护仍需开发。 |
| [专业节点](06_PROFESSIONAL_NODES.md) | 同源 Release WPF 测试窗口中的真实产品页完成建图、重接线、两种模式、撤销重做与重开。发布组件重绘的中心 512×512 细节逐字节核对。 | 未逐项覆盖每一种工具组合和实体鼠标拖线。 |
| [交互](07_INTERACTION_PERFORMANCE.md) | 普通包首变中位曝光 70.76、高光 74.17、阴影 124.15、冷暖 162.41 ms。逐键确认 32/32，保存及延后画面通过。 | 未达 50 ms 或稳定 30 fps。连续快按 32 次观察到 28 次绘图。 |
| [GTX 1650](08_GTX1650.md) | Match V4 的 sRGB 模式完成三个预览尺寸、全幅、回退和取消。TIFF16 逐通道最大差 1 码。 | 线性 PV8 使用 CPU，未验证驱动重置或硬件显存耗尽。 |
| [回归](09_TEST_RESULTS.md) | 六工程 4,171 项中通过 3,979，失败 91，未执行 101。另跑授权照片与交互专项 16/16。 | 家用基线仍有 90 项失败，新增 1 项复杂蒙版首帧超时，独立 6 次通过。逻辑截图中 148 条重叠标记待复核。 |

## 从干净检出复建

在独立产品检出中启动 PowerShell，当前进程 PATH 优先指向 .NET 10 SDK。将 $Evidence 设置为交付工作分支的 docs/architecture/rc7-company/evidence 目录，$ReleaseRoot 为本机新的空路径。发布脚本要求该路径尚未创建。使用独立的 Python 3.13 运行打包和检查脚本。构建物的实际哈希以每次清单为准。

~~~powershell
$SourceCommit = '9dd1d00a40b2ee4a6f9215174c320ad06b995873'
if ((git rev-parse HEAD).Trim() -ne $SourceCommit) { throw 'Wrong product source' }
dotnet build RAWSelectionAssistant.sln -c Release --artifacts-path $SolutionArtifacts -p:NuGetAudit=false -m:3 --nologo
if ($LASTEXITCODE) { throw 'Solution build failed' }
& ./docs/architecture/rc5/evidence/publish.ps1 -Root $ReleaseRoot -SourceCommit $SourceCommit
python -B "$Evidence/release/package7.py" $ReleaseRoot "$ReleaseRoot/package.json"
if ($LASTEXITCODE) { throw 'Packaging failed' }
python -B "$Evidence/release/verify-package.py" $ReleaseRoot "$ReleaseRoot/file-check.json"
if ($LASTEXITCODE) { throw 'File verification failed' }
~~~

$SolutionArtifacts 为另一个新的构建输出目录。普通发行包和服务分别输出。视觉检查用的 UiReview 和测试宿主不进入该包。复建脚本依次为 [发布](../rc5/evidence/publish.ps1)、[打包](evidence/release/package7.py)、[独立重读](evidence/release/verify-package.py)。本机保留发布日志、完整文件清单、原始 TRX 和私有工作文件，Git 保存源码、回放程序和脱敏摘要。
