param([Parameter(Mandatory)][string]$SourceCommit,[Parameter(Mandatory)][string]$Executable,[Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Fixtures)
$ErrorActionPreference='Stop'
if(!(($env:KITAO_QA_CREATED_DESKTOP ?? '').StartsWith('KitaoQA_'))){throw 'Run on the private desktop launcher'}
if((git rev-parse HEAD).Trim() -ne $SourceCommit){throw 'Frozen source differs'}
$Root=[IO.Path]::GetFullPath($Root);$Executable=(Resolve-Path -LiteralPath $Executable).Path
if(Test-Path -LiteralPath $Root){throw 'Fresh evidence root required'}
New-Item -ItemType Directory -Path $Root|Out-Null
$states=@('MainWindow','AssetLibraryGrid','AssetFilter','AssetContextMenu','AssetViewer','CalendarBookingAssets','AssetInspirationCollection','AssetRecentLibraries')
$Fixtures=(Resolve-Path -LiteralPath $Fixtures).Path
$source=@(Get-ChildItem -LiteralPath $Fixtures -File|Sort-Object Name|ForEach-Object {"$($_.Name):$((Get-FileHash $_.FullName).Hash)"})
$env:PIXEL_TART_ASSET_LIBRARY_DEMO_DIR=$Fixtures
$rows=@()
foreach($state in $states){
 $profile=Join-Path $Root "$state/runtime";New-Item -ItemType Directory -Path $profile -Force|Out-Null
 $image=Join-Path $Root "$state.png";$metadata=Join-Path $Root "$state.json"
 [ordered]@{State=$state;Theme='Dark';Width=1920;Height=1080;SidebarCollapsed=$false;OutputPath=$image;MetadataPath=$metadata;DpiScale=1.75;DpiX=168;DpiY=168;PhysicalWidth=3360;PhysicalHeight=1890}|ConvertTo-Json|Set-Content "$profile/ui-review-state.json" -Encoding utf8NoBOM
 $env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT=$profile;$env:PIXEL_TART_HUMAN_ACCEPTANCE='0';$env:PIXEL_TART_RC12_PRODUCT_HARNESS='1';$env:PIXEL_TART_ACCEPTANCE_ROOT=$profile;$env:PIXEL_TART_SOURCE_COMMIT=$SourceCommit
 $p=Start-Process -FilePath $Executable -WindowStyle Hidden -PassThru
 try{
  $until=[DateTime]::UtcNow.AddSeconds(60)
  while((!(Test-Path -LiteralPath $image) -or !(Test-Path -LiteralPath $metadata)) -and [DateTime]::UtcNow -lt $until){if($p.HasExited){throw 'Capture exited early'};Start-Sleep -Milliseconds 150}
  if(!(Test-Path -LiteralPath $metadata)){throw 'Capture timed out'}
  $m=Get-Content $metadata -Raw|ConvertFrom-Json;if(!$m.passed){throw 'Layout validation failed'}
  if(!$p.WaitForExit(5000)){[void]$p.CloseMainWindow();[void]$p.WaitForExit(5000)}
  $forced=$false
  if(!$p.HasExited){$p.Kill();$p.WaitForExit();$forced=$true}
  if(!$p.HasExited){throw 'Owned capture did not exit'}
  $rows+=[ordered]@{state=$state;dpi=175;passed=$true;processExited=$true;captureHostTerminated=$forced;processExitCode=$p.ExitCode;imageSHA256=(Get-FileHash $image).Hash;metadataSHA256=(Get-FileHash $metadata).Hash;imageBytes=(Get-Item $image).Length;path=$image;metadata=$metadata}
 }finally{if(!$p.HasExited){$p.Kill();$p.WaitForExit()};$p.Dispose()}
}
$after=@(Get-ChildItem -LiteralPath $Fixtures -File|Sort-Object Name|ForEach-Object {"$($_.Name):$((Get-FileHash $_.FullName).Hash)"})
if(Compare-Object $source $after){throw 'Synthetic originals changed'}
[ordered]@{sourceCommit=$SourceCommit;sourceFilesUnchanged=$true;count=$rows.Count;physicalDisplayAcceptance='NOT_RUN';captures=$rows}|ConvertTo-Json -Depth 8|Set-Content "$Root/receipt.private.json" -Encoding utf8NoBOM
Write-Output 'PASS: eight logical 175 percent states'
