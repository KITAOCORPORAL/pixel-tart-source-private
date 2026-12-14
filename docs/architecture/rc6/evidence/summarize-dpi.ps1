param([Parameter(Mandatory)][string]$Manifest,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$m=Get-Content -LiteralPath $Manifest -Raw|ConvertFrom-Json
if($m.captures.Count -ne 106){throw 'Expected all 106 fresh captures'}
$rows=@($m.captures|ForEach-Object{
 $meta=Get-Content -LiteralPath $_.metadata_path -Raw|ConvertFrom-Json
 if((Get-FileHash -LiteralPath $_.path).Hash -ne $_.sha256){throw 'Screenshot hash differs'}
 [ordered]@{group=$_.group;state=$_.state;dpi=$_.dpi_percent;passed=$_.passed;processExited=$_.process_exited_before_next;screenshotSHA256=$_.sha256;blockingIssues=$meta.layout.BlockingIssueCount;overlaps=$meta.layout.Overlaps.Count;overflow=$meta.layout.Overflow.Count;zeroSizedInteractive=$meta.layout.ZeroSizedInteractive.Count;textClipping=$meta.layout.TextClipping.Count;whiteSurfaces=$meta.layout.UnexpectedWhiteSurfaces.Count;physicalDpiManuallyTested=$meta.physicalDpiManuallyTested;validationMode=$meta.validationMode}
})
if(@($rows|Where-Object{-not $_.passed -or -not $_.processExited -or $_.physicalDpiManuallyTested}).Count){throw 'Capture gate failed'}
@{schema='guangjing-rc6-dpi-summary/v1';sourceCommit=$m.source_commit;count=$rows.Count;sourceFilesUnchanged=$m.source_files_unchanged;allProcessesExited=$m.all_processes_exited_before_next;executableSHA256=$m.executable_sha256;producerSHA256=$m.producer_script_sha256;manifestSHA256=(Get-FileHash -LiteralPath $Manifest).Hash;publishedComponents=$m.published_components;captures=$rows}|ConvertTo-Json -Depth 10|Set-Content -LiteralPath $Output
