param([Parameter(Mandatory)][string]$OutputRoot,[Parameter(Mandatory)][string]$ExecutablePath)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
# Reuse the unchanged current producer setup and capture function. Only its
# scenario invocation list is replaced; the contractual 106-image run is separate.
$producer=Join-Path $PSScriptRoot '../../../../tools/RC12ProductVisualHarness/Invoke-RC12ProductVisualHarness.ps1'
$source=Get-Content -LiteralPath $producer -Raw
$prefix=$source.Substring(0,$source.IndexOf('$scenes = @(', [StringComparison]::Ordinal))
if($prefix.Length -lt 1000){throw 'Unexpected producer structure'}
$prefix=$prefix.Replace('$PSScriptRoot',("'"+(Split-Path (Resolve-Path $producer).Path -Parent).Replace("'","''")+"'"))
$prefix=$prefix.Replace('$PSCommandPath',("'"+(Resolve-Path $producer).Path.Replace("'","''")+"'"))
$script=[scriptblock]::Create($prefix+@'
$states=@('MainWindow','AssetLibraryGrid','AssetFilter','AssetContextMenu','AssetViewer','CalendarBookingAssets','AssetInspirationCollection','AssetRecentLibraries')
foreach($state in $states){Invoke-ProductCapture $state (Join-Path $dpiRoot ('175_'+$state+'.png')) 1.75 3360 1890 'dpi-175-supplement'}
$sourceAfter=@(Get-ChildItem -LiteralPath $fixtureRoot -File|Sort-Object Name|ForEach-Object{@{name=$_.Name;bytes=$_.Length;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}})
$safe=@($sourceBefore|ForEach-Object{$_['name']+'|'+$_['sha256']}) -join ';'
$after=@($sourceAfter|ForEach-Object{$_['name']+'|'+$_['sha256']}) -join ';'
if($script:captures.Count -ne 8 -or $safe -ne $after -or @($script:captures|Where-Object{-not $_.passed -or -not $_.process_exited_before_next}).Count){throw '175 percent capture set failed'}
@{schema='guangjing-rc6-dpi175/v1';source_commit=$sourceCommit;capture_kind='offscreen-render-target-bitmap';physical_display_acceptance='NOT_RUN';source_files_unchanged=$true;captures=$script:captures;executable_sha256=(Get-FileHash -LiteralPath $executable).Hash}|ConvertTo-Json -Depth 12|Set-Content (Join-Path $OutputRoot '175-evidence.json')
'@)
& $script -OutputRoot $OutputRoot -ExecutablePath $ExecutablePath -SkipBuild
