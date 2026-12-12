[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Case,
    [Parameter(Mandatory)][string]$PhotoA,
    [Parameter(Mandatory)][string]$PhotoB,
    [Parameter(Mandatory)][string]$ProductDir,
    [Parameter(Mandatory)][string]$ServiceDir,
    [string]$Python = 'python',
    [switch]$Delivery
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Case) { throw 'Choose a new case directory.' }
$product = (Resolve-Path -LiteralPath $ProductDir).Path
$service = (Resolve-Path -LiteralPath $ServiceDir).Path
$pythonPath = (Get-Command $Python -CommandType Application).Source
$driver = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../company-sony-raw-delivery-20261209/desktop')).Path
$casePath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Case)
$build = $casePath + '-tools'
if (Test-Path -LiteralPath $build) { throw 'Choose a fresh build directory.' }
& $pythonPath -B -c 'import sys, psutil, PIL; assert sys.version_info >= (3, 11)'
if ($LASTEXITCODE) { throw 'Python 3.11+, psutil and Pillow required.' }
& dotnet build (Join-Path $driver 'observer/PhotoObserver.csproj') -c Release --artifacts-path "$build/obs-build" -o "$build/observer" -p:NuGetAudit=false --nologo
if ($LASTEXITCODE) { throw 'Observer build failed.' }
& dotnet build (Join-Path $driver 'Driver.csproj') -c Release "-p:ProductDir=$product" --artifacts-path "$build/driver-build" -o "$build/driver" -p:NuGetAudit=false --nologo
if ($LASTEXITCODE) { throw 'Desktop driver build failed.' }
$flags = @()
if ($Delivery) { $flags += '--delivery' }
& $pythonPath -B (Join-Path $PSScriptRoot 'run.py') $casePath "$product/KitaoPhotoSelector.exe" `
    "$service/PixelTart.SelectionApi.Server.exe" "$build/driver/Driver.exe" "$build/observer/PhotoObserver.dll" `
    $PhotoA $PhotoB @flags
if ($LASTEXITCODE) { throw "Replay failed. See $casePath/ui.log" }
if ($Delivery) {
    & $pythonPath -B (Join-Path $PSScriptRoot 'verify_delivery.py') $casePath
    if ($LASTEXITCODE) { throw 'Delivery verification failed.' }
}
& $pythonPath -B (Join-Path $PSScriptRoot 'compare.py') --single $casePath --output "$casePath/MEASUREMENT.json"
if ($LASTEXITCODE) { throw 'Incomplete or invalid timing evidence.' }
