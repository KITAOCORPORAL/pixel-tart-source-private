# RC6 DPI 验证

## 第一包：c74f684e

沿用现有 `AutomatedDpiEvidenceTests` 与未修改的 106 图生产器。冻结源码 `c74f684ea7e12d37907f2731048045b07917e66d`，另行构建真实 WPF 应用的 `UiReviewBuild`，独立构建目录，不替代普通发行包。构建 0 错误、6 行警告。所有场景由 `desktop.py` 在新建的非输入桌面运行，没有开启浏览器或切换用户桌面。

[主106图摘要](evidence/dpi-release01-summary.json)绑定生产器、应用、组件和每张截图的 SHA-256。12 张产品场景、10 张简化工具、11 张图库、7 张分析、5 张重复照片、10 张发布、10 张画布、2 张检查器、1 张比例、32 张 DPI、6 张分辨率，全数由本轮独立进程生成。每项退出后才开始下一项，合成原片前后摘要一致。未拼接历史产物。

| 检查 | 结果 |
|---|---|
| 100%、125%、150%、200%，各8状态 | PASS；32张齐全，原布局合同通过 |
| 175%，同8状态独立补充 | PASS；[单独摘要](evidence/dpi175-summary.json)，未改动106图合同 |
| 全部 DPI 测试工程 | PASS；[91/91](evidence/dpi-release01-tests.json)，0失败/未运行 |
| RC5 对比 | 74通过、17失败 → 91通过、0失败；原17项缺本轮图像证据，未删断言 |
| 物理屏幕切换 DPI、跨显示器拖动 | UNVERIFIED；本轮是WPF离屏渲染与逻辑缩放，非物理显示手测 |

完整主集的17张图含启发式重叠提示，均保留原始数值。其中日历在四档各9处重叠，175%日历同样9处。原产品的 Calendar/Overlay 验收明确只要求溢出、零尺寸、文字裁剪、意外白面为0，并不要求这些嵌套/浮层重叠提示为0。因此“PASS”是原合同通过，不能表述为全部 `BlockingIssueCount=0`。实际查看100/125/150/200工作台联系图及175%八状态联系图，日历编辑面板、图库、菜单和大图未见明显遮挡或裁剪。

截图与完整含本机路径的元数据仅留本机。仓库摘要不含用户照片、图库或邀请。本次只使用12张隔离合成JPEG。第一次静态预检73通过、1失败（缺最终DPI目录），完整产物生成后整个91项重新运行通过；旧失败回执保留，不与通过记录拼接。

生产器正常目录为该 RC6 工作树 `artifacts/current-run-visual`；独立补充及应用位于外层 `artifacts/gj-rc6/dpi-frozen-c74f684e`。后续新包须保留本轮目录及摘要，在全新目录重跑。本节只描述第一包。第二包和第三包的独立结果见后文。

## 第二包：da9c74eb

第二候选源码 `da9c74eb6ed371115d75d21ec159b025efc4a034`。第一轮全仓 DPI 的 `run.json` 确认退出0之后，将旧目录移至 `artifacts/current-run-visual-release01`。移动前按原绝对路径读取并核验，移动后复核5446个文件的相对位置、长度及 SHA-256，0差异，见[备份记录](evidence/dpi-release01-backup.json)。第一清单原字节保留，内含旧绝对路径应按该映射到备份目录查看。

第二独立 UiReview 构建0错误、6警告；[175%补充](evidence/dpi-release02-175-summary.json) 8/8通过，物理屏幕仍未手测。[第二主106图](evidence/dpi-release02-summary.json)在全新 `artifacts/current-run-visual` 全部生成，逐图重新读取 SHA-256、元数据及退出回执通过，合成原片摘要保持一致。随后整个 DPI 测试工程独立重跑，[91/91通过、0失败/未运行](evidence/dpi-release02-tests.json)。32张 DPI 各四档8张完整，6种图库分辨率完整；没有以第一包图像填补第二包结果。

第二包同样保留17张启发式重叠提示，日历各档及175%仍各9项。原合同检查的溢出、零尺寸、文字裁剪和意外白面为0。已查看第二包四档工作台联系图及175%八状态联系图，无明显画面比例或布局退步。完整截图留本机第二 UiReview 构建目录的 `formal-main-contact.png`、`formal-175-contact.png` 及工作树 current-run-visual 原图，未上传私有内容。第二正式候选包核心的独立异常进程恢复也8/8通过，见[恢复报告](01_RECOVERY.md)。

## 第三包：d682de87

第三候选源码 `d682de87f7ec42b19043eabb75cc80a892d57f9e`。第二轮全仓DPI确认退出0后，把第二目录保留到 `artifacts/current-run-visual-release02`；移动前按原绝对路径读取，移动后复核5446文件的相对位置、长度与 SHA-256，0差异，见[第二备份](evidence/dpi-release02-backup.json)。第三独立UiReview构建0错误、6警告。图像生产等待独立预览性能测量结束后开始，不将前两包图像填入本轮。

