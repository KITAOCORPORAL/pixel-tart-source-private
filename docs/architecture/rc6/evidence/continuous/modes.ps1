param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Output,[switch]$View)
$ErrorActionPreference='Stop'
$Case=(Resolve-Path -LiteralPath $Case).Path
$Output=[IO.Path]::GetFullPath($Output)
$py=@(Get-Command python.exe -CommandType Application)[0].Source
$product=(Resolve-Path "$Release/unpacked/GuangJing-x64").Path
$verified=Get-Content "$Case/FORMAL.json" -Raw|ConvertFrom-Json
if($verified.status -ne 'PASS' -or (Test-Path -LiteralPath $Output)){throw 'Use a verified QA case and a new directory.'}
foreach($file in $verified.binarySha256.psobject.Properties){if((Get-FileHash -LiteralPath (Join-Path $product $file.Name)).Hash -ne $file.Value){throw 'Unexpected build.'}}
New-Item $Output -ItemType Directory | Out-Null
foreach ($dir in 'runtime-local','runtime-temp'){New-Item "$Output/$dir" -ItemType Directory | Out-Null}
Copy-Item -LiteralPath "$Case/runtime" -Destination "$Output/runtime" -Recurse
Copy-Item -LiteralPath "$Case/project.ptstudio.json" -Destination $Output
& $py -B "$PSScriptRoot/modes.py" "$Output/qa" $Case
if ($LASTEXITCODE){throw 'Replay preparation failed.'}
foreach($probe in 'qa/Driver','frame-observer/PhotoObserver'){
 $name=Split-Path -Leaf $probe
 dotnet build "$Output/$probe.csproj" -c Release "-p:ProductDir=$product" --artifacts-path "$Output/$name-build" -o "$Output/$name" -p:NuGetAudit=false --nologo *> "$Output/$name.log"
 if($LASTEXITCODE){throw "$probe build failed"}
}
$env:ARCH_CAPTURE_ROOT=$Output
$env:GJ_RC5_CAPTURE_HOOK=(Resolve-Path "$Case-tools/capture/WindowCapture.dll").Path
$env:SONY_OBSERVER=(Resolve-Path "$Output/PhotoObserver/PhotoObserver.dll").Path
$driver=(Resolve-Path "$PSScriptRoot/../../../../validation/company-confirmed-edit-20261208/replay/desktop.py").Path
$mode=if($View){'rc6-view'}else{'rc6-modes'}
& $py -B $driver -- "$Output/Driver/Driver.exe" $Output "$product/KitaoPhotoSelector.exe" $mode
if($LASTEXITCODE){throw 'Native mode switch failed.'}
