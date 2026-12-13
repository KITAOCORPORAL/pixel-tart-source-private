param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$PhotoA,[Parameter(Mandatory)][string]$PhotoB,[string]$PackageProof='')
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Case){throw 'Use a new case'}
$Case=[IO.Path]::GetFullPath($Case);$Product=(Resolve-Path -LiteralPath $Product).Path
$proof=Get-Content "$PSScriptRoot/../rc3-MEASUREMENT.json" -Raw | ConvertFrom-Json
$productVersion=$proof.mapped.version
if($PackageProof){$package=Get-Content -LiteralPath $PackageProof -Raw | ConvertFrom-Json;$productVersion='2.3.0+'+$package.productSource;$hashes=$package.binarySha256}else{$hashes=$proof.mapped.images}
foreach($image in $hashes.PSObject.Properties){if((Get-FileHash -LiteralPath (Join-Path $Product $image.Name)).Hash -ne $image.Value){throw 'Wrong release image'}}
if((Get-Item (Join-Path $Product 'KitaoPhotoSelector.exe')).VersionInfo.ProductVersion -ne $productVersion){throw 'Wrong embedded product source'}
foreach($dir in 'sources','output','runtime','runtime-local','runtime-temp','tools'){New-Item -ItemType Directory -Path "$Case/$dir" | Out-Null}
foreach($label in 'A','B'){$file=if($label -eq 'A'){$PhotoA}else{$PhotoB};if((Get-FileHash -LiteralPath $file).Hash -ne $proof.content.$label.rawSHA256){throw 'Wrong source'};foreach($n in 1..3){Copy-Item -LiteralPath $file -Destination "$Case/sources/${label}_${n}.ARW"}}
@{isolated=$true;product=$productVersion} | ConvertTo-Json | Set-Content "$Case/isolated-test.json"
dotnet build "$PSScriptRoot/../workbench/observer/WindowCapture.csproj" -c Release --artifacts-path "$Case/tools/obs-build" -o "$Case/tools/driver" -p:NuGetAudit=false *> "$Case/tools/obs.log"
if($LASTEXITCODE){throw 'Observer build failed'}
dotnet build "$PSScriptRoot/RawBatch.csproj" -c Release --artifacts-path "$Case/tools/driver-build" -o "$Case/tools/driver" -p:NuGetAudit=false *> "$Case/tools/build.log"
if($LASTEXITCODE){Get-Content "$Case/tools/build.log" -Tail 10;throw 'Driver build failed'}
python -B "$PSScriptRoot/../workbench/desktop.py" -- "$Case/tools/driver/RawBatch.exe" $Case "$Product/KitaoPhotoSelector.exe"
if($LASTEXITCODE){throw 'Inspect isolated result'}
