# 全量回归、对照与未解决项

## 第五候选 6b5c42c5

**FAIL。** 六工程无过滤，加 4 项独立的选片服务测试，合计 4,257 项，4,068 通过、88 失败、101 未运行。与 RC8 对比净增 47 项，全部通过。原有 4,011 项六工程通过项继续通过。6 项历史失败转通过，包括 ICC/颜色状态与混合模式 3 项、`IndependentStageReopen`、`IndependentReopenRetainsSelectedToolsGraphAndPixels` 和 `WideToolsMaskUndoVariantResourceDraftFilmAndPublishing`。独立重开的前置写入改在真正的独立进程运行，保留原断言。未删除或忽略原有测试行。

|口径|总数|通过|失败|未执行|
|---|---:|---:|---:|---:|
|RC8 含服务|4210|4015|94|101|
|第四候选含服务|4253|4063|88|102|
|第五候选六工程|4253|4064|88|101|
|第五候选含服务|4257|4068|88|101|
|其中 Core|2000|1953|17|30|
|其中 WPF|2127|1986|71|70|
|其中 DPI|91|91|0|0|

[源版本与逐工程成绩](evidence/tests/6b5c42c5/results.json) · [逐项对 RC8](evidence/tests/6b5c42c5/rc8-to-rc82.tsv) · [相对第四包 5 项变化](evidence/tests/6b5c42c5/vs-fourth/changes.tsv) · [失败明细](evidence/tests/6b5c42c5/failed.tsv) · [新增失败 0](evidence/tests/6b5c42c5/new-failures.tsv) · [未运行明细](evidence/tests/6b5c42c5/not-run.tsv)。重复行按项目、类、方法、数据行及出现次数匹配。无旧通过转失败或跳过。独立补充测试单列，不加到主分数。

相对第四包，`Rc82StagedRawSaveTests` 新增 4 项全部通过。测试目录同时构建 `PixelTart.SelectionApi.Server` 后，程序摘要与自包含服务 EXE 相同，`DesktopAndRealHttpPersistNotesTwentySelectionsNotificationsAndNewConfirmation` 从未执行转通过。全量 WPF 耗时 1,076.76 秒，采样私有峰 1,955,520,512 字节、工作集峰 2,040,012,800 字节，均高于第四候选。保留单进程 2 GiB 保护，未触线。[五项重型原片方法](evidence/tests/independent-raw05.json)沿用原测试、原输入及各自的真实子进程。

### 失败分类

|首个错误类型|项数|
|---|---:|
|同进程 WPF Application 冲突|18|
|缺授权输入清单或家用配置|17|
|缺用例专属隔离目录|17|
|其他断言失败|16|
|源码结构约束|14|
|创建重解析点权限|4|
|文案约束|1|
|空引用|1|

分类基于首次异常，不能直接当作缺陷归因。旧 `R53HomeSceneWorkspaceTests` 设置 `SceneLocalExposureEv` 后解引用 `SceneExposure!`。正式构建该 setter 的执行体受 `WHOLE_APP_DIAGNOSTIC` 限制。未打开诊断开关，保留该空引用失败。另一路正式 PV8 节点曝光和蒙版的[真实重开](evidence/tests/scene05/reopen.json)通过，两者覆盖不同。

### 复杂蒙版

[保留全量与同一程序集单跑](evidence/workflow/release05/complex-mask.json)。`ContinuousComplexMaskWorkerPublishesBeforePenStops` 全量仍然失败，首个结果没有早于 1 秒，用例总耗时 12.106 秒，未获得准确的全量首帧耗时。测试开始、0.5 秒及 1 秒时均有 27 个重叠用例区间（含本项），区间数不代表 CPU 使用率。完整全量及 DPI 进程退出后，仍用相同 DLL、原 20 笔 20,000 点与 1 秒断言，单跑首结果 189.87 ms，输入期间发布 70 次，共 72 次，最后一次为 99，并发上限 1。该测试是后台采样队列，不能当作笔尖到屏幕帧率。并发环境下的首帧问题尚未解决。

### 构建和保存检查

