param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$Portrait,[Parameter(Mandatory)][string]$Sdk)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Case){throw 'Use a fresh case directory.'}
if((Get-FileHash -LiteralPath $Portrait).Hash -ne '83cc16fe93b62460bbe5850be4872af7c4edc2f91c7dcd9e3f4d4a9eb4346769'){throw 'Expected John Englart candlelight photograph.'}
foreach($name in 'sources/B','runtime','runtime-local','runtime-temp','private'){New-Item -ItemType Directory -Force -Path (Join-Path $Case $name) | Out-Null}
Copy-Item -LiteralPath $Portrait -Destination (Join-Path $Case 'sources/B/candlelight.jpg')
$env:DOTNET_ROOT=Split-Path (Get-Command $Sdk).Source
$oldDesktop=Join-Path $PSScriptRoot '../../company-sony-raw-delivery-20261209/desktop'
& $Sdk build "$PSScriptRoot/observer/Observer.csproj" -c Release --artifacts-path "$Case/observer-build" -o "$Case/observer" -p:NuGetAudit=false --nologo
if($LASTEXITCODE){throw 'Could not build the read-only observer.'}
& $Sdk build "$PSScriptRoot/ClippingReplay.csproj" -c Release "-p:ProductDir=$Product" --artifacts-path "$Case/driver-build" -o "$Case/driver" -p:NuGetAudit=false --nologo
if($LASTEXITCODE){throw 'Could not build the private desktop driver.'}
$env:SONY_OBSERVER=Join-Path $Case 'observer/Observer.dll'
python -B "$oldDesktop/../../company-confirmed-edit-20261208/replay/desktop.py" --cwd "$Case/driver" -- "$Case/driver/ClippingReplay.exe" $Case "$Product/KitaoPhotoSelector.exe"
if($LASTEXITCODE){throw "Inspect $Case/ui.log and the guard receipt."}
