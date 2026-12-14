param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Fixtures,[Parameter(Mandatory)][string]$Baseline,[Parameter(Mandatory)][string]$Candidate,[Parameter(Mandatory)][string]$RawA,[Parameter(Mandatory)][string]$RawB)
$ErrorActionPreference='Stop'
$old=(Resolve-Path "$PSScriptRoot/../../../rc5/evidence/perf").Path
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Use a fresh output directory'}
foreach($tag in 'baseline','candidate'){
 $manifest=if($tag -eq 'baseline'){"$old/../package.json"}else{"$PSScriptRoot/../package.json"}
 $dir=if($tag -eq 'baseline'){$Baseline}else{$Candidate}
 foreach($binary in (Get-Content $manifest -Raw|ConvertFrom-Json).binarySha256.psobject.Properties){
  if ((Get-FileHash -LiteralPath (Join-Path $dir $binary.Name)).Hash -ne $binary.Value){throw "Unexpected $tag image"}
 }
}
New-Item $Root -ItemType Directory|Out-Null
& "$old/run-single-project.ps1" -Root "$Root/single" -Fixtures $Fixtures -Baseline $Baseline -Candidate $Candidate *> "$Root/single.log"
& "$PSScriptRoot/run-index.ps1" -Root "$Root/index" -Fixtures $Fixtures -Baseline $Baseline -Candidate $Candidate *> "$Root/index.log"
& "$old/run.ps1" -Root "$Root/paired" -BaselineProduct $Baseline -CandidateCore $Candidate -SyntheticJpeg "$Fixtures/baseline/100/photos/PHOTO_00000.jpg" *> "$Root/paired.log"
# Original paired study runs the WPF thumbnail provider for the baseline only.
dotnet build "$old/ThumbnailStudy.csproj" -c Release "-p:ProductDir=$Candidate" --artifacts-path "$Root/thumbnail-build" -o "$Root/thumbnail-driver" -p:NuGetAudit=false --nologo *> "$Root/thumbnail-build.log"
if($LASTEXITCODE){throw 'Cannot build candidate thumbnail probe'}
& "$Root/thumbnail-driver/ThumbnailStudy.exe" "$Root/thumbnails" "$Root/paired/baseline" *> "$Root/thumbnails.log"
if($LASTEXITCODE){throw 'Candidate thumbnail observation failed'}
& "$old/run-sync.ps1" -Root "$Root/sync" -Fixtures $Fixtures -Baseline $Baseline -Candidate $Candidate *> "$Root/sync.log"
& "$PSScriptRoot/run-copy.ps1" -Root "$Root/copy" -Baseline $Baseline -Candidate $Candidate *> "$Root/copy.log"
& "$old/run-packaged-images.ps1" -Root "$Root/real" -BaselineProduct $Baseline -CandidateCore $Candidate -RawA $RawA -RawB $RawB *> "$Root/real.log"
