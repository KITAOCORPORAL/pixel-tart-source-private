# RC7 公司机回归结果

2026-12-15，普通 Windows Release，产品源码 9dd1d00a40b2ee4a6f9215174c320ad06b995873。**回归部分通过。** 原始 4,134 项全部找到对应记录。新增 37 项，原套件有 1 项新失败。专项通过数和隔离重跑不替换全套结果。

## 六工程无过滤运行

| 工程 | 总计 | 通过 | 失败 | 未执行 | 退出码 |
|---|---:|---:|---:|---:|---:|
| DocumentPrototype | 1 | 1 | 0 | 0 | 0 |
| ModularHarness | 14 | 14 | 0 | 0 | 0 |
| NativeAcceptance | 20 | 19 | 0 | 1 | 0 |
| Core | 1,967 | 1,924 | 13 | 30 | 1 |
| WPF | 2,078 | 1,930 | 78 | 70 | 1 |
| DPI | 91 | 91 | 0 | 0 | 0 |
| **合计** | **4,171** | **3,979** | **91** | **101** | |

六份完整 TRX 及运行回执属于同一源码。统计器逐个校验 21 个测试输出组件的实际 SHA-256，检查空过滤条件、发现清单和行数。比较以工程、类、方法、数据行及其出现次数为依据，保留重名数据行。[工程结果、退出码与摘要](evidence/tests/9dd1d00a/results.json) · [101 条未执行](evidence/tests/9dd1d00a/unexecuted.tsv) · [比较脚本](evidence/tests/compare.py)

| 基线与候选 | 总计 | 通过 | 失败 | 未执行 |
|---|---:|---:|---:|---:|
| [家用 RC6 第七包](../rc6/07_TEST_RESULTS.md) | 4,134 | 3,947 | 96 | 91 |
| [公司 RC6 6d133e28](evidence/tests/9dd1d00a/home6-company6.tsv) | 4,134 | 3,911 | 132 | 91 |
| [公司 RC7 9dc1547f](evidence/tests/9dc1547f/results.json) | 4,161 | 3,970 | 91 | 100 |
| [公司 RC7 180a6c13](evidence/tests/180a6c13/results.json) | 4,160 | 3,970 | 91 | 99 |
| [公司 RC7 8fab76ce](evidence/tests/8fab76ce/results.json) | 4,168 | 3,977 | 90 | 101 |
| [公司 RC7 9dd1d00a](evidence/tests/9dd1d00a/results.json) | 4,171 | 3,979 | 91 | 101 |

## 家用 RC6 的 96 项失败逐项核对

[家用 RC6 与最终候选逐行表](evidence/tests/9dd1d00a/home6-company7.tsv)列出所有涉及失败或状态变化的行。96 项中 90 项仍失败，6 项通过。原有 3,947 项通过中 3,946 项保持通过，1 项转为失败。原有 91 项未执行保持不变。新增 37 项中 27 项通过，10 项缺少专项输入而未执行。核算式为 3,946 + 6 + 27 = 3,979 项通过，90 + 1 = 91 项失败。

- 四项重解析点创建权限用例本机通过，分别覆盖素材库中间路径、策划项目复制、打包恢复和外链重连。另两项为真实分隔条拖动与摄影试用页的状态历史。前者在家用机触发断言，后者遇到文件占用。六项在公司 RC6 也通过，不能将这六次状态变化归功于 RC7。
- 唯一新增失败是 R53InteractionTests.ContinuousComplexMaskWorkerPublishesBeforePenStops。全套未满足首帧小于 1000 ms。相同测试 DLL 独立 6 次都通过，首帧 312.89–355.21 ms。全套超时原因还未隔离。没有修改断言或降低门槛。[逐次证据](evidence/interaction/mask-9dd1d00a.json)
- 新增 27 个通过项包含 17 个线性图用例、3 个其他 Core 用例及 7 个 WPF 用例。其余新增项的实际输入单独供给。下文的 16 项包含与全套重合的用例，不能再次相加。

| 最终失败分组 | 原有 | 新增 | 处理与边界 |
|---|---:|---:|---|
| 源码契约 | 14 | 0 | 12 项 Core 与 2 项 WPF，涉及旧侧栏、视觉和交互源码预期。保留断言等待逐项核对。 |
| 行为、像素、状态或界面断言 | 22 | 1 | 包含旧文档色彩、画布及交互断言。新增为复杂蒙版首帧。 |
| 同进程 WPF Application 冲突 | 18 | 0 | 涉及收藏、画布和连续项目流程。独立进程复验见下。 |
| 缺少授权输入或清单 | 17 | 0 | 涉及既有照片预览、R55 和命令行验收。未借用公司项目填充这些前置条件。 |
| 缺少显式隔离根 | 17 | 0 | 含 14 个 CMS 用例。有些用例还依赖指定的私有素材。 |
| 产品文案 | 1 | 0 | 旧 CameraGains 和输出位深相关文案仍触发检查。 |
| 场景空引用 | 1 | 0 | SceneMaskSnapshotLockUndoVariantReopenAndThumbnails 仍失败。 |
| **合计** | **90** | **1** | 分类标明首次可见的失败条件，补足条件后仍可能出现产品断言。 |

## 公司 RC6 与 RC7 同机对照

