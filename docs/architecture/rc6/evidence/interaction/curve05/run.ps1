param(
 [Parameter(Mandatory)][string]$Root,
 [Parameter(Mandatory)][string]$Seed,
 [Parameter(Mandatory)][string]$ReleaseRoot,
 [Parameter(Mandatory)][string]$Python,
 [ValidatePattern('^[0-9a-f]{40}$')][string]$Source='ab0c8983d8c87851010f5ab9c61cf5d01846a5da'
)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Root){throw 'Use a new isolated root; never overwrite prior attempts'}
$manifest=Get-Content (Join-Path $ReleaseRoot 'package.json') -Raw|ConvertFrom-Json
if($manifest.sourceCommit -ne $Source){throw 'Candidate source mismatch'}
$product=Join-Path $ReleaseRoot 'unpacked/GuangJing-x64/KitaoPhotoSelector.exe'
foreach($name in 'KitaoPhotoSelector.exe','KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll'){
 if((Get-FileHash (Join-Path (Split-Path $product) $name)).Hash.ToLowerInvariant() -ne $manifest.files.('GuangJing-x64/'+$name).sha256){throw 'Candidate binary mismatch'}
}
New-Item -ItemType Directory "$Root/runtime-temp" -Force|Out-Null
foreach($folder in 'runtime','runtime-local'){Copy-Item -LiteralPath (Join-Path $Seed $folder) -Destination (Join-Path $Root $folder) -Recurse}
Copy-Item -LiteralPath (Join-Path $Seed 'project.ptstudio.json') -Destination (Join-Path $Root 'project.ptstudio.json')
foreach($component in 'Driver','Observer'){
 dotnet build (Join-Path $PSScriptRoot "$component.csproj") -c Release -o "$Root/tools/$component" "-p:BaseIntermediateOutputPath=$Root/obj-$component/" *> "$Root/$component-build.log"
 if($LASTEXITCODE -ne 0){throw "$component build failed"}
}
$repo=(git rev-parse --show-toplevel).Trim()
$env:GUANGJING_PREVIEW_TRACE="$Root/trace"
[Environment]::SetEnvironmentVariable('GUANGJING_CURVE_VERIFY',$null)
& $Python -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$Root/tools/Driver/Driver.exe" $Root $product "$Root/tools/Observer/Observer.dll" 3 *> "$Root/replay.log"
if($LASTEXITCODE -ne 0){throw 'Curve replay failed. Preserve the logs and inspect the first coordinate discrepancy.'}
New-Item -ItemType Directory -Path "$Root/first" | Out-Null
foreach($item in 'drawing.jsonl','exposure-exit.json','input.jsonl','launch.json','curve.json','project.ptstudio.json'){
 Copy-Item -LiteralPath "$Root/$item" -Destination "$Root/first/$item"
}
$env:GUANGJING_CURVE_VERIFY='1'
try {
 & $Python -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$Root/tools/Driver/Driver.exe" $Root $product "$Root/tools/Observer/Observer.dll" 3 *> "$Root/reopen.log"
 if($LASTEXITCODE -ne 0){throw 'Saved curve differs after restart or the second process failed.'}
} finally { [Environment]::SetEnvironmentVariable('GUANGJING_CURVE_VERIFY',$null) }
