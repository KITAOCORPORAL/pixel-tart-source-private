param([Parameter(Mandatory)][string]$SourceCommit,[Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$PsutilDirectory,[string]$RawA330,[string]$RawA550,[switch]$DetailedTrace)
$ErrorActionPreference='Stop';$Root=[IO.Path]::GetFullPath($Root)
if(!(Test-Path -LiteralPath (Join-Path $PsutilDirectory 'psutil'))){throw 'Explicit existing psutil dependency required'}
$env:PYTHONPATH=$PsutilDirectory
$runner=Join-Path $PSScriptRoot 'run-release82.ps1'
& $runner -Root $Root -SourceCommit $SourceCommit -Stage Build -SkipSupplements
if(!(Test-Path "$Root/candidate.json")){throw 'test manifest missing'}
$service='tests/PixelTart.SelectionApi.Tests/PixelTart.SelectionApi.Tests.csproj'
dotnet build $service -c Release --artifacts-path "$Root/build" -p:NuGetAudit=false -m:3 --nologo *> "$Root/PixelTart.SelectionApi.Tests.build.log"
if($LASTEXITCODE){throw 'server test build'}
$env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$Root/service/runtime"
New-Item -ItemType Directory "$Root/service/runtime"|Out-Null
$python=@(Get-Command python.exe -CommandType Application)[0].Source
$dotnet=@(Get-Command dotnet -CommandType Application)[0].Source
$watch=[Diagnostics.Stopwatch]::StartNew()
$traceArgs=if($DetailedTrace){@('-B',(Join-Path $PSScriptRoot 'observe82.py'),'--trace',"$Root/service/process-samples.jsonl",'--',$python)}else{@()}
$consoleArgs=if($DetailedTrace){@('--logger','console;verbosity=detailed')}else{@()}
& $python @traceArgs -B (Join-Path $PSScriptRoot 'guard82.py') --receipt "$Root/service/guard.json" -- $dotnet test $service -c Release --artifacts-path "$Root/build" --no-build --nologo --logger 'trx;LogFileName=run.trx' --results-directory "$Root/service" @consoleArgs *> "$Root/service/test.log"
$code=$LASTEXITCODE
[ordered]@{project='PixelTart.SelectionApi.Tests';sourceCommit=$SourceCommit;filter='';exitCode=$code;seconds=$watch.Elapsed.TotalSeconds}|ConvertTo-Json|Set-Content "$Root/service/run.json" -Encoding utf8NoBOM
& $runner -Root $Root -SourceCommit $SourceCommit -Stage Run -SkipSupplements -RawA330 $RawA330 -RawA550 $RawA550 -DetailedTrace:$DetailedTrace
