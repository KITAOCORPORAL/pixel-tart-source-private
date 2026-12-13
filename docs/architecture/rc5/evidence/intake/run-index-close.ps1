param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product)
$ErrorActionPreference='Stop';$Case=[IO.Path]::GetFullPath($Case);$tools=$Case+'-tools';if((Test-Path $Case)-or(Test-Path $tools)){throw 'New isolated root required'}
$exe=(Resolve-Path -LiteralPath $Product).Path;New-Item -ItemType Directory $tools,"$tools/temp"|Out-Null;$env:TEMP=$env:TMP="$tools/temp";$env:DOTNET_CLI_HOME="$tools/dotnet-home"
$workbench=(Resolve-Path "$PSScriptRoot/../../../20261213/evidence/workbench").Path;$base=Get-Content "$workbench/Program.cs" -Raw;$index=$base.IndexOf('[STAThread] static int Main');if($index -lt 0){throw 'Reuse boundary missing'};[IO.File]::WriteAllText("$tools/Base.cs",$base.Substring(0,$index)+"`n}")
Copy-Item "$PSScriptRoot/IndexClose.cs","$workbench/WatchClose.cs","$PSScriptRoot/../../../../validation/company-sony-raw-delivery-20261209/desktop/Keys.cs" $tools
@'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="Base.cs"/><Compile Include="IndexClose.cs"/><Compile Include="Keys.cs"/><Compile Include="WatchClose.cs"/></ItemGroup></Project>
'@|Set-Content "$tools/IndexWorkbench.csproj"
dotnet build "$tools/IndexWorkbench.csproj" -c Release --artifacts-path "$tools/build" -o "$tools/bin" -v quiet *> "$tools/build.log";if($LASTEXITCODE){throw 'Driver build failed'}
dotnet build "$workbench/observer/WindowCapture.csproj" -c Release --artifacts-path "$tools/observer" -o "$tools/bin" -v quiet *> "$tools/observer.log";if($LASTEXITCODE){throw 'Observer build failed'}
$observer=(Resolve-Path "$PSScriptRoot/observe_index.py").Path
$helper=Start-Process -FilePath (Get-Command python).Source -ArgumentList @('-B',('"'+$observer+'"'),'--case',('"'+$Case+'"')) -WindowStyle Hidden -PassThru
python -B "$workbench/desktop.py" -- "$tools/bin/IndexWorkbench.exe" $Case $exe
if($LASTEXITCODE){throw 'Index close scenario blocked; preserve evidence'}
