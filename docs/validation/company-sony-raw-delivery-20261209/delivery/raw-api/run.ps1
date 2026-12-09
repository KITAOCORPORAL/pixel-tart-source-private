param([Parameter(Mandatory)][string]$Old,[Parameter(Mandatory)][string]$New,[Parameter(Mandatory)][string]$InputRaw,[Parameter(Mandatory)][string]$Output,[Parameter(Mandatory)][string]$Sdk)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Output){throw 'Fresh output folder required'}
$Output=[IO.Path]::GetFullPath($Output);$InputRaw=(Resolve-Path -LiteralPath $InputRaw).Path
$env:DOTNET_ROOT=Split-Path -Parent (Get-Item -LiteralPath $Sdk).FullName
foreach($phase in 'old','new'){
    $pkg=(Resolve-Path -LiteralPath $(if($phase -eq 'old'){$Old}else{$New})).Path
    $dest=Join-Path $Output $phase;[IO.Directory]::CreateDirectory($dest)|Out-Null
    & $Sdk build (Join-Path $PSScriptRoot 'RawProductApi.csproj') -c Release "-p:ProductDir=$pkg" --artifacts-path (Join-Path $dest build) -o (Join-Path $dest runner) -p:NuGetAudit=false --nologo
    if($LASTEXITCODE){throw "$phase build failed"}
    $start=[Diagnostics.ProcessStartInfo]::new();$start.FileName=$Sdk;$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.WorkingDirectory=$pkg
    foreach($arg in @((Join-Path $dest 'runner/RawProductApi.dll'),$pkg,$InputRaw,$dest)){$start.ArgumentList.Add($arg)}
    $proc=[Diagnostics.Process]::Start($start);$clock=[Diagnostics.Stopwatch]::StartNew();$privatePeak=0L;$wsPeak=0L;$stop=$false;$samples=0
    try{
        while(!$proc.HasExited){$proc.Refresh();$privatePeak=[Math]::Max($privatePeak,$proc.PrivateMemorySize64);$wsPeak=[Math]::Max($wsPeak,$proc.PeakWorkingSet64);$samples++
            if($privatePeak -ge 2GB -or $wsPeak -ge 2GB -or $clock.Elapsed.TotalMinutes -gt 5){$stop=$true;$proc.Kill();break};Start-Sleep -Milliseconds 35}
        $proc.WaitForExit();[ordered]@{pid=$proc.Id;exitCode=$proc.ExitCode;stop=$stop;limitBytes=2GB;samples=$samples;peakPrivateBytes=$privatePeak;osPeakWorkingSetBytes=$wsPeak;elapsedMs=$clock.ElapsedMilliseconds}|ConvertTo-Json|Set-Content (Join-Path $dest 'guard.json') -Encoding utf8
        if($proc.ExitCode -ne 0 -or $stop){throw "$phase RAW API run failed"}
    }finally{$proc.Dispose()}
}
python -B (Join-Path $PSScriptRoot 'compare.py') $Output
if($LASTEXITCODE){throw 'Native TIFF comparison failed'}