[冻结产品构建](evidence/workflow/release05/build.json) 16 个项目均为 Release，0 错误、488 警告。全量运行结束后，仅在 `Rc82StagedRawSaveTests` 将空值抑制改为 `Assert.IsNotNull(saved.EditVersions)`，原来的版本集合和所有来源摘要断言均保留。测试提交 `c39048e3` 另用空输出目录[重建与复验](evidence/tests/warning05.json) 22.23 秒，0 错误，487 警告，消除新增 CS8604，警告总数恢复到 RC8 的 487，其中 440 条为 MSTEST0037。使用本次构建跑 A550 专业菜单、TIFF 及四项保存测试，6/6 通过。该测试补强未改产品源码或第五包，未将专项结果并入上述全量。

[逻辑 DPI 复验](evidence/tests/dpi05/README.md)主矩阵 106/106，另 175% 八状态 8/8，保留 17 张既有重叠提示。独立运行的 91 项合同与全量中的 DPI 工程属于同一覆盖范围，没有额外加分。物理跨屏和真实缩放切换未验证。自由画布原生对话框的补验与失败另见[09](09_REAL_APP_ACCEPTANCE.md)。

## 第四候选 a654bd2d

**FAIL。** 六工程无过滤 4249 项，4059 通过、88 失败、102 未执行，加服务 4/4 后为 4253 项、4063 通过。相对 RC8 新增 43 项通过，6 条旧失败转通过，88 条旧失败仍在。WPF 多出一项未执行，初始代码未把用于客户通知验证的服务程序建在同一测试输出中。Core 1953/2000，17 失败、30 未执行。WPF 1981/2123，71 失败、71 未执行。DPI 91/91。WPF 耗时 1066.6 秒，私有峰 1,834,430,464 字节，工作集峰 1,930,133,504 字节，未触发 2 GiB 保护。

[完整结果](evidence/tests/a654bd2d/results.json) · [逐项对 RC8](evidence/tests/a654bd2d/rc8-to-rc82.tsv) · [逐项对第三包](evidence/tests/a654bd2d/vs-third/changes.tsv) · [五个独立原片方法](evidence/tests/independent-raw04.json) · [DPI 目视与范围](evidence/tests/dpi04/README.md)。保留源代码检查、外部样本、WPF 隔离等原失败分类。

`DesktopAndRealHttpPersistNotesTwentySelectionsNotificationsAndNewConfirmation` 全量返回 Inconclusive，指定同源 Release 服务后[同程序集单项复核](evidence/tests/selection-missing04.json)通过。全量分数未调整。后续构建在测试输出根先编译 `PixelTart.SelectionApi.Server`，验证源版本、唯一入口和摘要。A550 专业变体首次保存是全量之外单独复现的产品故障，已在第五版修复，见[两次失败](evidence/tests/graph-controls04.json)和[原操作复测](evidence/tests/graph-controls05.json)。

## 第三候选全量与DPI

当时产品 `d5f856a8d6bebf41e4a9148be0aac1747d397f71`。**FAIL：六工程4243项，4054通过、88失败、101未执行；服务另4/4。** 全部工程在同一普通Release来源下无过滤运行，完整TRX及原错误保留。没有新失败，也没有旧通过退步。

|口径|总数|通过|失败|未执行|
|---|---:|---:|---:|---:|
|RC8第五冻结六工程|4206|4011|94|101|
|RC8.2第二候选|4240|4051|88|101|
|RC8.2第三候选|4243|4054|88|101|
|SelectionApi另计|4|4|0|0|

第三候选分项：DocumentPrototype1/1；ModularHarness14/14；NativeAcceptance20项、19通过/1未执行；Core2000项、1953通过/17失败/30未执行；WPF2117项、1976通过/71失败/70未执行；DPI91/91。相比第二候选仅新增3项Core通过，其余逐项及重复数据行完全一致。相比RC8共37新增全通过、6旧失败转通过、88旧失败仍失败，4011旧通过和101旧未执行均不变。

[第三候选完整统计](evidence/tests/d5f856a8/results.json) · [全部逐项比较](evidence/tests/d5f856a8/rc8-to-rc82.tsv) · [新增失败清单为空](evidence/tests/d5f856a8/new-failures.tsv) · [二版到三版](evidence/tests/d5f856a8/vs-second/results.json) · [所有失败](evidence/tests/d5f856a8/failed.tsv)。数据行按多重集及重复次数配对，不删除有效断言或故意失败。

### 第三候选构建核对

