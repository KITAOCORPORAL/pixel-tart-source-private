param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$Service)
$ErrorActionPreference='Stop'
$caseRoot=[IO.Path]::GetFullPath($Case);$tools=$caseRoot+'-tools'
if((Test-Path -LiteralPath $caseRoot) -or (Test-Path -LiteralPath $tools)){throw 'Use new isolated case and tools directories'}
New-Item -ItemType Directory -Path $tools | Out-Null
dotnet build (Join-Path $PSScriptRoot 'RetryDriver.csproj') -c Release --artifacts-path (Join-Path $tools 'artifacts') -o (Join-Path $tools 'driver') -p:NuGetAudit=false --nologo *> (Join-Path $tools 'build.log')
if($LASTEXITCODE){throw 'Retry driver build failed'}
dotnet build (Join-Path $PSScriptRoot '../workbench/observer/WindowCapture.csproj') -c Release --artifacts-path (Join-Path $tools 'observer') -o (Join-Path $tools 'driver') -p:NuGetAudit=false *> (Join-Path $tools 'observer.log')
if($LASTEXITCODE){throw 'Retry observer build failed'}
python -B (Join-Path $PSScriptRoot 'run.py') --case $caseRoot --product (Join-Path $Product 'KitaoPhotoSelector.exe') --service (Join-Path $Service 'PixelTart.SelectionApi.Server.exe') --driver (Join-Path $tools 'driver/RetryDriver.exe')
if($LASTEXITCODE){throw 'Retry QA did not pass; retain new case evidence'}
