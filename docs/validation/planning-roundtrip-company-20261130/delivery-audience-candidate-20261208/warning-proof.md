# 15 区汇总 Word 的画布警告

基线 `6b77bb29d3ad8c18c92b0ca1100bdbe002be921d` 的测试报预期 4、实际 8。在独立临时目录从该提交重新编译并复现。解包真实生成的 `word/document.xml`，再用光镜的 Word 导入器重开并分页。第 3 页「15 文档内容」的各快照版本旁各出现一条完整原因：「未保存PNG预览」「PNG编码已损坏」「保存的预览不是支持的PNG」「快照超过单图4194304像素预算」。同页底部「导出警告（保留原资料，不替换源文件）」又逐字列出同样四条。导出结果对象计四项，用户读到八段实际文字。[基线 Word](warning-evidence/warnings-before.docx) · [基线第 3 页](warning-evidence/warnings-before-page-3.png)

候选保留各处的版本 ID、完整原因及「未读取当前画布、源照片或其他版本替代」。文末保留同一标题，四条都能在正文定位时只显示「共 4 项，详情见正文对应位置。」。混合样例中，损坏固定快照仍在该快照处，找不到正文插入位置的图片仍在文末给出 ID 和原因。此时文末显示「共 2 项。其中 1 项见正文对应位置，其余 1 项如下。」。合计数仍供导出结果与完成提示使用。[候选四条 Word](warning-evidence/warnings-after.docx) · [候选第 3 页](warning-evidence/warnings-after-page-3.png) · [混合样例 Word](warning-evidence/warnings-mixed.docx)

原生「更多 → 导出15区汇总 DOCX」先生成 WPF 预览。已知缺失位置仍在该处提示。固定快照保持延迟读取，预览说明「固定画布快照在生成 Word 时载入并校验；无法读取时会在文件原位置标明原因。」。回归走了此入口的真实 WPF 处理器与导出按钮，测试对话框只提供隔离输出路径。两张第 3 页实图均来自生成后的 DOCX 重开渲染。现场普通 EXE、Microsoft Word 和 WPS 的分页本项未测。

[`PlanningSummaryDocument`](../../../../src/RAWSelectionAssistant/Services/PlanningSummaryDocument.cs)记录需在文末给出全文的无位置警告，[`PlanningDocxAdapter`](../../../../src/RAWSelectionAssistant/Services/PlanningDocxAdapter.cs)只对 15 区汇总的尾部标记使用新规则。固定 PNG 的验证、延迟解码、导出失败时对原文件的保护沿用既有处理。团队 Word、原生摄影提案 Word 和 PDF 的生成器不受此路径影响。旧 Word 会保留生成时的正文，重新导出才使用新文末样式。

## 复跑

在独立候选工作树根目录执行。`$sdk` 指向 Windows SDK 10.0.302 的 `dotnet.exe`。

```powershell
$sdk = 'D:\AI AGENT/.dotnet/dotnet.exe'
$out = Join-Path $env:TEMP ('light-summary-' + [guid]::NewGuid().ToString('N'))
$env:DOTNET_ROOT = (Resolve-Path (Split-Path -Parent $sdk)).Path
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$env:KITAO_SUMMARY_CANVAS_ROOT = Join-Path $out 'canvas'
New-Item -ItemType Directory -Path $env:KITAO_SUMMARY_CANVAS_ROOT | Out-Null
$filter = 'FullyQualifiedName~PlanningSummaryExportTests|FullyQualifiedName~PlanningSummaryImageExportTests|FullyQualifiedName~PlanningSummaryCanvasSnapshotTests|FullyQualifiedName~PlanningDocxKeepNextTests|FullyQualifiedName~PlanningDocxAtomicReplacementTests'
& $sdk test tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj -c Release `
    -p:PlanningReviewPilot=true -p:NuGetAudit=false -p:UseArtifactsOutput=true `
    "-p:ArtifactsPath=$out/artifacts" --filter $filter --logger 'console;verbosity=normal' --verbosity quiet
```

候选退出码 `0`，24 项全部通过。原失败用例逐条核对四个版本 ID、原位原因与文末的精确段落。另有一条 WPF 入口到 Word 重开的检查，和一条原位问题、无位置问题混合后仍各出现一次的检查。[聚焦断言](../../../../tests/RAWSelectionAssistant.WpfTests/PlanningSummaryCanvasSnapshotTests.cs)

| Word 文件 | SHA-256 |
| --- | --- |
| 基线四条 | `3993c92567f687a8845ec068c4ecb58e18759a856388dbdbae90056c7fce58f8` |
| 候选四条 | `8553dce7f3ef9a7f6c363f30704e3cd635b1300f6fea0200d0840f636f89e85e` |
| 候选混合 | `4a8d93890e6f7cdc70b218005a12b26078b943faf4d9a02000dc872d8a21d33c` |
