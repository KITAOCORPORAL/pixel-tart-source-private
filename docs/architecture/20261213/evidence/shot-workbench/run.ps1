param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product)
$ErrorActionPreference='Stop'
$Case=[IO.Path]::GetFullPath($Case);$tools=$Case+'-tools'
if((Test-Path -LiteralPath $Case) -or (Test-Path -LiteralPath $tools)){throw 'Use new case and tools directories'}
$exe=(Resolve-Path -LiteralPath (Join-Path $Product 'KitaoPhotoSelector.exe')).Path
New-Item -ItemType Directory -Path $tools | Out-Null
$base=Get-Content -LiteralPath "$PSScriptRoot/../workbench/Program.cs" -Raw
$marker='[STAThread] static int Main';$index=$base.IndexOf($marker)
if($index -lt 0){throw 'Expected workbench reuse boundary missing'}
[IO.File]::WriteAllText("$tools/Base.cs",$base.Substring(0,$index)+"`n}")
Copy-Item -LiteralPath "$PSScriptRoot/Scenario.cs" -Destination "$tools/Scenario.cs"
$keys=[IO.Path]::GetFullPath("$PSScriptRoot/../../../../validation/company-sony-raw-delivery-20261209/desktop/Keys.cs")
Copy-Item -LiteralPath $keys -Destination "$tools/Keys.cs"
Copy-Item -LiteralPath "$PSScriptRoot/../workbench/WatchClose.cs" -Destination "$tools/WatchClose.cs"
@'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="Base.cs"/><Compile Include="Scenario.cs"/><Compile Include="Keys.cs"/><Compile Include="WatchClose.cs"/></ItemGroup></Project>
'@ | Set-Content -LiteralPath "$tools/ShotWorkbench.csproj" -Encoding utf8
dotnet build "$tools/ShotWorkbench.csproj" -c Release --artifacts-path "$tools/artifacts" -o "$tools/bin" -p:NuGetAudit=false --nologo *> "$tools/build.log"
if($LASTEXITCODE){throw 'Read isolated tools/build.log'}
dotnet build "$PSScriptRoot/../workbench/observer/WindowCapture.csproj" -c Release --artifacts-path "$tools/observer" -o "$tools/bin" -p:NuGetAudit=false --nologo *> "$tools/observer.log"
if($LASTEXITCODE){throw 'Read-only observer build failed'}
python -B "$PSScriptRoot/../workbench/desktop.py" -- "$tools/bin/ShotWorkbench.exe" $Case $exe
python -B "$PSScriptRoot/verify.py" --case $Case
