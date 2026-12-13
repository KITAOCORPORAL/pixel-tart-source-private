param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Baseline,[Parameter(Mandatory)][string]$Candidate,
 [Parameter(Mandatory)][string]$CandidateCommit,[Parameter(Mandatory)][string]$CandidateManifest,
 [string]$LoadNote='Actual host load not controlled; other QA may run concurrently.')
$ErrorActionPreference='Stop'
$runRoot=[IO.Path]::GetFullPath($Root);$tools=$runRoot+'-tools'
if((Test-Path -LiteralPath $runRoot) -or (Test-Path -LiteralPath $tools)){throw 'Use a new paired startup root and tools directory'}
New-Item -ItemType Directory -Path $tools | Out-Null
dotnet build (Join-Path $PSScriptRoot '../../20261213/evidence/startup/StartupDriver.csproj') -c Release --artifacts-path (Join-Path $tools 'artifacts') -o (Join-Path $tools 'driver') -p:NuGetAudit=false --nologo *> (Join-Path $tools 'build.log')
if($LASTEXITCODE){throw 'Startup native driver build failed'}
dotnet build (Join-Path $PSScriptRoot '../../20261213/evidence/workbench/observer/WindowCapture.csproj') -c Release --artifacts-path (Join-Path $tools 'observer') -o (Join-Path $tools 'driver') -p:NuGetAudit=false *> (Join-Path $tools 'observer.log')
if($LASTEXITCODE){throw 'Read-only observer build failed'}
$extra=@('--candidate-commit',$CandidateCommit,'--load-note',$LoadNote)
if($CandidateManifest){$extra+=@('--candidate-manifest',(Resolve-Path -LiteralPath $CandidateManifest).Path)}
python -B (Join-Path $PSScriptRoot 'startup.py') --root $runRoot --baseline (Join-Path $Baseline 'KitaoPhotoSelector.exe') --candidate (Join-Path $Candidate 'KitaoPhotoSelector.exe') --driver (Join-Path $tools 'driver/StartupDriver.exe') @extra
if($LASTEXITCODE){throw 'Paired startup did not pass; retain new root'}