运行 `dotnet build RAWSelectionAssistant.sln -c Release` 时，未在解决方案列出的两个引用项目 `PixelTart.MatchV4.Dx12` 和 `PixelTart.BrowserCapture.Contracts` 输出为 Debug，源于 SDK 的父配置传播默认行为。第三轮分阶段业务回放使用这组解决方案组件。自包含发布及直接按 WPF 工程构建的全量测试依赖均为 Release。另在全新输出根显式传 `-p:ShouldUnsetParentConfigurationAndPlatform=false` 后，核实全部 16 个工程为 Release，21.65 秒，0 错误、487 条警告，含 440 条 MSTEST0037，CMS 24/24。警告总数与默认构建及 RC8 相同。

[配置与逐项结果](evidence/workflow/release03/explicit-release.json) · [项目联动](08_MODULE_INTEGRATION.md) · [第三包综合证据核对](evidence/release/audit03.json)。证据核对通过不抵消测试失败。


## 第三候选资源与失败边界

Core119.6秒，私有峰974385152字节、工作集1103810560字节。WPF1054.1秒，私有峰1852456960字节、工作集1919008768字节。原2GiB每进程守卫均未触发，5个重型RAW方法在原非输入桌面独立testhost完成同一完整方法及全部断言，每项唯一Passed+exit0，[子进程证据](evidence/tests/independent-raw03.json)。本轮完整WPF可直接统计，未运行分组替代。没有强制GC、提高门限或覆盖第一轮停止记录。

`ContinuousComplexMaskWorkerPublishesBeforePenStops` 全量仍失败，耗时4.1607秒，保留其既有“首帧早于1秒”时序断言。新增蒙版产品专项与本用例使用条件不同，不能相互抵消。全部17项Core失败（含本项）和71项WPF失败均与第二候选同项，历史共享Application、缺授权输入、源码约束、符号链接权限等分类仅为首次错误分类，不代表全部已证明为环境问题。

修补过的guard根退出竞态本轮没有复现：Document1/1、DPI91/91及服务4/4的TRX、工具与子进程退出均一致。原二轮基础设施exit1日志和独立复验继续作为历史保存。所有构建、TEMP、运行数据和截图位于独立输出盘；只读监测C盘约1.9–2.2GB可用，没有清理用户资料。

## 第三候选五档逻辑DPI

[106图](evidence/tests/dpi03-summary.json) · [175八态](evidence/tests/dpi03-175.json) · [主矩阵守卫](evidence/tests/dpi03-guard.json) · [175守卫](evidence/tests/dpi03-175-guard.json) · [目视记录](evidence/tests/dpi03-review.json)。新源绑定生成106图、四档100/125/150/200矩阵及175八态，91项合同全部通过；所有自有进程退役、合成原片不变。主矩阵1104.297秒、私有峰471912448字节；175八态122.172秒、私有峰440725504字节，2GiB均未触发。

已实际查看本轮五档工作台与175八态联系图，无明显布局退化。保留17张启发式重叠提示，溢出/零尺寸/文字剪切/意外白面为0，不声称所有BlockingIssueCount为0。物理Windows缩放切换、跨屏和实体显示扫描未验证，physicalDpiManuallyTested仍false。第三轮 5442 文件已[逐件核验并保留](evidence/tests/dpi03-backup.json)在 `artifacts/current-run-visual-rc82-third`，第一、二轮分别完整保全至同工作树current-run-visual-rc82-first、current-run-visual-rc82-second；旧RC8工作树与主库未改动。

---
# 全量、DPI及历史失败比较

## 第二候选历史记录

当时的第二候选 `53116ee796790196144caf9aaa2bf6d52457c623`。**FAIL：完整六工程4240项，4051通过、88失败、101未执行；服务另4/4。** 这是同一普通Release、无过滤全量TRX结果。第一候选WPF2GiB停止记录保留，未用补测或新包覆盖历史失败。

|口径|总数|通过|失败|未执行|
|---|---:|---:|---:|---:|
|RC8第五冻结六工程|4206|4011|94|101|
|RC8.2第二候选六工程|4240|4051|88|101|
|SelectionApi另计|4|4|0|0|

