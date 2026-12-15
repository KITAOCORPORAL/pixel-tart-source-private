# RC8 逻辑 DPI 验收

## 最终第五冻结

**PASS，限定逻辑DPI与现有合同。** 候选 `311c220b0759be854390d9c27ddaf1a89dfbf982`，先核对src/tests/tools干净及空白gate，再发布独立UiReview。0错误、4条既有警告。新生成[106图](evidence/client/dpi05-summary.json)和[91项断言](evidence/client/dpi05-tests.json)全部通过，0失败、0跳过。四档各8状态、6分辨率、12产品主图及其余场景完整，所有图像/元数据摘要、逐进程退出及合成原片不变核验通过。没有拼接前四次图片。

[最终175%八态](evidence/client/dpi05-175.json)8/8通过，使用同一批12合成JPEG，0来源变化，所有自有取证进程已退出。生命周期按106工具清理取证宿主，不冒充普通产品正常关窗。原17张启发式重叠提示保留，日历四档及175%各9条；溢出、零尺寸、文字裁剪及意外白面均0。已实际查看本次四档工作台与175八态联系图，无明显布局退化。产品照片、原生普通窗口和物理显示手测以独立验收为准，不能用这106图替代。

最终门禁保留 `artifacts/current-run-visual/current-run-visual-evidence.json` 及全部文件，不搬动。前四次分别保全5445、5444、5443、5443文件，逐路径、长度、SHA一致，0差异，原清单不改写。历史清单的绝对路径应按各自备份目录相对位置映射查看，不能按原路径误读成最终一轮。

**UNVERIFIED**：物理100/125/150/175/200%缩放切换、跨屏拖动及显示器扫描时间。所有元数据继续 `physicalDpiManuallyTested=false`，不宣称整机全部交互通过。

## 第四冻结，历史保留

候选 `dc96b27c1fdcc46e85fe0760115880e63cee28fe`，[106主图](evidence/client/dpi04-summary.json)、[91项DPI](evidence/client/dpi04-tests.json)及[175%八态](evidence/client/dpi04-175.json)全通过。UiReview独立自包含发布0错误4既有警告，所有图像和元数据摘要、组件身份、进程退出与12张合成原片不变检查通过。四档工作台和175八态联系图已实际查看，无明显布局退化。保留17张启发式重叠提示，日历逻辑DPI各9项，overflow/zero/text/white仍0，不能表述所有BlockingIssueCount为0。

第四候选在全量清理时 `assets.db` 被占用，另行核查证实连接已打开后收到取消时仍可能返回连接。相应连接释放与取消契约随后修复，本DPI只保留第四候选历史。全仓DPI与175全部退出后，[5443文件](evidence/client/dpi04-backup.json)已保全至 `artifacts/current-run-visual-rc8-fourth`，逐路径/长度/SHA回读0差异，前三轮目录不动。第五冻结以空gate重新生成，不复用本轮图像。

## 第三冻结，历史保留

候选 `95197d45c389fa1646640fc3bdf62864ac3637ac`。独立UiReview发布0错误4既有警告，[106主图](evidence/client/dpi03-summary.json)和[91项DPI合同](evidence/client/dpi03-tests.json)全通过；[175%八态](evidence/client/dpi03-175.json)也全通过。逐图摘要、组件来源、进程退出及合成原片不变检查完整。保留17张启发式重叠提示，日历各逻辑DPI仍9项，overflow/zero/text/white均0。实际查看本次四档工作台和175八态联系图，无明显布局退化。普通工作台关窗和实体显示DPI仍需独立验收。

第三候选全仓另发现真实资源字典环境下检查器宽度被360 DIP上限截断，与已保存414 DIP不符；随后作最小布局修复，因此本轮证据只保留历史。全仓DPI与175全部退出后，[5443文件](evidence/client/dpi03-backup.json)已保全至 `artifacts/current-run-visual-rc8-third`，逐路径/长度/SHA回读0差异，第一和第二备份保留。待第四冻结以空gate新生成，不用本轮图像冒充最终布局修复后的图像。

