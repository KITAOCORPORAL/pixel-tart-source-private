param(
 [Parameter(Mandatory)][string]$Root,
 [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$SourceCommit,
 [ValidateSet('Build','Run','Supplements','All')][string]$Stage='All',
 [switch]$SkipSupplements,
 [string]$RawA330,
 [string]$RawA550,
 [switch]$DetailedTrace
)
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
function Test-ProductChanges {
 $rows=@(git -c core.quotepath=false status --porcelain --untracked-files=all -- src tests)
 if($LASTEXITCODE){throw 'Cannot inspect product/test worktree'}
 # Concurrent WPF publishing creates an untracked generated project beside the real
 # project. Ignore only that exact generated filename, never a tracked modification.
 @($rows | Where-Object {$_ -notmatch '^\?\? (?:"?)(?:src|tests)/[^\r\n]*_[A-Za-z0-9]+_wpftmp\.csproj"?$'})
}
if((git rev-parse HEAD).Trim() -ne $SourceCommit){throw 'Source commit differs from requested candidate.'}
if(Test-ProductChanges){throw 'Commit product and test changes before candidate validation.'}
$Root=[IO.Path]::GetFullPath($Root)
$build=Join-Path $Root 'build'
$projects=@('PixelTart.DocumentPrototype.Tests','PixelTart.ModularHarness.Tests','PixelTart.NativeAcceptance','RAWSelectionAssistant.Tests','RAWSelectionAssistant.WpfTests','RAWSelectionAssistant.DpiTests')
$original=@{}
Get-ChildItem Env: | Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'} | ForEach-Object {$original[$_.Name]=$_.Value;Remove-Item -LiteralPath ('Env:'+$_.Name)}
$original['TEMP']=$env:TEMP;$original['TMP']=$env:TMP
function Set-Isolation([string]$directory){
 Get-ChildItem Env: | Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'} | ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
 $env:KITAO_TEST_RESOURCE_ROOT=$repo
 $env:PIXEL_TART_ISOLATED_RUNTIME='1'
 $env:PIXEL_TART_ISOLATED_RUNTIME_ROOT=Join-Path $directory 'runtime'
 $env:TEMP=$env:TMP=Join-Path $directory 'temp'
 New-Item -ItemType Directory -Path $directory,$env:TEMP,$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT -Force | Out-Null
}
$roots=@{
 WorkspaceSaveRecoveryTests='KITAO_WORKSPACE_RECOVERY_ROOT';PlanningCanvasConsistencyTests='KITAO_PLANNING_CANVAS_ROOT';
 PlanningSummaryCanvasSnapshotTests='KITAO_SUMMARY_CANVAS_ROOT';LighttableReclaimTests='KITAO_LIGHTTABLE_RECLAIM_ROOT';
 R54DevelopedStageTests='KITAO_STAGE_IDENTITY';R54HomeDesignFixTests='KITAO_R54_HOME_FIX';R54StageLayoutTests='KITAO_STAGE_UI';
 LightTableWorkflowTests='KITAO_LIGHTTABLE_ROOT';R53CmsClosureTests='KITAO_CMS_CLOSURE';CanvasPhotoPreviewTests='KITAO_CANVAS_PHOTO_ROOT';
 ColorToolsFilmWorkflowTests='KITAO_COLOR_TOOLS_FILM';CanvasFavoriteAppAcceptanceTests='KITAO_FAVORITES_ACCEPTANCE_ROOT';CompanyCanvasWorkflowTests='KITAO_COMPANY_WORKFLOW_ROOT'
}
function Set-Outputs([string]$directory){
 foreach($pair in $roots.GetEnumerator()){
  $out=Join-Path $directory $pair.Key;New-Item -ItemType Directory -Path $out -Force | Out-Null
  [Environment]::SetEnvironmentVariable($pair.Value,$out)
 }
 # Two CMS methods hard-code a private Canon derivative and check this root first.
 # Preserve their explicit missing-root failures without reading unapproved media.
 Remove-Item -LiteralPath Env:KITAO_CMS_CLOSURE -ErrorAction SilentlyContinue
 if($null -ne [Environment]::GetEnvironmentVariable('KITAO_CMS_CLOSURE')){throw 'Private-input root must be absent, not empty.'}
 $env:KITAO_R53_INTERACTION=Join-Path $directory 'r53';New-Item -ItemType Directory -Path $env:KITAO_R53_INTERACTION -Force | Out-Null
}
function Set-Rc82Inputs([string]$directory){
 # Only new RC8.2 tests receive these sources. Never set RC7 graph/CMS or node roots.
 if(!$RawA330 -and !$RawA550){return}
 if(!$RawA330 -or !$RawA550){throw 'Supply both explicitly authorized RAW inputs or neither'}
 $inputs=Join-Path $directory 'rc82-inputs'
 if(Test-Path -LiteralPath $inputs){throw 'Fresh isolated RAW input directory required'}
 New-Item -ItemType Directory -Path $inputs | Out-Null
 $files=@(
  @{path=$RawA330;name='a330.ARW';sha='e5737fc8debb5ddea8d557de050565f3516635e093d246450ea2b3d1a27947a3'},
  @{path=$RawA550;name='a550.ARW';sha='5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd'}
 )
 foreach($file in $files){
  if((Get-FileHash -LiteralPath $file.path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $file.sha){throw 'Authorized RAW source digest mismatch'}
  $copy=Join-Path $inputs $file.name;Copy-Item -LiteralPath $file.path -Destination $copy
  if((Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash.ToLowerInvariant() -cne $file.sha){throw 'Isolated RAW copy mismatch'}
 }
 $output=Join-Path $directory 'outputs/rc82-real-raw'
 if(Test-Path -LiteralPath $output){throw 'Fresh RC8.2 RAW output directory required'}
 New-Item -ItemType Directory -Path $output,(Join-Path $output 'qualifier') | Out-Null
 $env:KITAO_RC82_QUALIFIER_OUTPUT=Join-Path $output 'qualifier'
 $env:KITAO_RC82_QUALIFIER_INPUT=Join-Path $inputs 'a550.ARW'
 $env:KITAO_RC82_RAW_SAMPLE=Join-Path $inputs 'a330.ARW'
 $env:KITAO_RC82_REAL_IMAGE=Join-Path $output 'real-page.png'
 $env:KITAO_RC82_HIGHLIGHT_SOURCE=Join-Path $inputs 'a550.ARW'
 $env:KITAO_RC82_HIGHLIGHT_OUTPUT=Join-Path $output 'highlight.json'
 [ordered]@{A330=$files[0].sha;A550=$files[1].sha;sourceCopiesVerified=$true;newTestsOnly=$true;legacyRootsUnchanged=$true}|ConvertTo-Json|Set-Content (Join-Path $directory 'rc82-inputs.json') -Encoding utf8NoBOM
}
function Run-Test([string]$project,[string]$directory,[string]$filter=''){
 if(Test-ProductChanges){throw 'Product/test source changed during validation; do not mix binaries and source.'}
 if(Test-Path -LiteralPath (Join-Path $directory 'run.trx')){throw 'Do not overwrite existing TRX evidence.'}
 New-Item -ItemType Directory -Path $directory -Force | Out-Null
 $projectFile=Join-Path $repo "tests/$project/$project.csproj"
 if($project -eq 'PixelTart.NativeAcceptance'){
  $deps=Get-ChildItem (Join-Path $build 'bin/RAWSelectionAssistant') -Filter 'KitaoPhotoSelector.deps.json' -Recurse
  if(@($deps).Count -ne 1){throw 'Exactly one ordinary product output required for native package contract.'}
  $env:KITAO_TEST_PRODUCT_OUTPUT=$deps.DirectoryName
 }
 $testArgs=@('test',$projectFile,'-c','Release','--artifacts-path',$build,'--no-build','--nologo','--logger','trx;LogFileName=run.trx','--results-directory',$directory,'--blame-hang','--blame-hang-timeout','4m','--blame-hang-dump-type','none')
 if($filter){$testArgs+=@('--filter',$filter)}
 if($DetailedTrace){$testArgs+=@('--logger','console;verbosity=detailed')}
 $watch=[Diagnostics.Stopwatch]::StartNew()
 if($project -eq 'RAWSelectionAssistant.WpfTests'){
  Set-Rc82Inputs $directory
  # Native WPF tests stay on a private non-input desktop. No browser or desktop switch.
  $encoded=[Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -Compress -InputObject $testArgs)))
  $python=@(Get-Command python.exe -CommandType Application)[0].Source
  $traceArgs=if($DetailedTrace){@('-B',(Join-Path $PSScriptRoot 'observe82.py'),'--trace',(Join-Path $directory 'process-samples.jsonl'),'--',$python)}else{@()}
  & $python -B (Join-Path $repo 'docs/architecture/20261213/evidence/workbench/desktop.py') --cwd $repo -- $python @traceArgs -B (Join-Path $PSScriptRoot 'guard82.py') --receipt (Join-Path $directory 'guard.json') -- $python -B (Join-Path $repo 'docs/architecture/rc5/evidence/tests/invoke_test.py') --arguments-base64 $encoded --log (Join-Path $directory 'test.log') *> (Join-Path $directory 'launcher.log')
 }else{
  $python=@(Get-Command python.exe -CommandType Application)[0].Source
  $dotnet=@(Get-Command dotnet -CommandType Application)[0].Source
  $traceArgs=if($DetailedTrace){@('-B',(Join-Path $PSScriptRoot 'observe82.py'),'--trace',(Join-Path $directory 'process-samples.jsonl'),'--',$python)}else{@()}
  & $python @traceArgs -B (Join-Path $PSScriptRoot 'guard82.py') --receipt (Join-Path $directory 'guard.json') -- $dotnet @testArgs *> (Join-Path $directory 'test.log')
 }
 $exitCode=$LASTEXITCODE
 [ordered]@{project=$project;filter=$filter;exitCode=$exitCode;seconds=$watch.Elapsed.TotalSeconds;sourceCommit=$SourceCommit} | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $directory 'run.json')
 Write-Host "$project exit=$exitCode seconds=$([math]::Round($watch.Elapsed.TotalSeconds,1))"
 # An assertion failure is evidence, not a reason to omit later projects.
}
try{
 if($Stage -in @('Build','All')){
  if(Test-Path -LiteralPath $Root){throw 'Build requires a new run root.'}
  Set-Isolation (Join-Path $Root 'build-runtime')
  # The unfiltered selection/notification test discovers the server in this same
  # artifacts tree. Build it even when the four service tests use the solution build.
  dotnet build (Join-Path $repo 'src/PixelTart.SelectionApi.Server/PixelTart.SelectionApi.Server.csproj') -c Release --artifacts-path $build -p:NuGetAudit=false --nologo *> (Join-Path $Root 'PixelTart.SelectionApi.Server.build.log')
  if($LASTEXITCODE){throw 'SelectionApi.Server build failed'}
  $server=@(Get-ChildItem (Join-Path $build 'bin/PixelTart.SelectionApi.Server') -Recurse -Filter 'PixelTart.SelectionApi.Server.exe')
  if($server.Count -ne 1 -or $server[0].VersionInfo.ProductVersion -notlike "*$SourceCommit*"){throw 'Unique source-bound SelectionApi.Server required'}
  foreach($project in $projects){
   dotnet build (Join-Path $repo "tests/$project/$project.csproj") -c Release --artifacts-path $build -p:NuGetAudit=false --nologo *> (Join-Path $Root "$project.build.log")
   if($LASTEXITCODE){throw "Build failed: $project"}
   dotnet test (Join-Path $repo "tests/$project/$project.csproj") -c Release --artifacts-path $build --no-build --list-tests --nologo *> (Join-Path $Root "$project.discovery.log")
   if($LASTEXITCODE){throw "Discovery failed: $project"}
  }
  $images=@(Get-ChildItem (Join-Path $build 'bin') -Filter '*.dll' -Recurse | Where-Object {$_.Name -in @('RAWSelectionAssistant.Tests.dll','RAWSelectionAssistant.WpfTests.dll','RAWSelectionAssistant.DpiTests.dll','PixelTart.NativeAcceptance.dll','PixelTart.ModularHarness.Tests.dll','PixelTart.DocumentPrototype.Tests.dll','RAWSelectionAssistant.Core.dll','PixelTart.Modules.AssetLibrary.dll','KitaoPhotoSelector.dll')} | ForEach-Object {[ordered]@{path=[IO.Path]::GetRelativePath($Root,$_.FullName);sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()}})
  [ordered]@{sourceCommit=$SourceCommit;configuration='Release';customBuildConstants=$false;createdUtc=[DateTime]::UtcNow.ToString('O');projects=$projects;binaryImages=$images;selectionServerSha256=(Get-FileHash $server[0].FullName).Hash} | ConvertTo-Json -Depth 5 | Set-Content -Encoding UTF8 (Join-Path $Root 'candidate.json')
 }
 if($Stage -in @('Run','Supplements','All')){
  $receipt=Get-Content (Join-Path $Root 'candidate.json') -Raw | ConvertFrom-Json
  if($receipt.sourceCommit -ne $SourceCommit){throw 'Build receipt source mismatch.'}
  foreach($image in $receipt.binaryImages){if((Get-FileHash -LiteralPath (Join-Path $Root $image.path) -Algorithm SHA256).Hash.ToLowerInvariant() -ne $image.sha256){throw 'Compiled image differs from build receipt.'}}
  if($receipt.selectionServerSha256){
   $server=@(Get-ChildItem (Join-Path $build 'bin/PixelTart.SelectionApi.Server') -Recurse -Filter 'PixelTart.SelectionApi.Server.exe')
   if($server.Count -ne 1 -or (Get-FileHash $server[0].FullName).Hash -ne $receipt.selectionServerSha256){throw 'Service dependency changed after build'}
  }
  if($Stage -ne 'Supplements'){
   if(Test-Path -LiteralPath (Join-Path $Root 'full')){throw 'Do not overwrite existing test evidence.'}
   foreach($project in $projects){
    if ($project -eq 'RAWSelectionAssistant.DpiTests') {
     $until=[DateTime]::UtcNow.AddMinutes(22)
     while (-not (Test-Path -LiteralPath 'artifacts/current-run-visual/current-run-visual-evidence.json') -and [DateTime]::UtcNow -lt $until) { Start-Sleep -Seconds 20 }
    }
    $dir=Join-Path $Root "full/$project";Set-Isolation $dir;Set-Outputs (Join-Path $dir 'outputs')
    Run-Test $project $dir
   }
   if($SkipSupplements){return}
  }
  if(Test-Path -LiteralPath (Join-Path $Root 'isolated')){throw 'Use a fresh supplemental evidence directory.'}
  $dir=Join-Path $Root 'core-independent/R53InteractionTests'
  Set-Isolation $dir;Set-Outputs (Join-Path $dir 'outputs')
  Run-Test 'RAWSelectionAssistant.Tests' $dir 'FullyQualifiedName~R53InteractionTests.SustainedInputPublishesIntermediateAndLatestWithBoundedConcurrency|FullyQualifiedName~R53InteractionTests.ContinuousComplexMaskWorkerPublishesBeforePenStops'
  # A second complete WPF score: every special class is excluded only here,
  # then executed in full below. The parser must prove its multiset equals full.
  $dir=Join-Path $Root 'governed/RAWSelectionAssistant.WpfTests/main'
  Set-Isolation $dir;Set-Outputs (Join-Path $dir 'outputs')
  $remaining=($roots.Keys | Sort-Object | ForEach-Object {"FullyQualifiedName!~.$_."}) -join '&'
  Run-Test 'RAWSelectionAssistant.WpfTests' $dir $remaining
  # These are supplements, never replacements for the six full-run results.
  $reopen=@{WorkspaceSaveRecoveryTests='IndependentProcessReopens';PlanningCanvasConsistencyTests='IndependentReopenPreserves';R54DevelopedStageTests='IndependentStageReopen';R54HomeDesignFixTests='IndependentReopenRetainsSelected';LightTableWorkflowTests='IndependentViewingTableAndFilmReopen';R53CmsClosureTests='ManagedFilmPersistentSampleReopens';CanvasPhotoPreviewTests='IndependentLargePhotoReopenAndExplicitUpdate';ColorToolsFilmWorkflowTests='IndependentProcessWideToolsAndFilmReopen'}
  foreach($name in ($roots.Keys | Sort-Object)){
   if($name -in @('CanvasFavoriteAppAcceptanceTests','CompanyCanvasWorkflowTests')){continue}
   $dir=Join-Path $Root "isolated/$name";Set-Isolation $dir;Set-Outputs (Join-Path $dir 'outputs')
   $filter="FullyQualifiedName~.$name."
   if($name -eq 'R53CmsClosureTests'){
    $privateMethods='FullyQualifiedName~NaturalDerivativeJpegAndExportTimingRetainsIndependentSamples|FullyQualifiedName~ActualManagedUserExportCommandTotalsAndEncodedToolGamutBoundaries'
    Run-Test 'RAWSelectionAssistant.WpfTests' (Join-Path $dir 'private-input-blocked') $privateMethods
    $env:KITAO_CMS_CLOSURE=Join-Path $dir 'outputs/R53CmsClosureTests'
    $filter+='&FullyQualifiedName!~NaturalDerivativeJpegAndExportTimingRetainsIndependentSamples&FullyQualifiedName!~ActualManagedUserExportCommandTotalsAndEncodedToolGamutBoundaries'
   }
   if($reopen.ContainsKey($name)){
    Run-Test 'RAWSelectionAssistant.WpfTests' (Join-Path $dir 'pass0') "$filter&FullyQualifiedName!~$($reopen[$name])"
    if($name -eq 'R53CmsClosureTests'){$env:KITAO_CMS_REOPEN_SESSION=Get-ChildItem (Join-Path $dir 'outputs') -Filter workflow.ptstudio.json -Recurse | Select-Object -First 1 -ExpandProperty FullName}
    if($name -eq 'ColorToolsFilmWorkflowTests'){$prior=Get-ChildItem (Join-Path $dir 'outputs') -Filter 'wide-tools.ptstudio.json' -Recurse | Select-Object -First 1;if($prior){$env:KITAO_COLOR_TOOLS_REOPEN=$prior.DirectoryName}}
    Run-Test 'RAWSelectionAssistant.WpfTests' (Join-Path $dir 'pass1') "FullyQualifiedName~.$name.$($reopen[$name])"
   }else{Run-Test 'RAWSelectionAssistant.WpfTests' (Join-Path $dir 'pass0') $filter}
  }
  $groups=@(
   @('company','CompanyCanvasWorkflowTests','CompleteAppCreateMixedCanvasSaveAndInsertFixedSnapshot','IndependentCompleteAppReopenEditAndManuallyUpdateSnapshot','ThirdCompleteAppReopenKeepsBothSnapshotIdentitiesAndLayerStates','BusyLibraryReportsInlineAndPreservesCurrentCanvas','LinkedBookingContinuePlanningClosesSavedOverlayAndKeepsProjectIdentity'),
   @('favorite','CanvasFavoriteAppAcceptanceTests','Phase1FavoriteViaVisibleMaterialShelf','Phase2RestartFilterFavoriteAddAndSave','Phase3ReopenProjectExportAlphaAndUnfavorite'),
   @('usage','CanvasFavoriteAppAcceptanceTests','UsedPhase1AddRemoveMultiplicityUndoRedoAndSave','UsedPhase2RestartSwitchCanvasAndUnfavoriteKeepsUsage','UsedPhase3SwitchLibraryRestoreOriginalAndExport'),
   @('http','CanvasFavoriteAppAcceptanceTests','HttpPhase1OfflineDraftAndProxyPersist','HttpPhase2RestartUploadPublishAndCopyLink','HttpConvergedRejectsWrongProjectReceiptOverHttp','HttpPhase3RefreshConfirmedResultAndSyncWorkflow','HttpConvergedReopenReturnsToSameWorkflow','HttpPhase4ReopenPersistsConfirmedResultAndRevoke')
  )
  foreach($group in $groups){
   $name=$group[1];$dir=Join-Path $Root "isolated/$($group[0])";Set-Isolation $dir;Set-Outputs (Join-Path $dir 'outputs')
   foreach($method in $group[2..($group.Length-1)]){Run-Test 'RAWSelectionAssistant.WpfTests' (Join-Path $dir $method) "FullyQualifiedName=RAWSelectionAssistant.WpfTests.$name.$method"}
  }
 }
}finally{
 Get-ChildItem Env: | Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART)'} | ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
 foreach($pair in $original.GetEnumerator()){[Environment]::SetEnvironmentVariable($pair.Key,$pair.Value)}
}
