param([Parameter(Mandatory)][string]$Artifacts,[Parameter(Mandatory)][string]$Output,[string]$InputManifest='',[string]$Release='')
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
$Artifacts=(Resolve-Path -LiteralPath $Artifacts).Path
$Output=[IO.Path]::GetFullPath($Output)
if(Test-Path -LiteralPath $Output){throw 'Use a fresh output directory'}
$assembly=Join-Path $Artifacts 'bin/RAWSelectionAssistant.WpfTests/release/RAWSelectionAssistant.WpfTests.dll'
$server=Join-Path $Artifacts 'bin/PixelTart.SelectionApi.Server/release/PixelTart.SelectionApi.Server.exe'
$binding='Release test assembly and server from the indicated build output'
if($Release){
 $Release=(Resolve-Path -LiteralPath $Release).Path
 $server=Join-Path $Release 'unpacked/service/PixelTart.SelectionApi.Server.exe'
 $package=Get-Content -LiteralPath (Join-Path $Release 'package.log') -Raw|ConvertFrom-Json
 $verified=Get-Content -LiteralPath (Join-Path $Release 'verified.json') -Raw|ConvertFrom-Json
 $commit=(git rev-parse HEAD).Trim()
 if($commit -cne $package.sourceCommit -or $commit -cne $verified.sourceCommit -or $verified.archiveSha256 -ne $package.sha256 -or $verified.extraOrMissingFiles -ne 0 -or
    (git status --porcelain -- src tests) -or (Get-Item -LiteralPath $server).VersionInfo.ProductVersion -cne "2.3.0+$commit" -or (Get-FileHash -LiteralPath $server).Hash -ne $package.serviceSha256){throw 'Use the matching verified release and frozen source'}
 $binding="Packaged win-x64 $($commit.Substring(0,8)) server, local Release WPF test assembly"
}
if(!(Test-Path -LiteralPath $assembly) -or !(Test-Path -LiteralPath $server)){throw 'Build WPF tests and SelectionApi.Server into the same artifacts root first'}
$original=@{}
Get-ChildItem Env: |Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)|^(TMP|TEMP)$'}|ForEach-Object {$original[$_.Name]=$_.Value}
try{
 New-Item -ItemType Directory -Path $Output,"$Output/temp","$Output/runtime"|Out-Null
 $env:KITAO_TEST_RESOURCE_ROOT=$repo;$env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$Output/runtime";$env:TEMP=$env:TMP="$Output/temp"
 $env:KITAO_RC8_SELECTION_HANDOFF="$Output/selected-handoff.private.json";
 $env:KITAO_RC8_SELECTION_SERVER=$server;$env:KITAO_RC8_SELECTION_EVIDENCE="$Output/summary.json"
 if($InputManifest){$env:KITAO_RC8_SELECTION_INPUT=(Resolve-Path -LiteralPath $InputManifest).Path}else{Remove-Item Env:KITAO_RC8_SELECTION_INPUT -ErrorAction SilentlyContinue}
 $args=@('test',"$repo/tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj",'-c','Release','--artifacts-path',$Artifacts,'--no-build','--nologo','--logger','trx;LogFileName=run.trx','--results-directory',$Output,'--filter','FullyQualifiedName~Rc8SelectionHttpWorkflowTests')
 $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress -InputObject $args)))
 $python=@(Get-Command python.exe -CommandType Application)[0].Source
 & $python "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" --cwd $repo -- $python "$repo/docs/architecture/rc5/evidence/tests/invoke_test.py" --arguments-base64 $encoded --log "$Output/test.log" *> "$Output/launcher.log"
 if($LASTEXITCODE){throw 'HTTP desktop component acceptance failed; preserve the complete local logs'}
 $trx=[xml](Get-Content "$Output/run.trx" -Raw)
 if($trx.TestRun.ResultSummary.Counters.passed -ne '1' -or $trx.TestRun.ResultSummary.Counters.total -ne '1'){throw 'Expected one passed test'}
 [ordered]@{scope='Real HTTP service and desktop component acceptance on private desktop; not native-menu or phone acceptance';checkoutAtReplay=(git rev-parse HEAD).Trim();productOrTestsDirty=[bool](git status --porcelain -- src tests);sourceBinding=$binding;testSha256=(Get-FileHash $assembly).Hash;serverSha256=(Get-FileHash $server).Hash;trxSha256=(Get-FileHash "$Output/run.trx").Hash;result=(Get-Content "$Output/summary.json" -Raw|ConvertFrom-Json)}|ConvertTo-Json -Depth 8|Set-Content "$Output/receipt.json" -Encoding utf8NoBOM
 Write-Output 'PASS: source-bound component HTTP selection workflow'
}finally{
 Get-ChildItem Env: |Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'}|ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
 foreach($p in $original.GetEnumerator()){[Environment]::SetEnvironmentVariable($p.Key,$p.Value)}
}
