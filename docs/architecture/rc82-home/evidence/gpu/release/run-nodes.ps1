param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Raw,[Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$original=(Resolve-Path "$PSScriptRoot/../../../../rc6/evidence/nodes/raw-final06/run.ps1").Path
& $original -Release $Release -Raw $Raw -Root $Root
