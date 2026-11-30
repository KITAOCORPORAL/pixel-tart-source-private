# 光镜策划协作：家庭接续

从有权限的 Git 仓库根目录，在 PowerShell 7.5 或更新版本执行：

```powershell
git fetch origin feature/planning-workbench-layout-20261130
```

进入本机已有的该分支工作树，先用 `git status --short --branch` 确认未提交改动，再用 `git log -1 --oneline` 和 `git rev-parse HEAD` 核对刚拉取的交接；不要覆盖已有工作。若没有该分支工作树，可在确认目标目录不存在后执行：

```powershell
git worktree add --track -b feature/planning-workbench-layout-20261130 ../planning-workbench-home origin/feature/planning-workbench-layout-20261130
Set-Location ../planning-workbench-home
```

本轮修复候选源码为 `8ea5218fb908e81d36f0b8424cc726f1d3f8d80a`，工作台布局基点 `115ff398e8c2e0cbde1b1a781a77b2383fd03071`，桌面发布功能基点 `4900732c8ea643401bfaea41f5477142cd7bd874`。本轮关闭了素材迟到写错页、已存画布转为固定快照却不提示、概览与列表输入法组合期间被远端刷新打断三个缺口。干净构建和普通 EXE 启动已验；系统 TLS 阻止了新的普通浏览器连入，不能把隔离存储或 HTTPS 协议测试算作设备端重开。详细进度见[本轮报告](REPORT.md)，既有 [桌面分享](../planning-share-to-team-20261127/REPORT.md) 和 [布局报告](../planning-workbench-layout-20261130/REPORT.md) 保留各自范围。

## 构建独立候选

需要 Windows x64、Git、PowerShell 7.5 或更新版本、.NET SDK `10.0.302`、Microsoft Edge WebView2 Runtime，以及用于网页验证的普通浏览器。以下命令在干净的仓库工作树根目录执行；SDK 多版本时将 `$dotnet` 替换为 `10.0.302` 的 `dotnet.exe` 完整路径。交付目录必须是仓库外、尚不存在的新目录，且其父目录已存在。

```powershell
$dotnet = 'dotnet.exe'
& $dotnet --version
if ($LASTEXITCODE -ne 0) { throw '未找到可用的 .NET SDK。' }
$delivery = Join-Path (Split-Path -Parent (Get-Location).Path) ('PlanningShareHome-' + (Get-Date -Format yyyyMMdd-HHmmss))
& ./tools/PlanningShareFixture/Build-ShareHome.ps1 -Delivery $delivery -Dotnet $dotnet
```

构建脚本检查工作树状态和 SDK 版本，编译独立服务、普通桌面 EXE 和样例生成器，复制启动器及授权样片，并在 `build-receipt.json` 写入源码 SHA 与产物摘要。它默认拒绝脏工作树；`-AllowDirty` 仅供明确标记为 `UNFROZEN_WORKTREE` 的开发诊断，不能冒充冻结构建。构建失败时保留失败目录供检查，修好后选新目录。

## 生成本机配置和测试策划

在受信任的家庭局域网，用 `Get-NetIPConfiguration` 找有家庭网关的网卡，核对该网卡的 IPv4；使用 `Get-NetTCPConnection -State Listen -LocalPort <端口>` 检查自己选定的专用端口。把下列示例值替换为本机地址和空闲端口。启动器不会停止占用端口的其他程序。

```powershell
$lan = '192.168.1.23' # 示例：替换为家庭电脑真实局域网 IPv4
$port = 45861         # 示例：替换为核实空闲的专用端口
$launcher = Join-Path $delivery 'Start-ShareCandidate.ps1'
& $launcher -Delivery $delivery -Lan $lan -Port $port -HostOnly
& (Join-Path $delivery 'Fixture/ShareFixture.exe') $delivery (Join-Path $delivery 'ApprovedSamples')
if ($LASTEXITCODE -ne 0) { throw '样例生成失败；保留目录检查，不打开桌面。' }
& $launcher -Delivery $delivery
```

第一次 `-HostOnly` 生成该候选自己的地址绑定、目的地身份、公开证书与私钥；随后样例生成器在空的隔离数据根生成两份同名但身份不同的「秋冬服装型录」。主样例副标题是「首轮样例｜北窗衣领」，含局部格式简报、三行通告表、三张 CC0 项目图片、六镜、第三镜的衣领参考和情绪板固定快照。样例写入后由生成器重读项目、三张图片引用及第三镜关联。许可与来源见 [样片许可](../../../tools/PlanningShareFixture/ApprovedSamples/LICENSE.md)。

