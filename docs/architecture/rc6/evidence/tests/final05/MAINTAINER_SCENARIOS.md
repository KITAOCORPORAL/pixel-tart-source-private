# 第五包剩余WPF失败：摄影场景维护提示

只读补查第五包 `ab0c8983` 全量清单、RC5逐行历史及仓库测试源码；没有重跑产品/测试，也没有用本轮其它成功流程抵消这些FAIL。[第五全部失败](candidate-failures.tsv)、[RC5逐行对照](vs-rc5.tsv)是事实来源。

23项 `assertion-failure` **全部RC5 Failed→第五包Failed**。这说明问题并非本次新增回退，但不能证明它们都是环境问题、测试失效或产品安全。清单只给行为/像素/UI断言类别；下面“涉及”按实际测试步骤解释，不把方法名当成已经定位的失败语句。普通Release不含PDB，需保留原TRX错误和必要前置断言再定位，不能断言表中每一后续步骤都实际执行过。

| 摄影师场景 / 数量 | 具体失败用例（类.方法） | 已核实的条件、影响与下一步 |
|---|---|---|
| 保存后关闭重开，继续灯箱、胶片和策划 / 5 | `LightTableWorkflowTests.IndependentViewingTableAndFilmReopen`；`R54DevelopedStageTests.IndependentStageReopen`；`WorkspaceSaveRecoveryTests.IndependentProcessReopensRecoveredCanvasAndBothLibraryLeases`；`PlanningCanvasConsistencyTests.IndependentReopenPreservesPngWithoutReadingOfflineCanvasSources`；`R54HomeDesignFixTests.IndependentReopenRetainsSelectedToolsGraphAndPixels` | 源码均先读取上一阶段保存的回执，并要求记录PID与当前PID不同；同一testhost顺序执行会先在独立进程合同处失败，或前阶段未产回执而无法继续。这些不是“已证明重开丢图/丢色”。应在保留原断言的双进程准备→重开流程验证图像摘要、版本、离线快照与图库租约；在此之前，复杂灯箱/自定义节点布局的完整重开仍不能承诺。 |
| 广色域导入、蒙版混合、裁切与最终成片一致 / 4 | `R53DocumentColorTests.RgbCmsEmbeddedImportEditDisplayOutputProfileAndIndependentWicReadback`；`ColorStateAndProfilesRoundtripWithoutMigratingLegacyOrChangingAssignedCodes`；`NewBlendModePreviewMaskSaveReopenLosslessOutputAgrees`；`R53HomeSceneWorkspaceTests.RasterCropStraightenUndoReopenExportAndPrefixPixels` | 使用合成带ICC TIFF/PNG、实际CMS、WIC、配方、蒙版和导出像素比较；属于实质色彩/状态合同，不能直接扣作宿主噪声。需要先找第一条失败断言，区分导入/色域声明/新版本生成/重开/导出。第五包普通确认版TIFF复导通过，只覆盖其指定照片与配方，不证明所有ICC、混合及裁切组合通过。禁止因这些失败降低位深或放宽像素容差。 |
| 多版本选择、胶片双源、收藏及批量工具状态 / 4 | `InstantV3MultipleInputTests.SelectedSecondSourcePersistsRendersDirectExportsAndRejectsChangedSource`；`R3CommandLineReviewTests.BoundVariantSelectionAndSoloGroupsStayConsistent`；`R53CompletionTests.ResourceFavoritesRecentsScopeToggleAndSharedLayerControlsPersist`；`ColorToolsFilmWorkflowTests.WideToolsMaskUndoVariantResourceDraftFilmAndPublishing` | 前者使用可控解码器/合成输入，检查第二来源参数保存、输出、来源更改拒绝及预算归还；其余涉及真实命令绑定、当前变体、solo/资源/蒙版状态。组合测试早处失败会阻止后段，不能称其所有功能已坏，也不能将“能选照片”替代版本/双源一致性。修复应覆盖身份及配方不串片，保留来源改变拒绝断言。 |
| 选片时照片空间、胶片条收起及侧栏尺寸 / 3 | `EveningFeedbackWpfTests.FilmstripKeepsCompactHeightAndCollapseReturnsSpaceToMainImage`；`EmbeddedAssetLibraryWpfTests.RealSplitterDragKeepsSideWidthBindingsAndCollapseRestoresTheDraggedWidths`；`R3CommandLineReviewTests.PanelLayoutRoundTripsWithoutChangingImageDefinitions` | 涉及实际WPF布局/拖动/尺寸绑定和面板布局重开，不是只查文案。窗口是否Show、Arrange/Dispatcher时序及恢复设置影响可观测几何，须核对后才能断为可见产品缺陷。RC5 splitter独立新testhost曾通过，但当时全量仍失败；不能拿历史孤立PASS冲掉第五全量FAIL。本轮106张DPI合同通过也不覆盖真实拖动及布局保存的每个动作。 |
| 客户交付前能否理解提示、找到正确命令 / 7 | `PlanningSummaryCanvasSnapshotTests.MissingCorruptUnsupportedAndOverBudgetSnapshotsHavePlaceholdersAndWarnings`；`Version230Rc3RuntimeUiTests.RuntimeDialogs_AreThemedAndNoDirectMessageBoxRemains`；`StudioLocalizationTests.ProductXamlLiteralsAndResourcesHaveThreeLanguageCoverage`；`R3CommandLineReviewTests.NewControlsResolveProductionCommandsWithoutOpeningWindows`；`ProductLanguageLeakTests.RuntimeStatusAndErrorMessages_ContainNoPrimaryUiLeaks`；`AssetLibraryButtonReadabilityContractTests.EveryAssetLibraryButtonUsesOneExplicitCanonicalRole`；`UXSimplificationRegressionTests.CompressionUsesTheSharedTaskAndFileConflictLanguage` | 此组同时含缺/坏/超预算快照的实际占位与警告、按钮Command非空及绑定状态检查，以及文字/主题/样式合同。不能一概称纯审美或全部真实业务失败。按现行产品规范逐条确认文本/样式断言是否有效；先保住损坏快照可解释、复制/覆盖提示明确、命令可达，不通过删除有效断言消除红项。 |

## 其它前提与未证明部分

- 第五WPF另外18项是同AppDomain重复创建Application，17项缺显式隔离输出根、17项缺授权输入/家用清单。它们说明本次前提不足，**不是对应产品通过**；不应为测试读入未授权照片或写用户主库。正确独立进程、独立数据根及明确授权输入就绪后再验，当前维持FAIL。
- Scene空引用已有仓库取证：普通Release研究门禁关闭、测试仍读取未生成Scene对象。保留诊断功能断言，同时遵守Release门禁；不能擅自开放研究工具。详情见[此前空引用审计](../final03/null-reference-audit.md)。
- 本轮相对RC5的复杂蒙版预算与临时文件占用两条新增失败见[new-failures.tsv](new-failures.tsv)。后续各三次独立补验由发行报告单列，本文未重复运行、未将它们计入上述23，也不覆盖原全量FAIL。
- RC5共有85个WPF失败，分进程隔离后仍67个失败；历史隔离能揭示共享宿主影响，不能由此推断第五23项都源于宿主。当前第五WPF80失败/66未运行的总数不因本帮助文档改变。

维护优先顺序：先精确定位颜色/版本/保存第一失败点和必要前置条件，再修实际可见流程及独立重开；文本/绑定合同应核对现行规范后修正产品或有证据地更新测试，不能用类别名称自动豁免。真实商业拍摄前仍应保留原件及工程备份，使用已经单独验过的确认版交付配方，避免将未验组合一次性批量套用到唯一工程。
