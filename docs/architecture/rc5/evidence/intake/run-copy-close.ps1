param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[switch]$RetryAfterRestart,[ValidateRange(0,29)][int]$MinCompletedBeforeClose=0)
$ErrorActionPreference='Stop';$Case=[IO.Path]::GetFullPath($Case);$tools=$Case+'-tools';if((Test-Path $Case)-or(Test-Path $tools)){throw 'New isolated root required'}
$exe=(Resolve-Path -LiteralPath $Product).Path;New-Item -ItemType Directory $tools,"$tools/temp"|Out-Null;$env:TEMP=$env:TMP="$tools/temp";$env:DOTNET_CLI_HOME="$tools/dotnet-home"
$workbench=(Resolve-Path "$PSScriptRoot/../../../20261213/evidence/workbench").Path;$base=Get-Content "$workbench/Program.cs" -Raw;$index=$base.IndexOf('[STAThread] static int Main');if($index -lt 0){throw 'Reuse boundary missing'};[IO.File]::WriteAllText("$tools/Base.cs",$base.Substring(0,$index)+"`n}")
Copy-Item "$PSScriptRoot/CopyClose.cs","$workbench/WatchClose.cs","$PSScriptRoot/../../../../validation/company-sony-raw-delivery-20261209/desktop/Keys.cs" $tools
@'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="Base.cs"/><Compile Include="CopyClose.cs"/><Compile Include="Keys.cs"/><Compile Include="WatchClose.cs"/></ItemGroup></Project>
'@|Set-Content "$tools/CopyWorkbench.csproj"
dotnet build "$tools/CopyWorkbench.csproj" -c Release --artifacts-path "$tools/build" -o "$tools/bin" -v quiet *> "$tools/build.log";if($LASTEXITCODE){throw 'Driver build failed'}
dotnet build "$workbench/observer/WindowCapture.csproj" -c Release --artifacts-path "$tools/observer" -o "$tools/bin" -v quiet *> "$tools/observer.log";if($LASTEXITCODE){throw 'Observer build failed'}
$observer=(Resolve-Path "$PSScriptRoot/observe_copy.py").Path
$helper=Start-Process -FilePath (Get-Command python).Source -ArgumentList @('-B',('"'+$observer+'"'),'--case',('"'+$Case+'"'),'--min-completed',$MinCompletedBeforeClose) -WindowStyle Hidden -PassThru
$priorRetry=$env:GJ_COPY_RETRY_AFTER_RESTART
try{if($RetryAfterRestart){$env:GJ_COPY_RETRY_AFTER_RESTART='1'}else{Remove-Item Env:GJ_COPY_RETRY_AFTER_RESTART -ErrorAction SilentlyContinue};python -B "$workbench/desktop.py" -- "$tools/bin/CopyWorkbench.exe" $Case $exe}
finally{$env:GJ_COPY_RETRY_AFTER_RESTART=$priorRetry}
if($LASTEXITCODE){throw 'Copy close scenario blocked; preserve evidence'}
