param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Fixtures,[Parameter(Mandatory)][string]$Baseline,[Parameter(Mandatory)][string]$Candidate)
$ErrorActionPreference='Stop'
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Use a fresh isolated output root'}
$env:TEMP=$env:TMP=Join-Path $Root 'temp'
New-Item -ItemType Directory -Path $Root,$env:TEMP|Out-Null
foreach($tag in 'baseline','candidate'){
 $product=if($tag -eq 'baseline'){$Baseline}else{$Candidate}
 $driver=Join-Path $Root "$tag-driver"
 dotnet build "$PSScriptRoot/SyncStudy.csproj" -c Release "-p:ProductDir=$product" "-p:CoreDir=$product" --artifacts-path "$Root/$tag-build" -o $driver -p:NuGetAudit=false --nologo *> "$Root/$tag-build.log"
 if($LASTEXITCODE){throw 'Build failed'}
 python -B "$PSScriptRoot/../../../20261213/evidence/workbench/desktop.py" -- "$driver/SyncStudy.exe" "$Root/$tag" "$Fixtures/$tag"
 if($LASTEXITCODE){throw 'Sync study failed'}
}
