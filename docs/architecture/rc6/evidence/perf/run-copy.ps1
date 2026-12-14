param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Baseline,[Parameter(Mandatory)][string]$Candidate)
$ErrorActionPreference='Stop'
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Use a fresh root'}
$env:TEMP=$env:TMP=Join-Path $Root 'temp'
New-Item -ItemType Directory -Path $Root,$env:TEMP | Out-Null
$expected=@{rc5=(Get-Content "$PSScriptRoot/../../../rc5/evidence/package.json" -Raw|ConvertFrom-Json).binarySha256.'RAWSelectionAssistant.Core.dll';rc6=(Get-Content "$PSScriptRoot/../package.json" -Raw|ConvertFrom-Json).binarySha256.'RAWSelectionAssistant.Core.dll'}
foreach($tag in 'rc5','rc6'){
 $product=if($tag -eq 'rc5'){$Baseline}else{$Candidate}
 [string[]]$options=@('-p:DefineConstants=NEW_COPY')
 dotnet build "$PSScriptRoot/../../../rc5/evidence/perf/MatchedCopyCost.csproj" -c Release "-p:ProductDir=$product" @options --artifacts-path "$Root/$tag-build" -o "$Root/$tag-driver" -p:NuGetAudit=false --nologo *> "$Root/$tag-build.log"
 if($LASTEXITCODE){throw 'Measurement build failed'}
 if((Get-FileHash -LiteralPath "$Root/$tag-driver/RAWSelectionAssistant.Core.dll").Hash -ne $expected[$tag]){throw 'Wrong source'}
}
$samples=@()
$failures=0
foreach($pair in 1..7){
 $order=if($pair % 2){@('rc5','rc6')}else{@('rc6','rc5')}
 foreach($tag in $order){
  $case=Join-Path $Root "$pair-$tag"
  & "$Root/$tag-driver/MatchedCopyCost.exe" rc5 $case *> "$case.log"
  $code=$LASTEXITCODE
  if($code -notin 0,1 -or !(Test-Path -LiteralPath "$case/RESULT.json")){throw 'Measurement incomplete'}
  $data=Get-Content -LiteralPath "$case/RESULT.json" -Raw|ConvertFrom-Json
  if($data.coreSha256 -ne $expected[$tag] -or $data.verifiedPairs -ne 30 -or $data.distinctStreams -ne 30){throw 'Bad sample'}
  # The legacy probe requires rc5 to select the recoverable-copy contract on BOTH builds. Verify binaries before tagging the output.
  $data.label=$tag
  $durable=python -B "$PSScriptRoot/../../../rc5/evidence/perf/check-copy.py" $case
  if($LASTEXITCODE){throw 'Missing persistence data'}
  $passed=$code -eq 0 -and $data.success -and $durable -eq 'Completed'
  if(!$passed){$failures++}
  $samples+=@([ordered]@{pair=$pair;result=$data;exitCode=$code;afterProcessExit=$durable;passed=$passed})
  Write-Output "$pair $tag $($data.elapsedMs) ms"
 }
}
[ordered]@{scope='30 different deterministic 8 MiB byte streams with JPG suffix. No images decoded, no user data. Warm source cache. Service + database task parent, excluding setup, UI, reports and post-verification. Alternating order across seven pairs. Concurrent host activity. Process I/O includes cache.';samples=$samples;failed=$failures}|ConvertTo-Json -Depth 7|Set-Content -LiteralPath "$Root/RESULT.json" -Encoding utf8
if($failures){throw "$failures copy measurements failed; all completed cases retained"}