## 第二冻结，历史保留

**PASS，限定逻辑DPI与现有合同。** 历史候选 `894aef8a29b983bef6a182fa30e0b476027dbc85`，先核对src/tests/tools干净及空白gate，再发布独立UiReview。0错误、4条既有警告。新生成[106图](evidence/client/dpi02-summary.json)和[91项断言](evidence/client/dpi02-tests.json)全部通过，0失败、0跳过。四档各8状态、6分辨率、12产品主图及其余场景完整，所有图像/元数据摘要、逐进程退出及合成原片不变核验通过。没有拼接第一次图片。

[最终175%八态](evidence/client/dpi02-175.json)8/8通过，使用同一批12合成JPEG，0来源变化，所有自有取证进程已退出。生命周期按106工具清理取证宿主，不冒充普通产品正常关窗。原17张启发式重叠提示保留，日历四档及175%各9条；溢出、零尺寸、文字裁剪及意外白面均0。已实际查看本次四档工作台与175八态联系图，无明显布局退化。产品照片、原生普通窗口和物理显示手测以主线独立验收为准，不能用这106图替代。

第二轮[5444文件已保全](evidence/client/dpi02-backup.json)到 `artifacts/current-run-visual-rc8-second`，0差异，原清单不变。第一冻结已在全仓DPI退出后[保全5445文件](evidence/client/dpi01-backup.json)，逐路径、长度、SHA一致，0差异，原清单不改写。第一次的绝对路径应按相对位置映射到 `artifacts/current-run-visual-rc8-first`，不能按原路径误读成最终一轮。

**UNVERIFIED**：物理100/125/150/175/200%缩放切换、跨屏拖动及显示器扫描时间。所有元数据继续 `physicalDpiManuallyTested=false`，不宣称整机全部交互通过。

## 第一冻结，历史保留

源码 `fa2c68c5842abdeaf9f9434e259c555b4e363504`。独立 `UiReviewBuild` / `WholeAppDiagnosticBuild` Windows x64自包含构建0错误、4条既有警告，与普通发行包分开。通过私有非输入桌面运行当前产品106状态生产器，每张一个进程、独立数据根，只读合成JPEG输入，没有使用浏览器、WebView、CDP或Computer Use。

[106图摘要](evidence/client/dpi01-summary.json)核对每张图及元数据SHA、32张100/125/150/200矩阵、6种分辨率、每进程已退出、输入原件不变。[原91项合同](evidence/client/dpi01-tests.json)全部通过，0失败、0跳过。原清单保留在本轮工作树 `artifacts/current-run-visual`，本地UiReview组件与日志在外置 `artifacts/gj-rc8/dpi01`。

[175%八态](evidence/client/dpi01-175.json)也已单独新生成并逐项校验。前两次补充脚本错误要求取证宿主正常退出，MainWindow虽生成通过图但没有自行退进程，原始回执保留；第三次按106生产器相同的自有进程生命周期清理后8/8完成。不把取证进程被清理记成普通工作台关闭通过，不改产品布局或有效测试断言。

实际查看四档工作台联系图及175%八态联系图，日历编辑面板、素材库网格、筛选、右键菜单、大图、灵感集合与最近库菜单均可见，无明显布局退化。原始106中17张启发式重叠提示保留，日历嵌套/浮层并未被删掉。溢出、零尺寸、文本裁剪和意外白面为0。此处PASS限当前合同，不能写成所有 `BlockingIssueCount` 为0。

**PARTIAL**。物理Windows缩放切换、跨屏拖动和真实显示扫描均未验证，离屏RenderTargetBitmap并非普通桌面截图。第一冻结后来因客户结果刷新通用provider兼容性修复被后续候选替代，不作为最终包DPI结论。后续应在最终源码新建独立证据，保全本次清单/截图/哈希。
