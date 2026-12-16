# 全量、DPI及历史失败比较

当前候选 `53116ee796790196144caf9aaa2bf6d52457c623`。**FAIL：完整六工程4240项，4051通过、88失败、101未执行；服务另4/4。** 这是同一普通Release、无过滤全量TRX结果。第一候选WPF2GiB停止记录保留，未用补测或新包覆盖历史失败。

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
