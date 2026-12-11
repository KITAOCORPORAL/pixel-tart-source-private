[CmdletBinding()]
param([Parameter(Mandatory)][string]$Source,[Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$Case,[string]$Dotnet='dotnet.exe')
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($Case)
if(Test-Path -LiteralPath $root){throw 'Choose a new isolated case directory.'}
$src=(Resolve-Path -LiteralPath $Source).Path
if((Get-FileHash -LiteralPath $src).Hash -ne '6f596bb234ee5de206c66594bc84205349c363fd6a89ae188ff76dab7c5e53b9'){throw 'Expected the authorized company A7 IV original.'}
$bin=Join-Path (Resolve-Path -LiteralPath $Product).Path 'KitaoPhotoSelector.exe'
foreach($n in 'runtime','runtime-local','runtime-temp','sources'){[void][IO.Directory]::CreateDirectory((Join-Path $root $n))}
Copy-Item -LiteralPath $src -Destination (Join-Path $root 'sources')
$sdk=(Get-Command $Dotnet -CommandType Application).Source
$previous=$env:DOTNET_ROOT
try {
 $env:DOTNET_ROOT=Split-Path -Parent $sdk
 $driver=Join-Path $root 'driver'
 & $sdk build (Join-Path $PSScriptRoot 'CompanyDriver.csproj') -c Release --artifacts-path (Join-Path $root 'artifacts') -o $driver --nologo
 if($LASTEXITCODE){throw 'Desktop driver build failed.'}
 Copy-Item (Join-Path $PSScriptRoot 'mapped.py') $driver
 $desktop=(Resolve-Path (Join-Path $PSScriptRoot '../../company-darkroom-brush-shapes-20261208/exe/desktop.py')).Path
 foreach($pass in 'fresh','reopen'){
  python -B $desktop --cwd $driver -- (Join-Path $driver 'CompanyDriver.exe') $root $bin $pass
  if($LASTEXITCODE){throw "Product UI $pass failed. See local ui.log"}
 }
} finally { $env:DOTNET_ROOT=$previous }
