param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product)
$ErrorActionPreference='Stop'
$caseRoot=[IO.Path]::GetFullPath($Case)
$tools=$caseRoot+'-tools'
if((Test-Path -LiteralPath $caseRoot) -or (Test-Path -LiteralPath $tools)){throw 'Use a new isolated case and tools directory'}
$productExe=(Resolve-Path -LiteralPath (Join-Path $Product 'KitaoPhotoSelector.exe')).Path
New-Item -ItemType Directory -Path $tools | Out-Null
dotnet build (Join-Path $PSScriptRoot 'WorkbenchDriver.csproj') -c Release --artifacts-path (Join-Path $tools 'artifacts') -o (Join-Path $tools 'driver') -p:NuGetAudit=false --nologo *> (Join-Path $tools 'build.log')
if($LASTEXITCODE){throw 'Native driver build failed; read new case tools/build.log'}
dotnet build (Join-Path $PSScriptRoot 'observer/WindowCapture.csproj') -c Release --artifacts-path (Join-Path $tools 'observer') -o (Join-Path $tools 'driver') -p:NuGetAudit=false --nologo *> (Join-Path $tools 'observer.log')
if($LASTEXITCODE){throw 'Read-only observer build failed'}
python -B (Join-Path $PSScriptRoot 'watch_close.py') --case $caseRoot --product $productExe --driver (Join-Path $tools 'driver/WorkbenchDriver.exe')
if($LASTEXITCODE){throw 'Watch-close did not pass; retain all case artifacts'}
