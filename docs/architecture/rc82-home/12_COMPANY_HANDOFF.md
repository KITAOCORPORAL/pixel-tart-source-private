# 光镜 RC8.2 家庭版交接

## 接手版本

接手 `integration/guangjing-rc82-home`。家庭产品冻结在 `6b5c42c532e333beef0a3a280a065aa8d8a6ef47`，祖先为 RC8 `7d6bba40`。验收提交另含测试、脚本与本报告。开工先用 `git fetch --all`、`git status -sb`、`git worktree list` 和 `git branch -avv` 识别本地未提交及未推送的成果。若公司另有分支，先比较两边独有提交并复核重叠文件。家庭端没有修改公司分支。[同步记录](01_BASELINE_AND_SYNC.md) · [源码与测试逐文件清单](evidence/source-changes.tsv) · [原生入口与包](11_RELEASE_RESULTS.md)。

家庭电脑从桌面 **光镜 RC8.2 家庭工作流版** 打开。此入口使用独立本地数据目录，不启动选片服务。快捷方式依赖本机 Python 隐藏启动器，不能复制到公司机直接使用。桌面和服务是各自独立的 Windows x64 自包含程序。测试照片、数据库、受保护的本机压缩回执、草稿、未脱敏日志和二进制归档均留在本机。

### 结果范围

全量口径固定在产品提交 `6b5c42c5`，含服务共 4,257 项，4,068 通过、88 失败、101 未运行。新增 47 项均通过，6 项旧失败转通过。发布点解决方案 488 条警告。测试提交 `c39048e3` 在测试构建中补齐正式选片服务，并单独补强保存测试的非空断言，重建 487 条警告、0 错误，6 项专项通过。没有用重建后的专项改写全量。第五包的独立工作区与项目历史均保留，普通快捷方式已核对实际启动及正常关闭。

## 建议先看这四条路径

|路径|本轮已完成|公司机重点复核|
|---|---|---|
|[收片到交付](08_MODULE_INTEGRATION.md)|同一隔离项目收片、确认、归片、编辑、登记、压缩、草稿与历史逐项核对。中断后续作 8 种场景均通过。|真实相机快门身份与监看待确认分开，使用新目录测试同名跨卡、脱机后换盘和重定位。保留客户两次确认。检查交付历史在移动文件后是否仍能准确关联。|
|[暗室与节点](05_PROFESSIONAL_NODES.md)|专业二维图、共享输入的多路合流、有序图层混合、多选、子图复制与单节点代理。A550 专业变体首次保存已修复，带笔迹的全幅 TIFF16 在两进程中逐字节相同。|先做手动多选原片、建 PV8、切简易锁定组、返回专业版、保存并完全重开。不得再规范化已保存的旧身份文本。检查粘贴后布局、限定器极暗区和专业参数栏文字。|
|[预览与内存](06_INTERACTION_PERFORMANCE.md)|A330/A550 往返两轮都为 32/32。胶片条虚拟化，项目筛选、相机缩图、单邻片复用和旧 RAW 主图按使用顺序释放。|独占资源重测首次出现的 32 张不同 RAW。优先追踪曝光反向拖动至首个参数事件、色温精绘发布和 WPF 绘制的间隔。保留大型库首屏及 X3F 缺图问题，见[项目与图库](07_DARKROOM_WORKFLOW.md)。|
|[GPU](02_PV8_GPU.md)与[色彩](03_COLOR_SCIENCE.md)|三个线性工作域的有限 DX12 代理，CPU 回退，PV8 五曲线与 H/S/Y 组合限定，正式 ICC 入口。|GTX 1650 4 GB 先跑 CPU、逐算子和中途回退，再测完整含 ICC 和 WPF 呈现。低预算分块仅在 RTX 验证。不能用小尺寸内核耗时宣传全链路提速。|

## 优先风险

