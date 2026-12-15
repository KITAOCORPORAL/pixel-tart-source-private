param([Parameter(Mandatory)][string]$SourceCommit,[Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'; $Root=[IO.Path]::GetFullPath($Root)
$runner=Join-Path $PSScriptRoot '../../../rc6/evidence/run-release.ps1'
& $runner -Root $Root -SourceCommit $SourceCommit -Stage Build -SkipSupplements
if(!(Test-Path "$Root/candidate.json")){throw 'test manifest missing'}
$service='tests/PixelTart.SelectionApi.Tests/PixelTart.SelectionApi.Tests.csproj'
dotnet build $service -c Release --artifacts-path "$Root/build" -p:NuGetAudit=false -m:3 --nologo *> "$Root/PixelTart.SelectionApi.Tests.build.log"
if($LASTEXITCODE){throw 'server test build'}
$env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$Root/service/runtime"
New-Item -ItemType Directory "$Root/service/runtime"|Out-Null
dotnet test $service -c Release --artifacts-path "$Root/build" --no-build --nologo --logger 'trx;LogFileName=run.trx' --results-directory "$Root/service" *> "$Root/service/test.log"
Get-Content "$Root/service/test.log" -Tail 1
& $runner -Root $Root -SourceCommit $SourceCommit -Stage Run -SkipSupplements
