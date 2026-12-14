param(
 [Parameter(Mandatory)][string]$ReleaseRoot,
 [Parameter(Mandatory)][string]$ToolsRoot,
 [Parameter(Mandatory)][string]$DpiReceipt,
 [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$ExpectedSource,
 [Parameter(Mandatory)][string]$Python,
 [Parameter(Mandatory)][string]$PythonPackages,
 [Parameter(Mandatory)][string]$PhotoA,
 [Parameter(Mandatory)][string]$PhotoB,
 [Parameter(Mandatory)][string]$InteractionBinaries
)
$ErrorActionPreference='Stop'

if(!(Test-Path -LiteralPath $DpiReceipt)){throw 'Final DPI run receipt not present; wait without launching UI'}
$dpi=Get-Content -LiteralPath $DpiReceipt -Raw|ConvertFrom-Json
if($dpi.sourceCommit -ne $ExpectedSource -or $dpi.project -ne 'RAWSelectionAssistant.DpiTests'){throw 'DPI receipt source/project mismatch'}
$repo=(git rev-parse --show-toplevel).Trim()
if(Get-Process testhost -ErrorAction SilentlyContinue){throw 'Other testhost remains active; keep the replay isolated'}
$release=[IO.Path]::GetFullPath($ReleaseRoot)
$manifest=Join-Path $release 'package.json'
$product=Join-Path $release 'unpacked/GuangJing-x64'
$package=Get-Content -LiteralPath $manifest -Raw|ConvertFrom-Json
if($package.sourceCommit -ne $ExpectedSource){throw 'Package source mismatch'}
$python=(Get-Command $Python -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$env:PYTHONPATH=$PythonPackages
[Environment]::SetEnvironmentVariable('GUANGJING_INTERACTION_VERIFY',$null)
[Environment]::SetEnvironmentVariable('GUANGJING_INTERACTION_SLIDER',$null)
$runner=Join-Path $repo 'docs/architecture/rc6/evidence/preview/run.ps1'
$verifier=Join-Path $repo 'docs/architecture/rc6/evidence/preview/verify.py'
function Replay([string]$mode,[string]$attempt){
 $case=Join-Path $release "stress-$mode-$attempt"
 $report=Join-Path $release "report-$mode-$attempt.json"
 $log=Join-Path $release "stress-$mode-$attempt.log"
 if((Test-Path $case) -or (Test-Path $report) -or (Test-Path $log)){throw 'Existing run must be preserved'}
 $env:GUANGJING_PREVIEW_TRACE=Join-Path $release "trace-$mode-$attempt"
 $runArgs=@{Case=$case;Product=$product;Manifest=$manifest;PhotoA=$PhotoA;PhotoB=$PhotoB;Python=$python}
 if($mode -eq 'arrows'){$runArgs.Arrows=$true}
 & $runner @runArgs *> $log
 $verifyArgs=@('-B',$verifier,$case,$manifest,$report)
 if($mode -eq 'arrows'){$verifyArgs+='--arrows'}
 & $python @verifyArgs | ForEach-Object { Write-Host $_ }
 if(!(Test-Path $report)){throw 'No original verifier receipt'}
 $receipt=Get-Content -LiteralPath $report -Raw|ConvertFrom-Json
 Write-Host "$mode $attempt finished: $($receipt.status)"
 return $receipt.status
}
$status=Replay 'arrows' 'final01'
if($status -ne 'PASS'){
 # A failed first run remains intact. One independently created second case is
 # reported alongside it; never replace the first or slow the original inputs.
 $null=Replay 'arrows' 'final02'
}
$null=Replay 'exposure' 'final01'
$toolRunner=Join-Path $PSScriptRoot 'run-tools.ps1'
& $toolRunner -Root $ToolsRoot -ReleaseRoot $release -ExpectedSource $ExpectedSource -Python $python -PythonPackages $PythonPackages -InteractionBinaries $InteractionBinaries
