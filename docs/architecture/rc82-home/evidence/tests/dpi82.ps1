param([Parameter(Mandatory)][string]$SourceCommit,[Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$PsutilDirectory)
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim();$Root=[IO.Path]::GetFullPath($Root)
if((git rev-parse HEAD).Trim() -ne $SourceCommit -or (git status --porcelain -- src tests tools build Directory.Build.props)){throw 'Use the frozen clean source checkout'}
if(Test-Path -LiteralPath $Root){throw 'Use a fresh run directory'}
$gate=Join-Path $repo 'artifacts/current-run-visual'
if(Test-Path -LiteralPath $gate){throw 'Preserve old DPI evidence and use another clean checkout; do not overwrite the gate'}
New-Item -ItemType Directory -Path $Root,"$Root/temp"|Out-Null
$env:TEMP=$env:TMP="$Root/temp"
$published=Join-Path $Root 'published'
dotnet publish src/RAWSelectionAssistant/RAWSelectionAssistant.csproj -c Release -r win-x64 --self-contained true --artifacts-path "$Root/build" -p:UiReviewBuild=true -p:WholeAppDiagnosticBuild=true -p:PhotographerTrialBuild=false -p:NuGetAudit=false "-p:SourceRevisionId=$SourceCommit" -o $published --nologo *> "$Root/publish.log"
if($LASTEXITCODE){throw 'UiReview publish failed'}
$env:PYTHONPATH=$PsutilDirectory
$python=@(Get-Command python.exe -CommandType Application)[0].Source
$pwsh=(Get-Process -Id $PID).Path
& $python "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" --cwd $repo -- $python -B (Join-Path $PSScriptRoot 'guard82.py') --receipt "$Root/guard.json" -- $pwsh -NoProfile -File "$repo/tools/RC12ProductVisualHarness/Invoke-RC12ProductVisualHarness.ps1" -OutputRoot $gate -ExecutablePath "$published/KitaoPhotoSelector.UiReview.exe" -SkipBuild *> "$Root/capture.log"
if($LASTEXITCODE){throw 'Private desktop visual capture failed'}
& tools/RC12ProductVisualHarness/Test-RC12ProductVisualEvidence.ps1 -EvidenceRoot $gate *> "$Root/verify.log"
if($LASTEXITCODE){throw 'Visual evidence invalid'}
& $python -B (Join-Path $PSScriptRoot 'guard82.py') --receipt "$Root/tests-guard.json" -- @(Get-Command dotnet -CommandType Application)[0].Source test tests/RAWSelectionAssistant.DpiTests/RAWSelectionAssistant.DpiTests.csproj -c Release --artifacts-path "$Root/tests" -p:NuGetAudit=false --nologo --logger 'trx;LogFileName=run.trx' --results-directory "$Root/results" *> "$Root/tests.log"
$exit=$LASTEXITCODE
[ordered]@{sourceCommit=$SourceCommit;testExit=$exit;manifestSHA256=(Get-FileHash "$gate/current-run-visual-evidence.json").Hash;uiExeSHA256=(Get-FileHash "$published/KitaoPhotoSelector.UiReview.exe").Hash;uiCoreSHA256=(Get-FileHash "$published/RAWSelectionAssistant.Core.dll").Hash;physicalDpiManuallyTested=$false}|ConvertTo-Json|Set-Content "$Root/receipt.json" -Encoding utf8NoBOM
if($exit){throw 'DPI assertions failed; preserve results'}
Write-Output 'PASS: logical DPI evidence and contract tests'

$fixtures=Join-Path $gate 'synthetic-assets'
& $python "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" --cwd $repo -- $python -B (Join-Path $PSScriptRoot 'guard82.py') --receipt "$Root/guard175.json" -- $pwsh -NoProfile -File (Join-Path $PSScriptRoot 'run-175.ps1') -SourceCommit $SourceCommit -Executable "$published/KitaoPhotoSelector.UiReview.exe" -Root "$Root/175" -Fixtures $fixtures *> "$Root/175.log"
if($LASTEXITCODE){throw 'Logical 175 percent capture failed; retain evidence'}