1. 不用第四候选 `a654bd2d` 处理生产项目。手动导入后建立 PV8 的首次保存失败已复现两次。第五版保留旧摘要大小写，拒绝来源变化，并在失败时显示反馈。商业项目先备份原件、工作文件及客户确认记录，在副本验证保存、重开与全精度导出。
2. [全仓失败清单与对照](10_REGRESSION.md)应与[原生验收](09_REAL_APP_ACCEPTANCE.md)一起读。全量复杂蒙版首帧、自由画布系统另存为、历史空引用、测试状态共享都需继续查。包含真实素材的旧测试必须按各自授权和环境运行。禁止用补测改写全量结果。
3. 还没有可信的 A7M4、A7S3 与 Capture One 同片对照。索取有授权的相机型号、输入配置、参数和导出规格后再评价。没有新增传感器级高光重建或 PV8 专业色轮。旧肤色明度均匀 70 会削弱细纹，当前仅增加提示，见[定量结果](04_SKIN_AND_HIGHLIGHTS.md)。新像素版本先过仓库的两个固定源码和真实样本对照要求。
4. 逐菜单跨模块返回、全部文件夹选择入口、实体 Eagle、外网、微信开发者工具和真机、摄影收支、实际跨屏 DPI 及长时商拍仍需单独验收。目录到达时间不能反推快门时刻，RAW+JPEG 互指候选不能自动当作客户选中的原片。

## 重现方法

在交接分支根目录可离线核对已提交的脱敏记录。该命令不执行产品，也不会覆盖全量的失败状态。

```powershell
python.exe -B docs/architecture/rc82-home/evidence/verify-release04.py --tag 05
```

重新构建时使用新的干净检出和全新结果目录。`$out` 指向本机有足够空间的隔离目录，`$rawA` 和 `$rawB` 仅对应核准的 A330、A550 测试副本。没有这两份样本时省略两参数并保留实际未执行项。先核对 GPU 驱动、SDK、脚本所需的 Python 及 psutil。引用项目也显式使用 Release。`$ev` 可指向交接分支的工具目录，运行时工作目录仍为要验证的源码根。复现发布点选 `6b5c42c5`，新分支测试改用其实际 HEAD 并新建结果目录。

```powershell
$rev = (git rev-parse HEAD).Trim()
$ev = (Resolve-Path docs/architecture/rc82-home/evidence).Path
dotnet build RAWSelectionAssistant.sln -c Release --artifacts-path "$out/solution" -p:ShouldUnsetParentConfigurationAndPlatform=false -m:3 --nologo
node --test tests/SelectionMiniProgram.Tests/selection-client.test.js
& "$ev/release/publish.ps1" -Root "$out/release" -SourceCommit $rev
& "$ev/tests/run-release82.ps1" -Stage Build -Root "$out/tests" -SourceCommit $rev
```

全量前还需从干净工作树生成本提交的逻辑 DPI 证据，`$psutilDirectory` 是本机已核实的依赖目录。已有历史证据应保留在原工作树。测试用独立非输入桌面。客户服务另有 4 条测试，必须与六工程分列。

```powershell
& "$ev/tests/dpi82.ps1" -Root "$out/dpi" -SourceCommit $rev -PsutilDirectory $psutilDirectory
& "$ev/tests/run-release82.ps1" -Stage Run -SkipSupplements -Root "$out/tests" -SourceCommit $rev -RawA330 $rawA -RawA550 $rawB
python.exe -B "$ev/tests/guard82.py" --receipt "$out/service-guard.json" -- dotnet test tests/PixelTart.SelectionApi.Tests/PixelTart.SelectionApi.Tests.csproj -c Release --artifacts-path "$out/solution" --no-build --logger 'trx;LogFileName=run.trx' --results-directory "$out/service"
```

[逐算子测试](evidence/gpu/operators05/run.ps1)可在对应发布目录上用授权 A550 副本复验。先记录实际设备和驱动，新输出单列，不能沿用家庭机的显存数字。

```powershell
& "$ev/gpu/operators05/run.ps1" -Release "$out/release" -Raw $rawB -Root "$out/operators"
```

上述为复验入口，原运行阶段与数值以各 JSON 和日志摘要为准。第五包的校验器固定提交与样本数，不将它直接用于新版本打分。[业务重放](08_MODULE_INTEGRATION.md)需要同一次新建的项目与明确授权输入，受保护的本地结果只能在生成它们的测试账户复核。不要复制真实客户数据库或在正式图库触发故障注入。

## 回退

先正常关闭，核实独立实例已退出。保留新版数据和所有现有入口。临时回退优先用之前稳定版本的独立快捷方式与该版工作区副本。`entry05/backup` 存放切换前的配置与快捷方式，仅用于复核和有备份的恢复，第四候选存在已知保存故障。旧格式不应覆盖唯一的新版工作文件。源码回退在独立分支按依赖逆序使用 `git revert`，不要单独回退第五包保存修复而保留第四包导入改动。没有新增数据库迁移。
