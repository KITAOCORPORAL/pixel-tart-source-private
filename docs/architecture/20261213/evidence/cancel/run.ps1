param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$PhotoA,[Parameter(Mandatory)][string]$PhotoB,[string]$PackageProof='')
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Case){throw 'Use a new isolated case'}
$Case=[IO.Path]::GetFullPath($Case);$Product=(Resolve-Path -LiteralPath $Product).Path
$proof=Get-Content "$PSScriptRoot/../rc3-MEASUREMENT.json" -Raw | ConvertFrom-Json
$productVersion=$proof.mapped.version
if($PackageProof){$package=Get-Content $PackageProof -Raw | ConvertFrom-Json;$hashes=$package.binarySha256;$productVersion='2.3.0+'+$package.productSource}else{$hashes=$proof.mapped.images}
foreach($image in $hashes.PSObject.Properties){if((Get-FileHash -LiteralPath (Join-Path $Product $image.Name)).Hash -ne $image.Value){throw 'Wrong release binary'}}
if((Get-Item (Join-Path $Product 'KitaoPhotoSelector.exe')).VersionInfo.ProductVersion -ne $productVersion){throw 'Wrong release version'}
foreach($folder in 'runtime','runtime-local','runtime-temp','sources/A','sources/B','tools'){New-Item -ItemType Directory -Path "$Case/$folder" | Out-Null}
foreach($label in 'A','B'){$file=if($label -eq 'A'){$PhotoA}else{$PhotoB};$dest="$Case/sources/$label/FRAME.ARW";Copy-Item -LiteralPath $file -Destination $dest;if((Get-FileHash -LiteralPath $dest).Hash -ne $proof.content.$label.rawSHA256){throw 'Wrong source'}}
@{isolated=$true;product=$productVersion} | ConvertTo-Json | Set-Content "$Case/isolated-test.json"
$validation=(Resolve-Path -LiteralPath "$PSScriptRoot/../../../../validation").Path
dotnet build "$validation/company-sony-raw-delivery-20261209/desktop/observer/PhotoObserver.csproj" -c Release --artifacts-path "$Case/tools/obs-build" -o "$Case/tools/observer" -p:NuGetAudit=false *> "$Case/tools/obs.log"
if($LASTEXITCODE){throw 'Observer build failed'}
dotnet build "$PSScriptRoot/Cancel.csproj" -c Release "-p:ProductDir=$Product" --artifacts-path "$Case/tools/driver-build" -o "$Case/tools/driver" -p:NuGetAudit=false *> "$Case/tools/build.log"
if($LASTEXITCODE){Get-Content "$Case/tools/build.log" -Tail 10;throw 'Driver build failed'}
foreach($stage in 'fresh','cancel'){
 python -B "$PSScriptRoot/../workbench/desktop.py" -- "$Case/tools/driver/Cancel.exe" $Case "$Product/KitaoPhotoSelector.exe" "$Case/tools/observer/PhotoObserver.dll" $stage
 if($LASTEXITCODE){throw 'Inspect isolated case'}
}
