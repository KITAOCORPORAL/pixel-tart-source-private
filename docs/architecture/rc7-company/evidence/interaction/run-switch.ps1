[CmdletBinding()]
param([Parameter(Mandatory)][string]$Release, [Parameter(Mandatory)][string]$Sources,
      [Parameter(Mandatory)][string]$Case, [Parameter(Mandatory)][string]$Sdk, [string]$Python='python.exe')
$ErrorActionPreference='Stop'
if (Test-Path -LiteralPath $Case) { throw 'New isolated case required' }
$Case=[IO.Path]::GetFullPath($Case)
$Product=(Resolve-Path -LiteralPath "$Release/unpacked/GuangJing-x64").Path
$manifest=Get-Content -Raw -LiteralPath "$Release/package.json" | ConvertFrom-Json
$exe=Join-Path $Product 'KitaoPhotoSelector.exe'
if ((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion -cne "2.3.0+$($manifest.sourceCommit)") { throw 'Wrong version' }
foreach ($file in $manifest.binarySha256.PSObject.Properties) {
    if ((Get-FileHash -LiteralPath (Join-Path $Product $file.Name)).Hash -ne $file.Value) { throw 'Binary mismatch' }
}
$stress=(Resolve-Path -LiteralPath "$PSScriptRoot/../../../20261213/evidence/stress").Path
$validation=(Resolve-Path -LiteralPath "$stress/../../../../validation").Path
$tools="$Case/tools"
foreach ($folder in 'runtime','runtime-local','runtime-temp','sources/A','sources/B','tools') {
    New-Item -ItemType Directory -Path "$Case/$folder" | Out-Null
}
$hashes=foreach ($label in 'A','B') {
    $inputFile=Join-Path $Sources "$label/FRAME.ARW"
    $dest="$Case/sources/$label/FRAME.ARW"
    Copy-Item -LiteralPath $inputFile -Destination $dest
    $hash=(Get-FileHash -LiteralPath $inputFile).Hash
    if ((Get-FileHash -LiteralPath $dest).Hash -ne $hash) { throw 'Source copy differs' }
    $hash
}
@{product=$manifest.sourceCommit;isolated=$true} | ConvertTo-Json | Set-Content "$Case/isolated-test.json"
foreach ($mode in 'Photo','Gesture') {
    $obs=if ($mode -eq 'Photo') {'company-sony-raw-delivery-20261209/desktop/observer/PhotoObserver.csproj'} else {'company-raw-darkroom-20261211/exposure/observer/ExposureObserver.csproj'}
    & $Sdk build "$validation/$obs" -c Release --artifacts-path "$tools/$mode/obs-build" -o "$tools/$mode/observer" -p:NuGetAudit=false --nologo *> "$tools/$mode-obs.log"
    if ($LASTEXITCODE) { throw 'Observer build failed' }
}
& $Sdk build "$stress/Stress.csproj" -c Release "-p:ProductDir=$Product" '-p:Mode=Photo' --artifacts-path "$tools/Photo/driver-build" -o "$tools/Photo/driver" -p:NuGetAudit=false --nologo *> "$tools/Photo-build.log"
if ($LASTEXITCODE) { throw 'Driver build failed' }
$oldPair=$env:GUANGJING_TEST_SONY_PORTRAIT_PAIR
try {
    $env:GUANGJING_TEST_SONY_PORTRAIT_PAIR='1'
    foreach ($stage in 'fresh','arrows-paced','arrows') {
        & $Python -B "$stress/../workbench/desktop.py" -- "$tools/Photo/driver/Stress.exe" $Case $exe "$tools/Photo/observer/PhotoObserver.dll" $stage
        if ($LASTEXITCODE) { throw "Inspect $stage in isolated case log" }
        $exit=Get-Content -LiteralPath "$Case/$stage-exit.json" -Raw | ConvertFrom-Json
        $finish=Get-Content -LiteralPath "$Case/$stage-finish.json" -Raw | ConvertFrom-Json
        if ($exit.stop -or $exit.ExitCode -ne 0 -or ($finish.originalHashes -join ',') -ne ($hashes -join ',')) { throw "Check $stage guard or inputs" }
        Write-Output "$stage PASS, peak private bytes $($exit.peakPrivateBytes)"
    }
} finally { $env:GUANGJING_TEST_SONY_PORTRAIT_PAIR=$oldPair }
