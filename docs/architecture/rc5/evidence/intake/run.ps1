param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[string]$Python='python',[switch]$WatchClose,[switch]$DelayedWrite,[switch]$RecoverInterrupted)
$ErrorActionPreference='Stop'
$Case=[IO.Path]::GetFullPath($Case);$tools=$Case+'-tools'
if((Test-Path -LiteralPath $Case) -or (Test-Path -LiteralPath $tools)){throw 'Only a fresh isolated case/tools root is allowed'}
$exe=(Resolve-Path -LiteralPath $Product).Path
New-Item -ItemType Directory -Path $tools,"$tools/temp"|Out-Null
$env:TEMP=$env:TMP="$tools/temp";$env:DOTNET_CLI_HOME="$tools/dotnet-home"
$workbench=(Resolve-Path -LiteralPath "$PSScriptRoot/../../../20261213/evidence/workbench").Path
$base=Get-Content -LiteralPath "$workbench/Program.cs" -Raw
$index=$base.IndexOf('[STAThread] static int Main');if($index -lt 0){throw 'Workbench reuse boundary missing'}
[IO.File]::WriteAllText("$tools/Base.cs",$base.Substring(0,$index)+"`n}")
Copy-Item -LiteralPath "$PSScriptRoot/Scenario.cs","$workbench/WatchClose.cs","$PSScriptRoot/../../../../validation/company-sony-raw-delivery-20261209/desktop/Keys.cs" -Destination $tools
Copy-Item -LiteralPath "$PSScriptRoot/DelayedWrite.cs" -Destination $tools
@'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="Base.cs"/><Compile Include="Scenario.cs"/><Compile Include="DelayedWrite.cs"/><Compile Include="Keys.cs"/><Compile Include="WatchClose.cs"/></ItemGroup></Project>
'@|Set-Content -LiteralPath "$tools/IntakeWorkbench.csproj" -Encoding utf8
dotnet build "$tools/IntakeWorkbench.csproj" -c Release --artifacts-path "$tools/artifacts" -o "$tools/bin" --nologo -v quiet *> "$tools/build.log"
if($LASTEXITCODE){throw 'Read isolated intake tools/build.log'}
dotnet build "$workbench/observer/WindowCapture.csproj" -c Release --artifacts-path "$tools/observer" -o "$tools/bin" --nologo -v quiet *> "$tools/observer.log"
if($LASTEXITCODE){throw 'Read-only window observer build failed'}
$priorWatch=$env:GJ_INTAKE_WATCH_CLOSE
$priorDelayed=$env:GJ_INTAKE_DELAYED_WRITE
$priorRecover=$env:GJ_INTAKE_RECOVER_INTERRUPTED
try{if($WatchClose){$env:GJ_INTAKE_WATCH_CLOSE='1'}else{Remove-Item Env:GJ_INTAKE_WATCH_CLOSE -ErrorAction SilentlyContinue};if($DelayedWrite -or $RecoverInterrupted){$env:GJ_INTAKE_DELAYED_WRITE='1'}else{Remove-Item Env:GJ_INTAKE_DELAYED_WRITE -ErrorAction SilentlyContinue};if($RecoverInterrupted){$env:GJ_INTAKE_RECOVER_INTERRUPTED='1'}else{Remove-Item Env:GJ_INTAKE_RECOVER_INTERRUPTED -ErrorAction SilentlyContinue};& $Python -B "$workbench/desktop.py" -- "$tools/bin/IntakeWorkbench.exe" $Case $exe}
finally{$env:GJ_INTAKE_WATCH_CLOSE=$priorWatch;$env:GJ_INTAKE_DELAYED_WRITE=$priorDelayed;$env:GJ_INTAKE_RECOVER_INTERRUPTED=$priorRecover}
if($LASTEXITCODE){throw 'Intake normal-window scenario blocked; preserve this case'}