[同机逐行表](evidence/tests/9dd1d00a/company6-company7.tsv)中，132 个失败有 90 个仍失败，42 个转通过。多出的 42 个公司 RC6 失败来自 P1 证据夹具 40 行、P3 的 Windows PowerShell 竞争时序 1 行、WatchFolder 并发停止超时 1 行。P1 的异常明确指向分离 HEAD 时分支名为空，最终测试在有名称的冻结分支上运行。P3 报 persistent_contention_timed_out 断言。另一个超时来自 ConcurrentStopAndDisposeWaitForManualScanEvenIfFirstWaiterCancels。以上差异记录为运行条件或时序变化，未据此宣称修复 42 项。

### 25 项同条件隔离诊断

同一脚本按公司 RC6 和 RC7 的各自 DLL 清单启动独立宿主。每个版本 14 次启动，25 项，使用新临时根和独立运行目录。排除了两项硬编码的未授权 Canon 素材测试，也未另启需专用服务的六个网络阶段。第一次尝试中使用记录第三步的过滤名称有误，未选到用例。纠正后从新目录将两版完整复跑。以下仅统计第二轮。[RC6](evidence/tests/9dd1d00a/isolated-6d133e28.json) · [RC7](evidence/tests/9dd1d00a/isolated-9dd1d00a.json) · [脚本](evidence/tests/isolated.py)

| 版本 | 通过 | 失败 | 未执行 |
|---|---:|---:|---:|
| 6d133e28 | 16 | 8 | 1 |
| 9dd1d00a | 17 | 7 | 1 |

- 12 个合成 CMS 用例中，RC7 通过 7，失败 5。两版共同失败的五项分别涉及 P3 发布回执读成 sRGB、旧文档 ColorState 缺失及其版本、Overlay 读成 Normal、即时输入缺 ColorDocument。旧合成流程未生成工作文件，独立重开 1 项未执行。RC7 多通过的 1 项为 R3ManagedCurrentInputAndSeedControlsProduceOffscreenProductEvidence。这里的故障仍需处理，Sony PV8 的成功不能排除其他色彩流程问题。
- 12 个原有 WPF 宿主问题在本批单独执行。公司画布 5 项与策划画布 1 项通过，收藏和使用记录各前两阶段通过。两版的两个第三阶段均在 UI Automation 调用中出现无效状态，导出与取消收藏尚不能据此验收。

## 最终候选专项与视觉回归

合成输入和已授权摄影样片另跑 [16/16 专项](evidence/tests/9dd1d00a/supplement.json)。六项 Core 覆盖五个 X3F 可见尺寸及 Bayer 的独立解码和 ICC 核对，四项 WPF 检查三张 Sony 的图库及监看和单独 RAW 落盘。它们对应全套新增的十条未执行。另有两项节点页面与局部像素，以及四项肤色、曲线和 TIFF。文件落盘复现使用真实文件监看，不覆盖物理快门。普通程序和浏览器交付另见 [03](03_SONY_RAW.md)。

DPI 工程 91/91 通过。[UiReview 逻辑截图](evidence/tests/9dd1d00a/dpi.json)使用同一源码、单独构建、合成资产和每个场景一个进程。106 份截图均生成且进程全部退出，其中 32 份是 8 个状态各在 100%、125%、150%、200% 下采集。**17 份截图合计报告 148 条重叠标记**，包含日历预约、资产关联、视觉分析和重复查找界面。重复状态与多缩放均计入，不能视作 148 个不同缺陷。溢出、零尺寸交互控件、文字裁切与白色表面计数均为 0。截图生成成功不代表视觉签收，实际多屏与物理 DPI 未验。

## 复跑顺序

1. 在独立干净的产品检出中固定源码 9dd1d00a40b2ee4a6f9215174c320ad06b995873。工作区 SDK 10.0.302 仅设到当前进程。按 [RC6 全量脚本](../rc6/evidence/run-release.ps1)指定新的 Root、完整 SourceCommit 和 SkipSupplements。六工程逐一编译、发现和执行，所有失败留在各自 TRX 中。
2. DPI 启动前，在该检出用 UiReviewBuild=true、x64、与源码相同的 InformationalVersion 发布单独的 UI 检查程序。由[现有视觉工具](../../../tools/RC12ProductVisualHarness/Invoke-RC12ProductVisualHarness.ps1)指定 SkipBuild 和 ExecutablePath，在非输入桌面生成 current-run-visual 清单。用 [DPI 归纳器](../rc6/evidence/summarize-dpi.ps1)核对 106 项。
3. 给 compare.py 传入公司 RC6 测试根、RC7 测试根、RC7 完整提交和新的输出目录。它读取仓库里的 RC6 第七包清单。原始 TRX 和完整日志留在公司机。版本目录中保存汇总、失败或变化行以及未执行行。
4. [专项脚本](evidence/tests/supplement.py)和 isolated.py 均由[独立桌面启动器](../20261213/evidence/workbench/desktop.py)执行。前者参数依次为测试根、SDK 的 dotnet.exe、A550、A/B 两份原片所在目录、特殊编码 ARW、X3F 目录及新输出目录。后者接收测试根、SDK 和新输出目录。两者各自检查程序集与实际结果，汇总时需读取每项 outcome。
