[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$Repository,
 [Parameter(Mandatory)][string]$TestsRoot,
 [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{40}$')][string]$SourceCommit,
 [Parameter(Mandatory)][string]$ServiceTrx,
 [Parameter(Mandatory)][string]$Rc82Report,
 [Parameter(Mandatory)][string]$ThirdReport,
 [string]$FirstReport,
 [Parameter(Mandatory)][string]$SplitScript,
 [Parameter(Mandatory)][string]$ReportRoot,
 [Parameter(Mandatory)][string]$ReportTarget,
 [string]$Python='python'
)
$ErrorActionPreference='Stop'
$arguments=@('-B',(Join-Path $PSScriptRoot 'compare-split04.py'),'--repo',$Repository,'--root',$TestsRoot,'--source',$SourceCommit,'--service',$ServiceTrx,'--baseline',$Rc82Report,'--third',$ThirdReport,'--split-script',$SplitScript,'--report-root',$ReportRoot,'--output',$ReportTarget)
if($FirstReport){$arguments+=@('--first',$FirstReport)}
& $Python @arguments
$reportExit=$LASTEXITCODE
if($reportExit -eq 3){Write-Output 'WAITING: required original receipts are incomplete; no report emitted.'}
elseif($reportExit -ne 0){throw 'Evidence validation refused; existing evidence remains unchanged.'}
# Exit 0 means validated reporting, while results.json.status may be FAIL or PARTIAL.
exit $reportExit
