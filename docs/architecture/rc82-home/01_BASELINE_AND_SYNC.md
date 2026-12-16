# RC8.2 起点与同步

从 `KITAOCORPORAL/pixel-tart-source-private` 执行远端核对及 `git fetch --all --no-auto-maintenance`。初查 161 个分支，最新可用的 RC8 是 `integration/guangjing-rc8-workflow` 的 `7d6bba404408616b0bef0777f3cdf3f8fa8a86a6`，含 `311c220b0759be854390d9c27ddaf1a89dfbf982` 产品源码及后续三份验收提交。已知公司分支 `color/guangjing-rc7-company` 为 `824a4e6e`。没有查到更新的公司分支、rc8-company 或公司 CURRENT_PROGRESS。独立工作树及 `integration/guangjing-rc82-home` 从 RC8 分出。未改公司分支。

交接前有 54 个旧工作树。52 个可查，两个历史 TIFF 工作树因所有权保护未读取。主树有 4 个未跟踪文件，另四个旧树有本地差异，原 RC8 干净。31 个仅本地可达的历史提交包括保护线，未并入。未改权限、未清理任何旧工作树。没有发现正在运行的光镜、驱动或 dotnet 测试进程。

## 设备与基线

Windows 11 Pro 10.0.26300，i7-14700KF 20 核 28 线程，物理可见 66,877,292 KiB、当时可用 44,724,156 KiB。RTX 5060 Ti，驱动 610.88，显存总计 16,311 MiB、当时可用 13,412 MiB。SDK 10.0.401，Python 3.12。未检测到 GTX 1650。RC8 结果 4,210 项，4,015 通过，94 失败，101 未执行。继续用独立数据根和 2 GiB 回归保护。已授权 ARW 是 A330 和 A550，不能替代 A7M4、A7S3 或 C1 同片对照。

参照仓库 AGENTS、色彩准入政策、RC8 交接和回归记录。优先核对正式编译条件、历史文档版本、输入身份和渲染入口。回滚通过旧版本独立入口或在新分支逐提交反向撤销，原工作区不迁移。

## 第三候选复核

重新执行 `git fetch --all --no-auto-maintenance`，远端 162 个分支。相对初查只增加本家庭分支，源提交 `d5f856a8d6bebf41e4a9148be0aac1747d397f71` 与上游差异 0/0。未发现 `integration/guangjing-rc8-company` 或其他更新的公司 RC8 交接。旧 RC8 仍为 `7d6bba40`，旧公司 RC7 为 `824a4e6e`。本轮在独立树继续处理旧版 RAW 保留超限，未改动旧树与公司分支。

## 第四候选复核

重新拉取全部远端引用，162 个分支。`integration/guangjing-rc82-home` 线上与本机均为 `a654bd2dc92e1511fa240e637e28bd9072e9f884`，差异 0/0。未发现公司 RC8.1 的独立分支。未覆盖公司或其他工作树。自 `7d6bba40` 起有 60 个产品文件和 20 个测试文件发生变化，第五版从此基础新增一份测试，见[最终逐文件清单](evidence/source-changes.tsv)。包和复验脚本都以产品提交为准，后续验收资料提交不重新定义程序版本。

## 第五候选与交接范围

`git fetch --all --no-auto-maintenance` 后再次核对 162 个远端分支。公司 RC7 为 `824a4e6e`，RC8 为 `7d6bba40`，没有发现独立公司 RC8.1 分支。家庭工作树为第 55 个工作树，产品提交 `6b5c42c532e333beef0a3a280a065aa8d8a6ef47` 已在 `origin/integration/guangjing-rc82-home`，验收开始时与上游差异 0/0。其他工作树和已有版本保持原状。

相对 RC8，产品发布点改动 60 份产品文件、21 份测试文件，合计新增 3,812 行、删除 244 行。见[逐文件清单](evidence/source-changes.tsv)。代码、原生 EXE 版本与交接记录分开核对。第五包的全量记录锁定在 `6b5c42c5`，后续 `c39048e3` 的测试补强不改变发布程序。调研依据见[公开来源](evidence/research.json)、[计算后端](02_PV8_GPU.md)、[色彩](03_COLOR_SCIENCE.md)和[节点](05_PROFESSIONAL_NODES.md)。未新增产品运行依赖。