[第三主106图](evidence/dpi-release03-summary.json)全部由全新目录生成，32张四档DPI与6种分辨率完整，图像 SHA-256、逐项退出确认及合成原片前后摘要通过。[175%第三组](evidence/dpi-release03-175-summary.json)独立8/8通过。随后[整个DPI工程91/91通过、0失败/未运行](evidence/dpi-release03-tests.json)，保持所有原断言。实际查看第三组175%八状态及四档工作台联系图，无明显布局退步；17张启发式重叠提示及日历9项提示仍按真实数据保留，物理屏幕切换仍未验证。

第三组有一项来源标签差异：应用在 `d682de87` 冻结源码构建，主生产器启动时 Git HEAD 已到仅含文档的 `e333cf4b`，175%生产器启动时为仅文档的 `971880eb`，所以原始清单如实记录当时 HEAD。没有改写清单或元数据伪装成相同提交。[来源绑定](evidence/dpi-release03-source-binding.json)单列产品源码与两个捕获HEAD，核对它们的 `src`、`tests` 变化均为空，并绑定实际应用DLL、Core及构建日志摘要。UiReview是独立条件构建，其二进制不等同普通发行EXE，不能以apphost EXE摘要相同证明产品相同。第三正式包的Core另由[8场景恢复证据](evidence/recovery/packaged03-hard-exit-results.json)直接绑定。

## 第四包：117c79ce

第四候选源码 `117c79ce34c0bf00c3658062fb7b71abf80da38b`。第三全量DPI已退出0后，第三证据保留到 `artifacts/current-run-visual-release03`；移动前按原绝对路径读取，移动后复核5450文件相对位置、长度与SHA-256，0差异，见[第三备份](evidence/dpi-release03-backup.json)。第三清单不修改，原捕获HEAD与冻结产品来源分别保留。第四独立UiReview构建0错误、6警告，主106与175补充均新目录生成，不覆盖或拼接前三轮。

[第四主106图](evidence/dpi-release04-summary.json)全部完成，捕获HEAD直接为冻结产品 `117c79ce`，每图摘要、退出回执及合成原片不变检查通过。四档各8张DPI、6种分辨率完整；[175%独立补充](evidence/dpi-release04-175-summary.json)8/8通过。等第四全量DPI的 `run.json` 确认退出0之后，再独立复核[整个91项DPI工程](evidence/dpi-release04-tests.json)，91通过、0失败/未运行。

第四组仍有17张启发式重叠提示，日历各档及175%均9项；未将其改成零。原合同的溢出、零尺寸、文字裁剪及意外白面为零。实际查看第四组四档工作台及175%八状态联系图，无明显布局退步。物理显示切换DPI/跨屏拖动仍未手测。正式第四包Core的8个进程异常场景独立通过，见[恢复报告](01_RECOVERY.md)；UiReview离屏布局不冒充普通发行EXE全工作流实操。

## 第五包：ab0c8983

第五候选源码 `ab0c8983d8c87851010f5ab9c61cf5d01846a5da`。第四全量DPI已退出0后，第四证据完整保留到 `artifacts/current-run-visual-release04`，5453文件按相对路径、长度、SHA-256核对0差异，见[第四备份](evidence/dpi-release04-backup.json)。第五独立UiReview构建0错误、6警告；第五主106和175补充均在冻结HEAD启动，首张元数据、175清单与正式发布package均已核对同一源码后才提交本轮文档，不覆盖前三轮或第四轮。

[第五175补充](evidence/dpi-release05-175-summary.json)8/8通过，[第五主106图](evidence/dpi-release05-summary.json)全部新生成，捕获HEAD直接为冻结产品ab0c8983；每项退出、截图SHA-256及合成原片前后不变检查通过。四档各8张DPI、6种分辨率完整，前三轮及第四轮产物继续保留，没有拼接。

本轮按最终测量安排不再重复启动测试，直接只读核对第五全仓DPI的完整 `run.trx` 和退出0的 `run.json`，[91/91通过、0失败/未运行](evidence/dpi-release05-tests.json)，保留TRX摘要与全部逐项结果。所有UiReview进程已退出，再进入独占性能测量窗口，不启动额外UI或压力负载。

第五组仍保留17张启发式重叠提示，日历各档及175%均9项；原合同检查的溢出、零尺寸、文字裁剪及意外白面为0。已实际查看第五四档工作台与175%八状态联系图，无明显布局退步。物理跨屏和系统缩放切换仍未手测。第五包Core的8个异常进程场景通过另见[恢复报告](01_RECOVERY.md)，离屏布局与辅助进程恢复都不能扩充为整个商业工作流无缺陷。
