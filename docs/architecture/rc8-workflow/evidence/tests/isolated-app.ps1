param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$TestRoot,[Parameter(Mandatory)][string]$SourceCommit)
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
$TestRoot=(Resolve-Path -LiteralPath $TestRoot).Path
$Root=[IO.Path]::GetFullPath($Root)
$receipt=Get-Content "$TestRoot/candidate.json" -Raw | ConvertFrom-Json
if((Test-Path $Root) -or $receipt.sourceCommit -ne $SourceCommit -or (git rev-parse HEAD).Trim() -ne $SourceCommit -or (git status --porcelain -- src tests)){throw 'Use the frozen source, existing test binaries, and a fresh root'}
foreach($image in $receipt.binaryImages){if((Get-FileHash -LiteralPath (Join-Path $TestRoot $image.path)).Hash -ne $image.sha256){throw 'Wrong test binary'}}
$python=(Get-Command python.exe -CommandType Application)[0].Source
$desk=Join-Path $repo 'docs/architecture/20261213/evidence/workbench/desktop.py'
$runner=Join-Path $repo 'docs/architecture/rc5/evidence/tests/invoke_test.py'
$original=@{}
Get-ChildItem Env: | Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)|^(TMP|TEMP)$'} | ForEach-Object {$original[$_.Name]=$_.Value}
$groups=[ordered]@{
    company=@('CompleteAppCreateMixedCanvasSaveAndInsertFixedSnapshot','IndependentCompleteAppReopenEditAndManuallyUpdateSnapshot','ThirdCompleteAppReopenKeepsBothSnapshotIdentitiesAndLayerStates','BusyLibraryReportsInlineAndPreservesCurrentCanvas','LinkedBookingContinuePlanningClosesSavedOverlayAndKeepsProjectIdentity')
    favorite=@('Phase1FavoriteViaVisibleMaterialShelf','Phase2RestartFilterFavoriteAddAndSave','Phase3ReopenProjectExportAlphaAndUnfavorite')
    confirmed=@('CustomerConfirmedRenderTests')
    inspector=@('AssetLibraryProductRelationEndToEndTests','RealSplitterDragKeepsSideWidthBindingsAndCollapseRestoresTheDraggedWidths')
}
try {
    $results=foreach($group in $groups.GetEnumerator()) {
        Get-ChildItem Env: | Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'} | ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
        $case=Join-Path $Root $group.Key
        $env:KITAO_TEST_RESOURCE_ROOT=$repo
        $env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$case/runtime";$env:TEMP=$env:TMP="$case/temp"
        New-Item -ItemType Directory -Path "$case/runtime","$case/temp","$case/outputs" | Out-Null
        if($group.Key -eq 'company'){$env:KITAO_COMPANY_WORKFLOW_ROOT="$case/outputs"}
        if($group.Key -eq 'favorite'){$env:KITAO_FAVORITES_ACCEPTANCE_ROOT="$case/outputs"}
        foreach($method in $group.Value) {
            $out="$case/$method";New-Item -ItemType Directory -Path $out | Out-Null
            $selection=if($group.Key -eq 'company'){"FullyQualifiedName=RAWSelectionAssistant.WpfTests.CompanyCanvasWorkflowTests.$method"}elseif($group.Key -eq 'favorite'){"FullyQualifiedName=RAWSelectionAssistant.WpfTests.CanvasFavoriteAppAcceptanceTests.$method"}else{"FullyQualifiedName~$method"}
            $testArgs=@('test',"$repo/tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj",'-c','Release','--artifacts-path',"$TestRoot/build",'--no-build','--nologo','--logger','trx;LogFileName=run.trx','--results-directory',$out,'--filter',$selection)
            $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress -InputObject $testArgs)))
            & $python $desk --cwd $repo -- $python $runner --arguments-base64 $encoded --log "$out/test.log" *> "$out/launcher.log"
            $exitCode=$LASTEXITCODE
            if(!(Test-Path "$out/run.trx")){throw 'Missing test evidence'}
            $trx=[xml](Get-Content "$out/run.trx" -Raw);$c=$trx.TestRun.ResultSummary.Counters
            if([int]$c.total -le 0){throw 'No tests found'}
            Write-Host "$method $($c.passed)/$($c.total)"
            [ordered]@{group=$group.Key;method=$method;exitCode=$exitCode;passed=[int]$c.passed;failed=[int]$c.failed;total=[int]$c.total;trxSha256=(Get-FileHash "$out/run.trx").Hash}
        }
    }
    [ordered]@{sourceCommit=$SourceCommit;scope='Separate Release test hosts. Company and Favorite run the WPF App in distinct processes. Does not replace the full run or prove the complete PSYLOS1 menu path.';results=$results}|ConvertTo-Json -Depth 6 | Set-Content "$Root/results.json" -Encoding utf8NoBOM
} finally {
    Get-ChildItem Env: | Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'} | ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
    foreach($pair in $original.GetEnumerator()){[Environment]::SetEnvironmentVariable($pair.Key,$pair.Value)}
}
