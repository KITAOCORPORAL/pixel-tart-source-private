param([Parameter(Mandatory)][string]$SourceCommit,[Parameter(Mandatory)][string]$TestRoot,
      [Parameter(Mandatory)][string]$Photo,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
$TestRoot=(Resolve-Path -LiteralPath $TestRoot).Path
$Output=[IO.Path]::GetFullPath($Output)
$candidate=Get-Content "$TestRoot/candidate.json" -Raw | ConvertFrom-Json
if((git rev-parse HEAD).Trim() -ne $SourceCommit -or $candidate.sourceCommit -ne $SourceCommit -or
    $candidate.customBuildConstants -or $candidate.configuration -ne 'Release' -or (Test-Path $Output)){
    throw 'Frozen Release, verified test build and a new output directory required'
}
$assembly=Join-Path $TestRoot 'build/bin/RAWSelectionAssistant.WpfTests/release/RAWSelectionAssistant.WpfTests.dll'
$bound=$false
foreach($binary in $candidate.binaryImages){
    $path=Join-Path $TestRoot $binary.path
    if((Get-FileHash $path).Hash -ne $binary.sha256){throw 'Wrong test binary'}
    if([IO.Path]::GetFullPath($path) -eq [IO.Path]::GetFullPath($assembly)){ $bound=$true }
}
$source='5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd'
if(!$bound -or (Get-FileHash -LiteralPath $Photo).Hash -ne $source){throw 'Authorized test copy of A550 required'}
$python=(Get-Command python.exe -CommandType Application)[0].Source
$dotnet=(Get-Command dotnet.exe -CommandType Application)[0].Source
$desk=Join-Path $repo 'docs/architecture/20261213/evidence/workbench/desktop.py'
$guard=Join-Path $PSScriptRoot 'guard82.py'
$vars=@{}
Get-ChildItem Env: | Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)|^(TMP|TEMP)$'} | ForEach-Object {$vars[$_.Name]=$_.Value}
try {
    Get-ChildItem Env: | Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'} | ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
    $env:KITAO_TEST_RESOURCE_ROOT=$repo
    $env:PIXEL_TART_ISOLATED_RUNTIME='1'
    $env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$Output/runtime"
    $env:TEMP=$env:TMP="$Output/temp"
    New-Item -ItemType Directory "$Output/temp","$Output/runtime","$Output/page"|Out-Null
    $env:KITAO_RC7_GRAPH_OUTPUT=Join-Path $Output 'page'
    $env:KITAO_RC7_GRAPH_PHOTO=Join-Path $Output 'sample.ARW'
    Copy-Item -LiteralPath $Photo -Destination $env:KITAO_RC7_GRAPH_PHOTO
    $filter='/TestCaseFilter:FullyQualifiedName~Rc7LinearGraphControlsTests.PhotographerCanCreateParallelLinearGraphAndRecoverItFromLockedGroup|FullyQualifiedName~Rc7LinearDetailTests.LocalExposureHasDifferentBeforeAndAfterInPhotoPageTilesAfterReopening'
    & $python -B $guard --receipt "$Output/guard.json" -- $python -B $desk --cwd $repo -- $dotnet vstest $assembly $filter '/Logger:trx;LogFileName=run.trx' "/ResultsDirectory:$Output" *> "$Output/launcher.log"
    if($LASTEXITCODE){throw 'Graph test failed; retain original results'}
    $trx=[xml](Get-Content "$Output/run.trx" -Raw)
    if($trx.TestRun.ResultSummary.Counters.passed -ne 2 -or $trx.TestRun.ResultSummary.Counters.total -ne 2){throw 'Incorrect graph test count'}
    if((Get-FileHash $env:KITAO_RC7_GRAPH_PHOTO).Hash -ne $source -or (Get-FileHash -LiteralPath $Photo).Hash -ne $source){throw 'Input changed'}
    $result=Get-Content "$Output/page/receipt.json" -Raw|ConvertFrom-Json
    if($result.sourceSha256 -ne $source -or $result.ProcessingVersion -ne 8 -or $result.groupDips -ne 38 -or !$result.undoRedo -or !$result.sessionReload -or !$result.stableAfterSwitch){throw 'Wrong graph state'}
    $captures=foreach($name in 'professional.png','simple.png'){
        [ordered]@{name=$name;sha256=(Get-FileHash "$Output/page/$name").Hash}
    }
    [ordered]@{sourceCommit=$SourceCommit;scope='Actual Release WPF product controls hosted by tests, not the standalone EXE. A550 professional mode, synthetic TIFF detail.';sourceUnchanged=$true;testSha=(Get-FileHash $assembly).Hash;trxSha=(Get-FileHash "$Output/run.trx").Hash;receipt=$result;captures=$captures;guard=(Get-Content "$Output/guard.json" -Raw|ConvertFrom-Json)}|ConvertTo-Json -Depth 14|Set-Content "$Output/summary.json" -Encoding utf8NoBOM
    Write-Output 'PASS: A550 graph and synthetic TIFF detail'
} finally {
    Get-ChildItem Env: | Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'}| ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
    foreach($pair in $vars.GetEnumerator()){[Environment]::SetEnvironmentVariable($pair.Key,$pair.Value)}
}
