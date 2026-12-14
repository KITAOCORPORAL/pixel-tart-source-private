param(
 [Parameter(Mandatory)][string]$Root,
 [Parameter(Mandatory)][string]$Python,
 [Parameter(Mandatory)][string]$PythonPackages,
 [Parameter(Mandatory)][string]$InteractionBinaries,
 [Parameter(Mandatory)][string]$ReleaseRoot,
 [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$ExpectedSource
)
$ErrorActionPreference='Stop'
$py=(Get-Command $Python -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
$env:PYTHONPATH=$PythonPackages
$seed=Join-Path $ReleaseRoot 'stress-arrows-final01'
$product=Join-Path $ReleaseRoot 'unpacked/GuangJing-x64/KitaoPhotoSelector.exe'
$tools=$InteractionBinaries
$repo=(git rev-parse --show-toplevel).Trim()
$manifest=Get-Content (Join-Path $ReleaseRoot 'package.json') -Raw|ConvertFrom-Json
if($manifest.sourceCommit -ne $ExpectedSource){throw 'Unexpected final source'}
foreach($name in 'KitaoPhotoSelector.exe','KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll','PixelTart.Modules.AssetLibrary.dll'){
 if((Get-FileHash (Join-Path (Split-Path $product) $name)).Hash.ToLowerInvariant() -ne $manifest.files.("GuangJing-x64/"+$name).sha256){throw 'Changed final product'}
}
[Environment]::SetEnvironmentVariable('GUANGJING_INTERACTION_VERIFY',$null)
foreach($case in @(@('temperature','CompactStudioSlider-WhiteBalance-temperature'),@('highlights','CompactStudioSlider-BasicTone-highlights'),@('shadows','CompactStudioSlider-BasicTone-shadows'))){
 $target="$Root/$($case[0])"
 if(Test-Path $target){throw 'Use new isolated tool root'}
 New-Item -ItemType Directory "$target/runtime-temp" -Force|Out-Null
 Copy-Item "$seed/runtime" "$target/runtime" -Recurse
 Copy-Item "$seed/runtime-local" "$target/runtime-local" -Recurse
 Copy-Item "$seed/project.ptstudio.json" "$target/project.ptstudio.json"
 $env:GUANGJING_INTERACTION_SLIDER=$case[1]
 $env:GUANGJING_PREVIEW_TRACE="$target/trace"
 $watchInfo=[Diagnostics.ProcessStartInfo]::new($py);$watchInfo.UseShellExecute=$false;$watchInfo.CreateNoWindow=$true
 foreach($argument in @('-B',"$repo/docs/architecture/20261213/evidence/monitor.py",$target,$product,'exposure')){$watchInfo.ArgumentList.Add($argument)}
 $watch=[Diagnostics.Process]::Start($watchInfo)
 try {
  & $py -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$tools/driver/InteractionDriver.exe" $target $product "$tools/observer/InteractionObserver.dll" 3 *> "$Root/$($case[0])-driver.log"
  if($LASTEXITCODE -ne 0){throw 'Tool driver failed'}
  if(!$watch.WaitForExit(10000)){throw 'Tool sampler failed to exit'}
  if($watch.ExitCode -ne 0){throw 'Tool sampler failed'}
 } finally { if(!$watch.HasExited){New-Item -ItemType File -Path ([IO.Path]::ChangeExtension($target,'resources.stop')) -Force|Out-Null;$watch.WaitForExit(12000)|Out-Null} }
 New-Item -ItemType Directory "$target/drag-evidence"|Out-Null
 foreach($f in 'drawing.jsonl','input.jsonl','saved.json','exposure-exit.json','launch.json','project.ptstudio.json'){Copy-Item "$target/$f" "$target/drag-evidence/$f"}
 $env:GUANGJING_INTERACTION_VERIFY='1'
 $env:GUANGJING_PREVIEW_TRACE="$target/reopen-trace"
 & $py -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$tools/driver-verify/InteractionDriver.exe" $target $product "$tools/observer/InteractionObserver.dll" 3 *> "$Root/$($case[0])-reopen.log"
 if($LASTEXITCODE -ne 0){throw 'Tool reopen failed'}
 [Environment]::SetEnvironmentVariable('GUANGJING_INTERACTION_VERIFY',$null)
 Write-Output "$($case[0]) drag and reopen complete"
}
