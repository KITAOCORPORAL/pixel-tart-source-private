# 光镜策划协作：家庭接续

分支 `feature/planning-workbench-layout-20261130`；列表重开修复源码 `210cda1afd6475102338bbb88c66c0355761f13a`。公司用 SDK `10.0.302` 干净构建，五项产物摘要一致，已用普通 EXE 验证返回列表后可直接重开同一个项目。`8ea5218f` 普通 EXE 的独立公司首发房间已通过[同机成员验收](MEMBER_ACCEPTANCE.md)：成员正常 Chrome 加入、改通告、圈衣领；负责人重开原项目后看到、回复和换序；成员重新打开标签确认。原生文件未被网页写回，实体 B 和真实中文输入法选字仍待实测。公司临时证书信任已撤销。在 Windows x64、PowerShell 7.5+、Git、.NET SDK `10.0.302` 与 WebView2 Runtime 环境下操作。

## 取代码并启动隔离候选

在有访问权限的仓库根运行：

```powershell
git fetch origin feature/planning-workbench-layout-20261130
```

已有该分支工作树：进入后执行 `git status --short --branch`；确认干净后 `git merge --ff-only origin/feature/planning-workbench-layout-20261130`。没有该分支的工作树：从仓库根执行以下命令，目标目录须不存在。若本地分支已存在，改用 `git worktree add ../planning-workbench-home feature/planning-workbench-layout-20261130`。Windows 遇到仓库深路径限制时可仅对本次命令加 `git -c core.longpaths=true worktree add ...`，无需更改全局设置。剩下的命令在该工作树根执行。

```powershell
git worktree add --track -b feature/planning-workbench-layout-20261130 ../planning-workbench-home origin/feature/planning-workbench-layout-20261130
Set-Location ../planning-workbench-home
```

```powershell
git rev-parse HEAD
git merge-base --is-ancestor 210cda1afd6475102338bbb88c66c0355761f13a HEAD
if ($LASTEXITCODE -ne 0) { throw '当前分支未包含列表重开修复；先核对已推送交接。' }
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

从干净新候选的普通 EXE 进入 **策划中心 → 秋冬服装型录（核对主样例短编号）→ 镜头清单**，改第三镜并保存；正常退出重开确认后，点 **共享到团队**。公司已经用 `210cda1a` 验过返回列表、直接点同一行打开；无需先点同名对照。用家里的新房间核对绑定、第三镜新句、三图和 **继续团队协作**。

负责人可用内置工作台；成员由 **项目成员 → 受邀成员署名 → 生成成员邀请 → 复制成员链接** 加入。普通浏览器按设备规则使用受信任的候选证书；家庭机新建的证书与公司不同。第一项新增验收是用获准第二台电脑和实体键盘，在简报正文使用 Windows 中文输入法拼音选字、保存，再关闭重开确认文字和原有局部格式；同时确认也能读三图、看到通告和衣领锚点。若只有一台机器，独立成员客户端与物理双机分别记录。网页保存留在团队房间，原生文件还未实现回写。
