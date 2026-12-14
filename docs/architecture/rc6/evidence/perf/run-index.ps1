param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Fixtures,[Parameter(Mandatory)][string]$Baseline,[Parameter(Mandatory)][string]$Candidate)
$ErrorActionPreference='Stop'
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Use a fresh isolated output root'}
$env:TEMP=$env:TMP=Join-Path $Root 'temp'
New-Item -ItemType Directory -Path $Root,$env:TEMP|Out-Null
$prior=(Resolve-Path "$PSScriptRoot/../../../rc5/evidence/perf").Path
$source=[IO.File]::ReadAllText("$prior/IndexStudy.cs")
if(!$source.Contains('meta.Calls - calls != n')){throw 'Unexpected baseline guard'}
foreach($tag in 'baseline','candidate'){
 $product=if($tag -eq 'baseline'){$Baseline}else{$Candidate}
 $study=if($tag -eq 'baseline'){$source}else{$source.Replace('meta.Calls - calls != n','meta.Calls - calls != (pass == 1 ? n : 0)')}
 [IO.File]::WriteAllText("$Root/$tag.cs",$study)
 $driver=Join-Path $Root "$tag-driver"
 dotnet build "$prior/PerfStudy.csproj" -c Release "-p:ProductDir=$product" "-p:StudySource=$Root/$tag.cs" --artifacts-path "$Root/$tag-build" -o $driver -p:NuGetAudit=false --nologo *> "$Root/$tag-build.log"
 if($LASTEXITCODE){throw 'Build failed'}
 & "$driver/PerfStudy.exe" "$Root/$tag" "$Fixtures/candidate"
 if($LASTEXITCODE){throw 'Index study failed'}
 if((Get-FileHash -LiteralPath "$product/RAWSelectionAssistant.Core.dll").Hash -ne (Get-Content "$Root/$tag/RESULT.json" -Raw|ConvertFrom-Json).coreSha256){throw 'Product binary mismatch'}
}