|第二候选工程|总数|通过|失败|未执行|
|---|---:|---:|---:|---:|
|DocumentPrototype|1|1|0|0|
|ModularHarness|14|14|0|0|
|NativeAcceptance|20|19|0|1|
|Core|1997|1950|17|30|
|WPF|2117|1976|71|70|
|DPI|91|91|0|0|

[源绑定完整统计](evidence/tests/53116ee7/results.json) · [逐项多重集比较](evidence/tests/53116ee7/rc8-to-rc82.tsv) · [所有失败](evidence/tests/53116ee7/failed.tsv) · [新增失败清单为空](evidence/tests/53116ee7/new-failures.tsv) · [未执行](evidence/tests/53116ee7/not-run.tsv)。重复显示名按出现次数配对，不删除数据行。

RC8对照：4011旧通过全部继续通过，101旧未执行仍未执行，88旧失败仍失败，6旧失败转通过；34新增测试全部通过，0新失败、0旧通过退步。6项转通过分别为旧WideToolsMaskUndoVariantResourceDraftFilmAndPublishing、R53DocumentColorTests三项、IndependentStageReopen、IndependentReopenRetainsSelectedToolsGraphAndPixels。Core17旧失败全部同项，新增11项通过。失败分类仅是首次错误标签，不能将历史源码断言、缺输入环境和共享Application问题一概认作产品已无缺陷。

## 内存保护及真实RAW测试隔离

第二候选全量WPF1056.3秒，原2GiB每进程守卫未触发，私有峰1874345984字节、工作集1949761536字节。5个新增重型真实RAW方法在原非输入桌面分别独立testhost执行完整方法，父host逐一校验唯一匹配Passed及exit0：[实际子host回执](evidence/tests/independent-raw02.json)。保留原方法名、条件、断言和授权输入，不提高门限、不强制GC。完整WPF已出TRX，不需要分组替代。Core115.7秒，私有峰847814656字节、工作集958611456字节；服务4/4。

Document1/1与全量DPI91/91原TRX均完成通过，但原守卫在根进程已退出、枚举children时抛NoSuchProcess，外层run.json真实保留exit1。该错误未计作测试断言失败，也没有改写原TRX、run或日志。仅补守卫精确自有根退出竞态，仍检查所有已登记后代与2GiB界限，其他异常不吞。独立新目录Document1/1、DPI91/91再次原样通过且exit0：[工具复验](evidence/tests/guard-race-recheck02.json)。工具补测不替换全量统计。轻量exit0/exit7也确认原退出码透传。

第一候选 `8bc42f85` 的全量WPF977.2秒触2GiB，未出完整TRX，[原始守卫](evidence/tests/full-wpf-interruption01.json)仍为stopped=true，私有峰2196135936字节、工作集2211086336字节；原工具未记录触线PID，所以保持未知。不能从最后console或文件创建顺序证明具体泄漏用例。五个完成工程与第二候选相比数据一致，第一候选未完成WPF不能虚构逐项差分；其余按[五工程原记录](evidence/tests/complete-five01.json)核对。

## 第二候选五档逻辑DPI

[106图](evidence/tests/dpi02-summary.json) · [主矩阵守卫](evidence/tests/dpi02-guard.json) · [175%八态](evidence/tests/dpi02-175.json) · [175守卫](evidence/tests/dpi02-175-guard.json) · [目视记录](evidence/tests/dpi02-review.json)。新生成106图、四档100/125/150/200矩阵及175八态，91合同通过。主矩阵1094.438秒、私有峰469364736字节；175八态124.031秒、私有峰420560896字节，均未触2GiB。所有取证进程退役、合成来源不变。五档工作台与175八态联系图已实际查看，未见明显布局退化。

保留17张启发式重叠提示，日历矩阵各9项。溢出、零尺寸、文字剪切、意外白面为0，不表示所有BlockingIssueCount为0。物理Windows缩放切换、跨屏和实体显示扫描未验证，元数据保持physicalDpiManuallyTested=false。原生普通EXE安全工作台图见[交付](11_RELEASE_RESULTS.md)。

第二轮矩阵安全保留在本轮工作树 `artifacts/current-run-visual-rc82-second`，见[备份回执](evidence/tests/dpi02-backup.json)。第一轮5445文件已经同工作树安全保留到current-run-visual-rc82-first，逐路径/长度/SHA完全一致，[备份回执](evidence/tests/dpi01-backup.json)。旧RC8工作树与主库未改动。
