param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Use a new empty run root'}
New-Item -ItemType Directory -Path $Root | Out-Null
$env:PIXEL_TART_ISOLATED_RUNTIME='1'; $env:KITAO_TEST_RESOURCE_ROOT=$pwd.Path
$groups=@(
 @('WorkspaceSaveRecoveryTests','KITAO_WORKSPACE_RECOVERY_ROOT','IndependentProcessReopens',''),
 @('PlanningCanvasConsistencyTests','KITAO_PLANNING_CANVAS_ROOT','IndependentReopenPreserves',''),
 @('PlanningSummaryCanvasSnapshotTests','KITAO_SUMMARY_CANVAS_ROOT','',''),
 @('LighttableReclaimTests','KITAO_LIGHTTABLE_RECLAIM_ROOT','',''),
 @('R54DevelopedStageTests','KITAO_STAGE_IDENTITY','IndependentStageReopen',''),
 @('R54HomeDesignFixTests','KITAO_R54_HOME_FIX','IndependentReopenRetainsSelected',''),
 @('R54StageLayoutTests','KITAO_STAGE_UI','',''),
 @('LightTableWorkflowTests','KITAO_LIGHTTABLE_ROOT','IndependentViewingTableAndFilmReopen','&FullyQualifiedName!~AuthorizedTenAndHundred'),
 @('R53CmsClosureTests','KITAO_CMS_CLOSURE','ManagedFilmPersistentSampleReopens','&FullyQualifiedName!~NaturalDerivativeJpeg&FullyQualifiedName!~ActualManagedUserExport'),
 @('CanvasPhotoPreviewTests','KITAO_CANVAS_PHOTO_ROOT','IndependentLargePhotoReopen','&FullyQualifiedName!~AuthorizedLargePhotoCapture')
)
foreach($group in $groups){
 $name,$variable,$next,$omit=$group; $base=Join-Path $Root $name
 $env:PIXEL_TART_ISOLATED_RUNTIME_ROOT=Join-Path $base 'runtime'; $env:TMP=$env:TEMP=Join-Path $base 'temp'; $out=Join-Path $base 'out'
 New-Item -ItemType Directory -Path $out,$env:TEMP,$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT | Out-Null
 [Environment]::SetEnvironmentVariable($variable,$out)
 $filters=@("FullyQualifiedName~.$name.$omit")
 if($next){$filters=@("FullyQualifiedName~.$name.$omit&FullyQualifiedName!~$next","FullyQualifiedName~.$name.$next")}
 for($i=0;$i -lt $filters.Length;$i++){
   if($i -and $name -eq 'R53CmsClosureTests'){$env:KITAO_CMS_REOPEN_SESSION=Get-ChildItem $out -Filter workflow.ptstudio.json -Recurse | Select-Object -First 1 -ExpandProperty FullName}
   $dir=Join-Path $base "pass$i"; New-Item -ItemType Directory -Path $dir | Out-Null
   dotnet test tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj -c Release --no-build --nologo --filter $filters[$i] --logger 'trx;LogFileName=run.trx' --results-directory $dir --blame-hang --blame-hang-timeout 4m --blame-hang-dump-type none *> "$dir/test.log"
   "$name $i $LASTEXITCODE" | Tee-Object -FilePath "$Root/status.txt" -Append
   Get-Content "$dir/test.log" -Tail 1
 }
}
