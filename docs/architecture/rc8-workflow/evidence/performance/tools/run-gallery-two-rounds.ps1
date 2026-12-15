param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Source,[Parameter(Mandatory)][string]$Tools,[Parameter(Mandatory)][string]$RunPrefix,[Parameter(Mandatory)][string]$Fixture,[Parameter(Mandatory)][string]$MixedSource)
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
$manifest=Get-Content "$Release/package.json" -Raw|ConvertFrom-Json
if($manifest.sourceCommit -ne $Source){throw 'Wrong source'}
$product="$Release/unpacked/GuangJing-x64"
if(Test-Path -LiteralPath $Tools){throw 'New tools root required'}
dotnet build "$repo/docs/architecture/rc6/evidence/gallery/GalleryStudy.csproj" -c Release "-p:ProductDir=$product" --artifacts-path "$Tools/build" -o "$Tools/bin" -p:NuGetAudit=false --nologo
if($LASTEXITCODE){throw 'Gallery build'}
foreach($ordinal in '01','02'){
 if(Get-Process testhost,GalleryStudy,Driver,Stress,KitaoPhotoSelector,KitaoPhotoSelector.UiReview -ErrorAction SilentlyContinue){throw 'Wait for independent UI verification'}
 python.exe -B "$repo/docs/architecture/rc6/evidence/gallery/run.py" --manifest "$Release/package.json" "$RunPrefix-$ordinal" $MixedSource $Fixture $product "$Tools/bin/GalleryStudy.exe" 5000
 if($LASTEXITCODE){throw 'Gallery replay failed; preserve this root'}
}
