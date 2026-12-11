param(
    [Parameter(Mandatory)][string]$Case,
    [Parameter(Mandatory)][string]$Product,
    [Parameter(Mandatory)][string]$Fixture,
    [Parameter(Mandatory)][string]$Sdk,
    [ValidateRange(1,12)][int]$Gestures = 3
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Case) { throw 'Use a fresh isolated case directory.' }
$caseRoot = [IO.Path]::GetFullPath($Case)
$fixtureRoot = (Resolve-Path -LiteralPath $Fixture).Path
$productExe = (Resolve-Path -LiteralPath (Join-Path $Product 'KitaoPhotoSelector.exe')).Path
foreach ($directory in 'runtime', 'runtime-local', 'runtime-temp', 'sources/A', 'sources/B') {
    New-Item -ItemType Directory -Path (Join-Path $caseRoot $directory) -Force | Out-Null
}
foreach ($label in 'A', 'B') {
    $relative = "sources/$label/FRAME.ARW"
    Copy-Item -LiteralPath (Join-Path $fixtureRoot $relative) -Destination (Join-Path $caseRoot $relative)
}
$portrait = Get-FileHash -LiteralPath (Join-Path $caseRoot 'sources/B/FRAME.ARW') -Algorithm SHA256
if ($portrait.Hash -ne '142d6b48607724aea500ac64929e9df1ac7de0178065f0e09d6030155ff60eb8') { throw 'Unexpected portrait source hash.' }
$env:DOTNET_ROOT = Split-Path -Parent $Sdk
foreach ($name in 'observer', 'driver') {
    $project = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot $name) -Filter '*.csproj' -File | Select-Object -ExpandProperty FullName
    & $Sdk build $project -c Release --artifacts-path (Join-Path $caseRoot 'build') -o (Join-Path $caseRoot $name) -p:NuGetAudit=false --nologo
    if ($LASTEXITCODE) { throw "$name build failed." }
}
$launcher = Join-Path $PSScriptRoot '../../company-confirmed-edit-20261208/replay/desktop.py'
$previous = Join-Path $PSScriptRoot '../../company-sony-raw-delivery-20261209/desktop'
$fixtureDriver = Join-Path $caseRoot 'fixture-driver'
$fixtureObserver = Join-Path $caseRoot 'fixture-observer'
& $Sdk build (Join-Path $previous 'observer/PhotoObserver.csproj') -c Release --artifacts-path (Join-Path $caseRoot 'fixture-build') -o $fixtureObserver -p:NuGetAudit=false --nologo
if ($LASTEXITCODE) { throw 'Fixture observer build failed.' }
& $Sdk build (Join-Path $previous 'Driver.csproj') -c Release "-p:ProductDir=$Product" --artifacts-path (Join-Path $caseRoot 'fixture-build') -o $fixtureDriver -p:NuGetAudit=false --nologo
if ($LASTEXITCODE) { throw 'Fixture driver build failed.' }
$env:SONY_OBSERVER = Join-Path $fixtureObserver 'PhotoObserver.dll'
$env:SONY_FLOW_PHASE = 'fresh'
$env:SONY_COMPOSITION = '1'
& python -B $launcher --cwd $fixtureDriver -- (Join-Path $fixtureDriver 'Driver.exe') $caseRoot $productExe
if ($LASTEXITCODE) { throw 'Ordinary project creation from copied ARWs failed.' }
$driverDir = Join-Path $caseRoot 'driver'
& python -B $launcher --cwd $driverDir -- (Join-Path $driverDir 'ExposureDriver.exe') $caseRoot $productExe (Join-Path $caseRoot 'observer/ExposureObserver.dll') $Gestures
if ($LASTEXITCODE) { throw "Private replay failed. Read $caseRoot\ui.log." }

