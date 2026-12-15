param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Artifacts,[Parameter(Mandatory)][string]$RawA,[Parameter(Mandatory)][string]$RawB,[Parameter(Mandatory)][string]$SourceCommit)
$ErrorActionPreference='Stop'; $repo=(git rev-parse --show-toplevel).Trim()
if((git rev-parse HEAD).Trim() -ne $SourceCommit -or (git status --porcelain -- src tests)){throw 'Use frozen sources'}
if(Test-Path -LiteralPath $Root){throw 'Use a new empty run root'}
$Root=[IO.Path]::GetFullPath($Root);$capture=Join-Path $Root 'capture'; $local=Join-Path $Root 'local'
New-Item -ItemType Directory -Path $Root,"$Root/temp",$capture,$local |Out-Null
$env:TEMP=$env:TMP="$Root/temp"; $env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$capture/runtime";$env:KITAO_TEST_RESOURCE_ROOT=$repo
$python=(Get-Command python.exe -CommandType Application)[0].Source
$desk=Join-Path $repo 'docs/architecture/20261213/evidence/workbench/desktop.py'
# Stream fresh disposable copies to reproduce the times of a single transfer session.
# Camera metadata and authorized originals are never changed. This does not simulate a real shutter.
foreach($pair in @(@($RawA,"$local/1.ARW"),@($RawB,"$local/2.ARW"))){
 $inputFile=[IO.File]::OpenRead($pair[0]);try{$outputFile=[IO.File]::Open($pair[1],[IO.FileMode]::CreateNew);try{$inputFile.CopyTo($outputFile)}finally{$outputFile.Dispose()}}finally{$inputFile.Dispose()}
 if((Get-FileHash $pair[0]).Hash -ne (Get-FileHash $pair[1]).Hash){throw 'Fixture digest mismatch'}
}
& dotnet build "$PSScriptRoot/tether/Psylos1Study.csproj" -c Release --artifacts-path "$Root/build" -p:NuGetAudit=false -m:3 --nologo *> "$Root/build.log"
if($LASTEXITCODE){throw 'Replay build failed'}
$exe=@(Get-ChildItem "$Root/build/bin/Psylos1Study" -Recurse -Filter 'Psylos1Study.exe');if($exe.Count -ne 1){throw 'Missing native study host'}
foreach($phase in 1,2){
 & $python $desk --cwd $repo -- $exe[0].FullName "$phase" $capture "$local/1.ARW" "$local/2.ARW" *> "$Root/phase$phase.log"
 if($LASTEXITCODE -or !(Test-Path "$capture/phase$phase.json")){throw "Review monitoring phase $phase"}
}
$run=Get-Content "$capture/handoff.json" -Raw|ConvertFrom-Json
[ordered]@{projectId=$run.ProjectId; paths=@($run.arrivals|Where-Object {$_.Source.EndsWith('.jpg')}|ForEach-Object {$_.Source})} |ConvertTo-Json -Depth 4|Set-Content "$Root/input.private.json" -Encoding utf8
& "$PSScriptRoot/client/run-http.ps1" -Artifacts $Artifacts -Output "$Root/customer" -InputManifest "$Root/input.private.json"
$out="$Root/studio"; & "$PSScriptRoot/prepare-studio.ps1" -SourceRun $capture -Selection "$Root/customer/selected-handoff.private.json" -Destination $out
$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$out/runtime";$env:KITAO_RC8_STUDIO_CASE=$out
$arguments=@('test',"$repo/tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj",'-c','Release','--artifacts-path',$Artifacts,'--no-build','--nologo','--logger','trx;LogFileName=run.trx','--results-directory',$out,'--filter','FullyQualifiedName~Rc8StudioOutputTests');$encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress -InputObject $arguments)))
& $python $desk --cwd $repo -- $python "$repo/docs/architecture/rc5/evidence/tests/invoke_test.py" --arguments-base64 $encoded --log "$out/test.log"
if($LASTEXITCODE -or !(Test-Path "$out/results.json")){throw 'Studio verification failed'}
[ordered]@{sourceCommit=$SourceCommit;scope='Isolated production components, two transfer sessions and separate client/studio processes. Local controlled service, no physical camera or email send.';capture=(Get-Content "$capture/phase2.json" -Raw|ConvertFrom-Json);client=(Get-Content "$Root/customer/summary.json" -Raw|ConvertFrom-Json);studio=(Get-Content "$out/results.json" -Raw|ConvertFrom-Json);customerTRX=(Get-FileHash "$Root/customer/run.trx").Hash;studioTRX=(Get-FileHash "$out/run.trx").Hash} |ConvertTo-Json -Depth 10 |Set-Content "$Root/summary.json" -Encoding utf8NoBOM
