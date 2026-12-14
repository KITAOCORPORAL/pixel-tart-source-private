param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[string]$Python=$(if($env:GJ_QA_PYTHON){$env:GJ_QA_PYTHON}else{'python'}))
$ErrorActionPreference='Stop'
$Case=[IO.Path]::GetFullPath($Case)
$tools=$Case+'-middle-tools'
if(!(Test-Path -LiteralPath "$Case/rc5-fresh-ready.json") -or (Test-Path -LiteralPath $tools)){throw 'Need a completed fresh case and new middle tools directory.'}
$exe=(Resolve-Path -LiteralPath $Product).Path
New-Item -ItemType Directory -Path $tools | Out-Null
$workbench=(Resolve-Path -LiteralPath "$PSScriptRoot/../../../20261213/evidence/workbench").Path
$base=Get-Content -LiteralPath "$workbench/Program.cs" -Raw
$index=$base.IndexOf('[STAThread] static int Main')
if($index -lt 0){throw 'Expected workbench reuse boundary missing.'}
$base=$base.Substring(0,$index)+"`n}"
$base=$base.Replace('P("driver.log")','P("middle-driver.log")').Replace('"RESULTS.private.json"','"middle-RESULTS.private.json"').Replace('"launch.private.json"','"middle-launch.private.json"')
$base=$base.Replace('app=Process.Start(si)!;', 'using(var fresh=JsonDocument.Parse(File.ReadAllBytes(P("rc5-fresh-ready.json"))))si.ArgumentList.Add("--workflow-project="+fresh.RootElement.GetProperty("workflowProjectId").GetGuid());app=Process.Start(si)!;')
[IO.File]::WriteAllText("$tools/Base.cs",$base)
$old=(Resolve-Path "$PSScriptRoot/../../../rc5/evidence/middle").Path
$scenario=[IO.File]::ReadAllText("$old/Scenario.cs")
$end='        Click("CaptureReviewClose");'
if($scenario.Split($end,[StringSplitOptions]::None).Length -ne 2){throw 'Review UI boundary changed'}
$intake=if($env:GJ_CONTINUOUS -eq '1'){[IO.File]::ReadAllText("$PSScriptRoot/../continuous/Intake.cs.txt")}else{[IO.File]::ReadAllText("$PSScriptRoot/Intake.cs.txt")}
[IO.File]::WriteAllText("$tools/Scenario.cs",$scenario.Replace($end,$intake))
Copy-Item -LiteralPath "$workbench/WatchClose.cs" -Destination "$tools/WatchClose.cs"
$watch=[IO.File]::ReadAllText("$tools/WatchClose.cs").Replace('"memory-guard.json"','"middle-memory-guard.json"').Replace('"memory-result.json"','"middle-memory-result.json"')
# Keep the original thresholds and samples. Own and join the existing sampling thread
# after ordinary process exit, before the driver can tear down its background threads.
if(!$watch.Contains('new Thread(()=>{') -or !$watch.Contains('}){IsBackground=true}.Start();')){throw 'Expected sampling thread boundary changed.'}
$watch=$watch.Replace('static nint memoryJob;','static nint memoryJob; static Thread? middleMemoryThread;')
$watch=$watch.Replace('new Thread(()=>{','middleMemoryThread = new Thread(()=>{').Replace('}){IsBackground=true}.Start();','}){IsBackground=true}; middleMemoryThread.Start();')
[IO.File]::WriteAllText("$tools/WatchClose.cs",$watch)
Copy-Item -LiteralPath "$PSScriptRoot/../../../../validation/company-sony-raw-delivery-20261209/desktop/Keys.cs" -Destination "$tools/Keys.cs"
@'
<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>WinExe</OutputType><TargetFramework>net10.0-windows</TargetFramework><UseWPF>true</UseWPF><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings><EnableDefaultCompileItems>false</EnableDefaultCompileItems></PropertyGroup><ItemGroup><Compile Include="Base.cs"/><Compile Include="Scenario.cs"/><Compile Include="Keys.cs"/><Compile Include="WatchClose.cs"/></ItemGroup></Project>
'@ | Set-Content -LiteralPath "$tools/ShotWorkbench.csproj" -Encoding utf8
dotnet build "$tools/ShotWorkbench.csproj" -c Release --artifacts-path "$tools/artifacts" -o "$tools/bin" --nologo -v quiet *> "$tools/build.log"
if($LASTEXITCODE){throw 'Read isolated middle tools/build.log.'}
dotnet build "$workbench/observer/WindowCapture.csproj" -c Release --artifacts-path "$tools/observer" -o "$tools/bin" --nologo -v quiet *> "$tools/observer.log"
if($LASTEXITCODE){throw 'Read-only middle observer build failed.'}
& $Python -B "$workbench/desktop.py" -- "$tools/bin/ShotWorkbench.exe" $Case $exe
if($LASTEXITCODE){throw 'Middle native workflow failed; case retained.'}
& $Python -B "$old/verify.py" --case $Case
if($LASTEXITCODE){throw 'Middle read-only relationship verification failed.'}
