param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product)
$ErrorActionPreference='Stop';if(Test-Path -LiteralPath $Case){throw 'Use a new case'}
$Case=[IO.Path]::GetFullPath($Case);$Product=(Resolve-Path -LiteralPath $Product).Path
$proof=Get-Content "$PSScriptRoot/../rc4-package.json" -Raw | ConvertFrom-Json
foreach($p in $proof.binarySha256.PSObject.Properties){if((Get-FileHash -LiteralPath (Join-Path $Product $p.Name)).Hash -ne $p.Value){throw 'Wrong RC4 binary'}}
foreach($d in 'runtime','runtime-local','temp','tools'){New-Item -ItemType Directory -Path "$Case/$d" | Out-Null}
dotnet build "$PSScriptRoot/CommandCheck.csproj" -c Release "-p:ProductDir=$Product" --artifacts-path "$Case/tools/build" -o "$Case/tools/bin" -p:NuGetAudit=false *> "$Case/build.log"
if($LASTEXITCODE){Get-Content "$Case/build.log" -Tail 10;throw 'Build failed'}
$env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$Case/runtime";$env:LOCALAPPDATA="$Case/runtime-local";$env:TEMP=$env:TMP="$Case/temp"
$clock=[Diagnostics.Stopwatch]::StartNew();$process=Start-Process -FilePath "$Case/tools/bin/CommandCheck.exe" -ArgumentList "`"$Case`"" -WorkingDirectory "$Case/tools/bin" -WindowStyle Hidden -PassThru -RedirectStandardOutput "$Case/stdout.log" -RedirectStandardError "$Case/stderr.log"
$rows=[Collections.Generic.List[object]]::new();$limit=2L*1024*1024*1024
while(!$process.HasExited){$process.Refresh();$rows.Add(@{ms=$clock.Elapsed.TotalMilliseconds;privateBytes=$process.PrivateMemorySize64;workingSetBytes=$process.WorkingSet64;cpuSeconds=$process.TotalProcessorTime.TotalSeconds});if($process.PrivateMemorySize64 -gt $limit -or $process.WorkingSet64 -gt $limit -or $clock.Elapsed.TotalSeconds -gt 120){throw 'Owned component exceeded resource/time guard; inspect before stopping'};Start-Sleep -Milliseconds 50}
@{exitCode=$process.ExitCode;limitBytes=$limit;samples=$rows} | ConvertTo-Json -Depth 5 | Set-Content "$Case/resources.json"
if($process.ExitCode){Get-Content "$Case/FAILED.private.json","$Case/stderr.log" -ErrorAction SilentlyContinue;throw 'Component verification failed'}
Get-Content "$Case/RESULT.private.json" -Raw
