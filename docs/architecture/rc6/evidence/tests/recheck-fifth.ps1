param([Parameter(Mandatory)][string]$Suite,[Parameter(Mandatory)][string]$Output,[switch]$PhotographerOnly)
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
$Suite=(Resolve-Path -LiteralPath $Suite).Path
$Output=[IO.Path]::GetFullPath($Output)
if(Test-Path -LiteralPath $Output){throw 'Use a fresh output directory'}
$receipt=Get-Content "$Suite/candidate.json" -Raw|ConvertFrom-Json
if($receipt.configuration -ne 'Release' -or $receipt.customBuildConstants -or (git status --porcelain -- src tests build Directory.Build.props)){throw 'Use unchanged Release inputs'}
git diff --exit-code --quiet $receipt.sourceCommit HEAD -- src tests build Directory.Build.props
if($LASTEXITCODE){throw 'Source diverged from compiled inputs'}
foreach($image in $receipt.binaryImages){if((Get-FileHash -LiteralPath (Join-Path $Suite $image.path)).Hash -ne $image.sha256){throw 'Changed compiled image'}}
if(Get-Process -Name 'KitaoPhotoSelector','testhost','Driver' -ErrorAction SilentlyContinue){throw 'Wait for other UI and test runs'}
$jobs=@(
 @('RAWSelectionAssistant.Tests','R53InteractionTests.ContinuousComplexMaskWorkerPublishesBeforePenStops'),
 @('RAWSelectionAssistant.WpfTests','PhotographerTrialPageTests.NamesModesPreviewsAndHistoryUseActualProductState')
)
$rows=@()
$start=@{}
Get-ChildItem Env: |Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)|^(TMP|TEMP)$'}|ForEach-Object {$start[$_.Name]=$_.Value}
try{
 New-Item -ItemType Directory -Path $Output|Out-Null
 foreach($job in $jobs){
  $project=$job[0];$method=$job[1];$key="$project.$method"
  if($PhotographerOnly -and $project -ne 'RAWSelectionAssistant.WpfTests'){continue}
  $source=Join-Path $Suite "full/$project/run.trx"
  $original=([xml](Get-Content -LiteralPath $source -Raw)).TestRun.Results.UnitTestResult|Where-Object testName -eq $method.Split('.')[-1]
  if(@($original).Count -ne 1 -or $original.outcome -ne 'Failed'){throw 'Expected one original failure'}
  foreach($pass in 1..3){
   $dir=Join-Path $Output "$project-$pass";New-Item -ItemType Directory -Path $dir,"$dir/temp","$dir/runtime","$dir/probe" | Out-Null
   Get-ChildItem Env: |Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'}|ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
   $env:KITAO_TEST_RESOURCE_ROOT=$repo;$env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$dir/runtime";$env:KITAO_R53_INTERACTION="$dir/probe";$env:TEMP=$env:TMP="$dir/temp"
   $testArgs=@('test',"$repo/tests/$project/$project.csproj",'-c','Release','--artifacts-path',"$Suite/build",'--no-build','--nologo','--logger','trx;LogFileName=run.trx','--results-directory',$dir,'--blame-hang','--blame-hang-timeout','4m','--blame-hang-dump-type','none','--filter',"FullyQualifiedName=$key")
   if($project -eq 'RAWSelectionAssistant.WpfTests'){
    $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress -InputObject $testArgs)))
    python "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" --cwd $repo -- @(Get-Command python.exe -CommandType Application)[0].Source "$repo/docs/architecture/rc5/evidence/tests/invoke_test.py" --arguments-base64 $encoded --log "$dir/test.log" *> "$dir/launcher.log"
   }else{ & dotnet @testArgs *> "$dir/test.log" }
   $code=$LASTEXITCODE;$trx=[xml](Get-Content "$dir/run.trx" -Raw);$run=$trx.TestRun.Results.UnitTestResult
   if($trx.TestRun.ResultSummary.Counters.total -ne 1 -or $run.testName -ne $method.Split('.')[-1]){throw 'Wrong test'}
   $probe=if(Test-Path "$dir/probe/COMPLEX_OVERLAY.json"){Get-Content "$dir/probe/COMPLEX_OVERLAY.json" -Raw|ConvertFrom-Json}else{$null}
   $row=[ordered]@{test=$key;attempt=$pass;fullSuite=$original.outcome;outcome=$run.outcome;exit=$code;duration=$run.duration;trxSha256=(Get-FileHash "$dir/run.trx").Hash.ToLowerInvariant();probe=$probe}
   $rows+=$row;Write-Host "$key $pass $($run.outcome) $($probe.firstFrameMs)"
  }
 }
 $expected=if($PhotographerOnly){3}else{6}
 if($rows.Count -ne $expected){throw 'Missing diagnostic rows'}
 $scope=if($PhotographerOnly){'PhotographerTrialPage only, three fresh processes on the same Release binaries. Does not replace the ordinary full results.'}else{'Separate per-process diagnostic runs of the two failed tests, same Release binaries and assertions. Does not replace the ordinary full results.'}
 [ordered]@{sourceCommit=$receipt.sourceCommit;binaryHashesChecked=$receipt.binaryImages.Count;scope=$scope;results=$rows}|ConvertTo-Json -Depth 7|Set-Content "$Output/results.json" -Encoding utf8NoBOM
}finally{
 Get-ChildItem Env: |Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'}|ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
 foreach($p in $start.GetEnumerator()){[Environment]::SetEnvironmentVariable($p.Key,$p.Value)}
}