这个测试不使用公司项目数据库或客户素材。生成器拒绝覆盖已存在的候选数据根；再次打开已有项目只用交付目录中的 `Start-PlanningShare.cmd`，不要再次执行样例生成器。启动器提供隔离数据根与共享配置，不要绕过它直接双击内部 EXE。换地址或端口时新建独立候选，保留旧目录及其项目绑定；确有需要重启服务时，启动器的 `-HostOnly -RestartHost` 会先核对该候选的进程身份。

## 家里第一项操作

A 在普通桌面进入 **策划中心 → 秋冬服装型录（主样例）**，修改并保存简报、列表或分镜，首次点 **共享到团队**。发布时检查缺图或保真提示；成功后在同一位置变为 **继续团队协作**。负责人从桌面进入自己的团队项目，普通成员没有负责人权限。优先补普通 EXE 与受信任系统浏览器的实际界面链，不用重复做已通过的存储模拟。

用第二台同网设备作为 B：A 在负责人工作台 **项目成员** 填写 B 的独立署名，生成邀请并仅向 B 交付成员链接。B 确认看到三张图片、简报、表格及第三镜衣领，修改文字并从现场参考框选衣领留言。A 通过原桌面项目打开团队版本，确认 B 的署名、内容和位置并回复；双方关闭重开后再次核对。记录真实设备、浏览器、项目身份、页面版本、素材身份和批注锚点；仅单机双客户端时明确标注，不能算物理双机通过。

首次发布是桌面策划的受管线上副本；已绑定后通过桌面的 **继续团队协作** 查看线上最新内容。线上修改自动写回桌面原生编辑器不属于现有阶段的已验能力；以本轮最终报告的实际测试为准，不把团队网页的保存称为桌面原生内容回写。同名对照项目保留不同身份，检查其不会进入主样例房间。

## 网络、证书和故障定位

公开证书位于新交付目录，证书摘要记录在本机启动回执。B 使用前按设备规定核对证书身份及有效期，并让普通浏览器在正常证书验证下访问；若系统不信任该候选证书，记录具体错误，并由有权限的人按该设备规则建立信任或采用受信任的证书方案。指纹钉扎、跳过证书错误和自动化浏览器忽略证书均不能证明普通浏览器受信任。不要通过公网转发来代替家庭局域网验收。

首次只需在负责人电脑确认当前网卡地址、监听端口、证书与系统时间；第二台再检查同网连接、访客隔离及必要的入站规则。地址、端口、证书与防火墙均是本机配置，不能照搬公司值。服务暂不可用时保留原项目绑定，恢复后重试；不要因重试新建另一项目。

`_private`、项目数据库、邀请与迁移码、控制密钥、证书私钥和原始回执只留在本机。诊断优先查看隔离目录中的 `build-receipt.json`、`_private` 服务日志和桌面回执，公开交接只带必要的脱敏结果；不要将凭据或客户素材提交到 Git。

只需复查本轮两项存储／预检与两项浏览器逻辑回归时，在干净仓库根运行下列命令。隔离变量只影响本次 PowerShell 子进程；普通桌面应始终用交付启动器：

```powershell
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('PlanningRoundTrip-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot | Out-Null
$oldIsolation = $env:PIXEL_TART_ISOLATED_RUNTIME
$oldTestRoot = $env:PIXEL_TART_ISOLATED_RUNTIME_ROOT
try {
    $env:PIXEL_TART_ISOLATED_RUNTIME = '1'
    $env:PIXEL_TART_ISOLATED_RUNTIME_ROOT = $testRoot
    & $dotnet test ./tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj -c Release -p:PlanningReviewPilot=true --filter 'FullyQualifiedName~PlanningTeamShareRoundTripWpfTests|FullyQualifiedName~PlanningTeamSharePreflightWpfTests'
    if ($LASTEXITCODE -ne 0) { throw '策划隔离回归未通过。' }
} finally {
    $env:PIXEL_TART_ISOLATED_RUNTIME = $oldIsolation
    $env:PIXEL_TART_ISOLATED_RUNTIME_ROOT = $oldTestRoot
}
node --test tools/PlanningReview/test_asset_insertion.cjs tools/PlanningReview/test_composition_guard.cjs
```
