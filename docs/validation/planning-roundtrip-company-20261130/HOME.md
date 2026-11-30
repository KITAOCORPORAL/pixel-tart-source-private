# 光镜策划协作：家庭接续

分支 `feature/planning-workbench-layout-20261130`；公司修复候选功能源码 `8ea5218fb908e81d36f0b8424cc726f1d3f8d80a`。[首发现场进度](FIRST_PUBLISH.md)。在 Windows x64、PowerShell 7.5+、Git、.NET SDK `10.0.302` 与 WebView2 Runtime 环境下操作。

## 取代码并启动隔离候选

在有访问权限的仓库根运行：

```powershell
git fetch origin feature/planning-workbench-layout-20261130
```

已有该分支工作树：进入后执行 `git status --short --branch`；确认干净后 `git merge --ff-only origin/feature/planning-workbench-layout-20261130`。没有该分支的工作树：从仓库根执行以下命令，目标目录须不存在。若本地分支已存在，改用 `git worktree add ../planning-workbench-home feature/planning-workbench-layout-20261130`。剩下的命令在该工作树根执行。

```powershell
git worktree add --track -b feature/planning-workbench-layout-20261130 ../planning-workbench-home origin/feature/planning-workbench-layout-20261130
Set-Location ../planning-workbench-home
```

```powershell
git rev-parse HEAD
$dotnet = 'dotnet.exe' # 多 SDK 时替换为 10.0.302 的完整路径
$delivery = Join-Path (Split-Path -Parent (Get-Location).Path) ('PlanningShareHome-' + (Get-Date -Format yyyyMMdd-HHmmss))
& ./tools/PlanningShareFixture/Build-ShareHome.ps1 -Delivery $delivery -Dotnet $dotnet
```

构建脚本拒绝覆盖已有交付目录；在 `build-receipt.json` 写入源码 SHA 与产物摘要。首次启动前，用 `Get-NetIPConfiguration` 查有家庭网关的 IPv4，用 `Get-NetTCPConnection -State Listen -LocalPort <端口>` 核对专用端口未用。下面两项是家庭机示例值：

```powershell
$lan = '192.168.1.23'
$port = 45861
$launcher = Join-Path $delivery 'Start-ShareCandidate.ps1'
& $launcher -Delivery $delivery -Lan $lan -Port $port -HostOnly
if (-not $?) { throw '协作服务未启动；先查看启动错误。' }
& (Join-Path $delivery 'Fixture/ShareFixture.exe') $delivery (Join-Path $delivery 'ApprovedSamples')
if ($LASTEXITCODE -ne 0) { throw '样例生成失败；保留目录检查。' }
& $launcher -Delivery $delivery
```

`-HostOnly` 在交付目录初始化本机配置、证书与服务。夹具只对空数据根运行，生成两份同名不同身份的《秋冬服装型录》。主样例副标题「首轮样例｜北窗衣领」，有局部格式简报、三行通告、[三张 CC0 参考图](../../../tools/PlanningShareFixture/ApprovedSamples/LICENSE.md)及第三镜衣领；从本机 `_private/fixture.json` 取 `control: false` 的新 ProjectId，用前八位核对桌面列表。重开只双击交付目录内的 `Start-PlanningShare.cmd`，无需重复生成样例。公司盘符、地址、端口和证书都由家庭这次启动重新生成；`_private`、邀请、迁移码和私钥不要提交。

## 家里第一项

从普通 EXE 的 **策划中心 → 秋冬服装型录（核对主样例短编号）→ 镜头清单**，修改第三镜的拍摄要求，`Ctrl+S` 后确认保存，再点 **共享到团队**。核对线上同一项目、首发改动和三图，标题栏应变为 **继续团队协作**。负责人可用内置工作台；成员由 **项目成员 → 独立署名 → 生成邀请 → 复制成员链接** 加入。普通浏览器必须按设备规则正常信任候选证书，或由有权限的人配置受信任证书，再继续双端协作。网页保存留在团队房间，原生文件还未实现回写。
