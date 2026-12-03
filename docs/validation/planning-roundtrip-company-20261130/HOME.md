# 光镜策划协作：家庭接续

**实体笔记本接续：** 公司 A 原交付目录中的「公司策划成员入口 / 打开团队策划.html」与同目录交接 ZIP 已就绪。[IT 所需公开指纹、实测断点和复测顺序](PLANNING_LAN_ENTRY_HANDOFF_20261203.md)。本地打开交接页不等于已加入；使用获准公司 Wi-Fi 笔记本和普通浏览器完成证书验证后，再由负责人生成本人邀请。家里只审画面仍用下面的离线稿。

**最新接手（2026-12-03，房间 r7）：** 在家审稿先 fetch，再打开[桌面／笔记本并排稿](LAN_DESKTOP_LAPTOP_REVIEW_20261203.html)，保留同目录 `media/`。从「衣领近景通告」试打开第 06 镜、点图、保存、返回；要审窄窗长表，用「目录 → 场地 → 北窗摄影棚」。[本轮回执与实图](LAN_COLLAB_PILOT_20261203.md)。回到公司有获准笔记本时，第一步在公司 Wi-Fi 的普通浏览器打开原房间的策划成员入口，先核证书，再读同一条衣领讨论。公司单机已验双方重开，不用再建房或重发现场许可。

**同日早先的通告审稿：** fetch 下方分支，保留同目录 `media/`，打开[从通告找分镜](TIMELINE_SHOT_REVIEW_20261203.html)。搜 `06` 或 `细节 · 衣领纹理`，从第二行点分镜并返回，再看原行和搜索词；[交互回执与对照实图](TIMELINE_SHOT_REVIEW_20261203.md)。公司已从原项目[读回场地许可并检查交付预览](OWNER_VENUE_DELIVERY_20261203.md)，无需为此再改值或建房。

**灯位审稿：** 打开[北窗主光离线 HTML](NORTH_WINDOW_LIGHT_REVIEW_20261202.html)，点「北窗主光」，再把右上样例切成「旧房间缺字段」。[同角度前后对照图](media/north-window-light-before-after-20261202.png)和[灯位回执](NORTH_WINDOW_LIGHT_REVIEW_20261202.md)均在仓库内；看稿不用复制公司房间。

**同项目既有验收：** `#f5770f0c` 已首次发布并完成同机三表换序和灯位读回，[查看结果与同项目截图](CROSS_TABLE_LIGHT_20261202.md)。[当天时间表](NORTH_WINDOW_LIGHT_REVIEW_20261202.md#timeline)也保留正确关联，但从通告不能直接打开镜头；可一并参考[已有镜头关联审稿页](SHOT_LINK_REVIEW_20261201.html)。不用为这些同机结果再建房。若家里有获准的第二台电脑，按下文用家庭自己的独立样例补设备双机；公司本地数据与成员凭据不会随 Git 同步。

分支 `feature/planning-workbench-layout-20261130`；列表重开修复源码 `210cda1afd6475102338bbb88c66c0355761f13a`。公司用 SDK `10.0.302` 干净构建，五项产物摘要一致。[本版普通 EXE 首发与重开](LISTFIX_FIRST_PUBLISH.md)已通过：隔离样例 `#cceacedf` 创建唯一房间，重开原项目后一步返回同一房间，三张受管参考图均核对。前一候选 `8ea5218f` 的 `#c82822db` 保留；[同机成员验收](MEMBER_ACCEPTANCE.md)的通告、圈选、回复和重开结果属于前一候选。实体 B 和真实中文输入法选字仍待实测。同一源码另在新隔离样例完成了[服化道与道具的同机成员保存和负责人重开](PROPS_COLLAB_20261201.md)，以及[人员到场与备注的同机协作](CREW_COLLAB_20261201.md)与[设备数量改动的同机协作](GEAR_COLLAB_20261201.md)；家庭机可直接用设备补实体双机。本版没有网页内容回写桌面原生文件。家庭机需有 Windows x64、PowerShell 7.5+、Git、.NET SDK `10.0.302` 和 WebView2 Runtime。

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

## 家里第一项：用设备补受信任的实体双机

1. **首次发布前**，从普通 EXE 进入「策划中心」，按新生成的主样例短编号打开《秋冬服装型录》。进「设备 → 新增」，填名称「外拍主灯」、型号 `AD600Pro`、数量 `1`、备注「待准备；灯光 A 负责，出发前核对电池。」；在「关联镜头（多选）」只选第三镜「细节 · 衣领纹理」，点「保存」。准备状态和负责人写在备注；设备页没有这两个独立字段，设备目录未连接工具箱。
2. 在桌面点「共享到团队」，按预检发布。记下家庭自己的 ProjectId、DocumentId、PublicationId、设备记录 ID 和第三镜 ID；核对线上「目录 → 设备」中 `AD600Pro` 为 `1`、备注和链接一致。公司[同机回执](GEAR_COLLAB_20261201.md)可用来对照，这里应是独立的新房间。
3. 获准的 B 机用匹配当前家庭地址、该设备正常信任的证书和普通浏览器连接。初次启动生成的是家庭候选证书；按本设备经批准的信任方式配置，Chrome 进程限定公钥的测试不算系统信任。通过后负责人从「项目成员 → 受邀成员署名 → 生成成员邀请 → 复制成员链接」生成独立身份，邀请私下交付。B 改数量 `1 → 2`，点「保存修改」，关窗重开读回。
4. A 正常退出普通 EXE，重开原项目点一次「继续团队协作」，在「目录 → 设备」核对同一记录数量 `2`、备注和第三镜仍在；另进入原生「设备」核对数量仍为 `1`。记录两端设备、浏览器、版本及读回值。只有 A 机时可用独立成员浏览器先验证同机功能，实体双机单列。公司当前未确认可操作的 B 机或已受信任的成员地址。

## 审稿与输入法

[关联镜头离线设计稿](SHOT_LINK_REVIEW_20261201.html)和[现状与方案对照图](media/shot-link-before-after-20261201.png)可在本地打开，属于待审交互方案，不会写入公司房间，也没有更改正式产品 UI。

仅在有人能实际操作实体键盘时，从原项目 **继续团队协作 → 目录 → 文字**，在以「现场注意翻折处的侧逆光。」结尾的编辑段落输入拼音 `yiling bupai` 并选出「衣领补拍」。保存、正常退出后从原项目重新进入，核对四字只出现一次、没有残留拼音，且「衣领织纹」仍为绿色粗斜体，记录房间和正文版本。不要以粘贴或自动合成事件冒充实体输入法；[现场回执](LISTFIX_IME_FOLLOWUP.md)记录的是选字前基线。网页保存留在团队房间，原生文件还未实现回写。
