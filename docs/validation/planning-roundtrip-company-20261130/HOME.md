# 光镜策划协作：家庭接续

分支 `feature/planning-workbench-layout-20261130`；列表重开修复源码 `210cda1afd6475102338bbb88c66c0355761f13a`。公司用 SDK `10.0.302` 干净构建，五项产物摘要一致。[本版普通 EXE 首发与重开](LISTFIX_FIRST_PUBLISH.md)已通过：隔离样例 `#cceacedf` 创建唯一房间，重开原项目后一步返回同一房间，三张受管参考图均核对。前一候选 `8ea5218f` 的 `#c82822db` 保留；[同机成员验收](MEMBER_ACCEPTANCE.md)的通告、圈选、回复和重开结果属于前一候选。实体 B 和真实中文输入法选字仍待实测。同一源码另在新隔离样例完成了[服化道与道具的同机成员保存和负责人重开](PROPS_COLLAB_20261201.md)，以及[人员到场与备注的同机协作](CREW_COLLAB_20261201.md)；家庭机不用复验这两条同机链。本版没有网页内容回写桌面原生文件。家庭机需有 Windows x64、PowerShell 7.5+、Git、.NET SDK `10.0.302` 和 WebView2 Runtime。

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

从家里新候选的普通 EXE 进入 **策划中心 → 秋冬服装型录（核对主样例短编号）→ 共享到团队**，在本地建一间供成员实测的房间即可。公司已用 `210cda1a` 从列表直接打开主样例、完成首发并重开；无需重查列表，也不用先点同名对照。核对家庭房间的 ProjectId、PublicationId、第三镜衣领关联、三图和 **继续团队协作**。

第一项新增验收可以在家庭负责人机单独做：从原项目 **继续团队协作 → 目录 → 文字**，在以「现场注意翻折处的侧逆光。」结尾的 **编辑段落** 中，用实体键盘输入拼音 `yiling bupai`，选出「衣领补拍」。点「保存修改」，退出光镜再从原项目进入同一房间，核对四字一次、没有残留拼音且「衣领织纹」仍为绿色粗斜体，记录正文页和房间版本。见[最新现场回执](LISTFIX_IME_FOLLOWUP.md)。

有获准的 B 机时，先让该机的正常浏览器通过证书验证。家庭机新建的证书与公司不同；每台设备按自己的规则配置。随后从 **项目成员 → 受邀成员署名 → 生成成员邀请 → 复制成员链接** 私下发给测试成员。B 核对三图，分别改正文通告和独立时间表的衣领时间，圈选衣领；负责人从原项目重开、回复、换序后双方重新进入。独立成员客户端与物理双机分别记录。网页保存留在团队房间，原生文件还未实现回写。
