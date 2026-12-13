param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$Output,[int]$MaxMinutes=17,[switch]$HistoryDelivery)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Output){throw 'Fresh observation log required'}
$productPath=(Resolve-Path -LiteralPath $Product).Path
$version=(Get-Item -LiteralPath $productPath).VersionInfo.ProductVersion
$deadline=[DateTime]::UtcNow.AddMinutes($MaxMinutes)
$stages=@{fresh='fresh-launch.json';middle='middle-launch.private.json';grade='grade-launch.json';reopen='reopen-launch.json'}
if($HistoryDelivery){$stages.history='history-delivery-launch.json'}
$lastTime=@{};$lastCpu=@{};$count=0
while([DateTime]::UtcNow -lt $deadline){
 foreach($label in $stages.Keys){
  $file=Join-Path $Case $stages[$label]
  if(!(Test-Path -LiteralPath $file)){continue}
  try{$info=Get-Content -LiteralPath $file -Raw -Encoding utf8 | ConvertFrom-Json -DateKind String; $app=Get-Process -Id $info.Id -ErrorAction Stop}catch{continue}
  $created=if($info.creationUtc){$info.creationUtc}else{$info.createdUtc}
  if($app.Path -ne $productPath -or $version -ne $info.version -or $app.StartTime.ToUniversalTime().Ticks -ne [DateTimeOffset]::Parse($created).UtcTicks){continue}
  $prefix="pid_$($app.Id)_";$now=[DateTime]::UtcNow;$cpu=$app.TotalProcessorTime.TotalSeconds;$interval=$null;$cores=$null
  if($lastTime[$label]){$interval=($now-$lastTime[$label]).TotalSeconds;$cores=($cpu-$lastCpu[$label])/$interval}
  $lastTime[$label]=$now;$lastCpu[$label]=$cpu
  $gmem=@(Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory | Where-Object {$_.Name.StartsWith($prefix)})
  $eng=@(Get-CimInstance Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine | Where-Object {$_.Name.StartsWith($prefix)})
  $sample=[ordered]@{stage=$label;utc=$now.ToString('O');intervalSeconds=$interval;cpuSeconds=$cpu;cpuCoreEquivalents=$cores;privateBytes=$app.PrivateMemorySize64;workingSetBytes=$app.WorkingSet64;memoryEntries=$gmem.Count;engineEntries=$eng.Count;dedicatedBytes=($gmem | Measure-Object DedicatedUsage -Sum).Sum;sharedBytes=($gmem | Measure-Object SharedUsage -Sum).Sum;maxEnginePercent=($eng | Measure-Object UtilizationPercentage -Maximum).Maximum;peakEngine=($eng | Sort-Object UtilizationPercentage -Descending | Select-Object -First 1 -ExpandProperty Name) -replace '^.*_engtype_',''}
  if(!$app.HasExited){$sample|ConvertTo-Json -Compress|Add-Content -LiteralPath $Output -Encoding utf8;$count++}
 }
 if($HistoryDelivery){if(Test-Path -LiteralPath (Join-Path $Case 'history-delivery-exit.json')){break}}
 elseif((Test-Path -LiteralPath (Join-Path $Case 'reopen-exit.json')) -or (Test-Path -LiteralPath (Join-Path $Case 'DELIVERY.json'))){break}
 Start-Sleep -Milliseconds 1100
}
Write-Output "Owned workflow samples $count"
