[CmdletBinding()]
param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$PreviousRelease,[Parameter(Mandatory)][string]$PreviousSmoke,[Parameter(Mandatory)][string]$Output,[string]$Python='python.exe',[Parameter(Mandatory)][string]$PsutilDirectory)
$ErrorActionPreference='Stop'
$Release=(Resolve-Path -LiteralPath $Release).Path;$PreviousRelease=(Resolve-Path -LiteralPath $PreviousRelease).Path;$PreviousSmoke=(Resolve-Path -LiteralPath $PreviousSmoke).Path;$Output=[IO.Path]::GetFullPath($Output)
$entry=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'GuangJingRC82HomeWorkbench'
$desktop=[Environment]::GetFolderPath('DesktopDirectory');$shortcut=Join-Path $desktop '光镜 RC8.2 家庭工作流版.lnk';$profile=Join-Path $entry 'profile.json'
$old=Get-Content (Join-Path $PreviousRelease 'package.json') -Raw|ConvertFrom-Json;$next=Get-Content (Join-Path $Release 'package.json') -Raw|ConvertFrom-Json;$smoke=Get-Content $PreviousSmoke -Raw|ConvertFrom-Json;$current=Get-Content $profile -Raw|ConvertFrom-Json
$product=(Resolve-Path -LiteralPath (Join-Path $Release 'unpacked/GuangJing-x64')).Path
$priorProduct=(Resolve-Path -LiteralPath (Join-Path $PreviousRelease 'unpacked/GuangJing-x64')).Path
if((Test-Path $Output) -or (Test-Path (Join-Path $entry 'active.json')) -or $current.sourceCommit -ne $old.sourceCommit -or $current.productDirectory -ne $priorProduct -or $current.experienceDirectory -ne $entry -or $smoke.status -ne 'PASS' -or $smoke.sourceCommit -ne $old.sourceCommit -or $smoke.shortcutSha256 -ne (Get-FileHash $shortcut).Hash.ToLowerInvariant()){throw 'Previous RC8.2 ownership differs; preserve user changes'}
if($old.sourceCommit -eq $next.sourceCommit -or !$next.verifiedEveryFile -or $next.sourceCommit -cnotmatch '^[a-f0-9]{40}$' -or (Get-Item (Join-Path $product 'KitaoPhotoSelector.exe')).VersionInfo.ProductVersion -cne ('2.3.0+'+$next.sourceCommit)){throw 'Invalid new candidate'}
foreach($n in $old.binarySha256.PSObject.Properties.Name){if($current.sha256.$n -ne $old.binarySha256.$n -or (Get-FileHash (Join-Path $product $n)).Hash.ToLowerInvariant() -ne $next.binarySha256.$n){throw 'Binary mismatch'}}
$py=@(Get-Command $Python -CommandType Application)[0].Source
$env:PYTHONPATH=$PsutilDirectory
& $py -B (Join-Path $PSScriptRoot 'check-idle.py') $entry $priorProduct $product
if($LASTEXITCODE){throw 'Entry is not idle; preserve all data and processes'}
foreach($n in $old.binarySha256.PSObject.Properties.Name){if((Get-FileHash (Join-Path $priorProduct $n)).Hash.ToLowerInvariant() -ne $old.binarySha256.$n){throw 'Prior candidate changed'}}
function WorkspaceSnapshot {
 $rows=foreach($name in @('runtime','local')){
  $folder=Join-Path $entry $name
  if(Test-Path -LiteralPath $folder){Get-ChildItem -LiteralPath $folder -File -Recurse|ForEach-Object {[ordered]@{path=[IO.Path]::GetRelativePath($entry,$_.FullName);bytes=$_.Length;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant()}}}
 }
 ConvertTo-Json -Depth 4 -Compress -InputObject @($rows|Sort-Object {$_.path})
}
$workspaceBefore=WorkspaceSnapshot
$tools=(Resolve-Path (Join-Path $PSScriptRoot '../../../20261213/evidence/workbench-entry')).Path
if((Get-FileHash (Join-Path $entry 'launch_workbench.py')).Hash -ne (Get-FileHash (Join-Path $tools 'launch_workbench.py')).Hash){throw 'Launcher changed'}
$prior=@(Get-ChildItem -LiteralPath $desktop -Filter '*.lnk' -File|Where-Object {$_.FullName -ne $shortcut}|ForEach-Object {[ordered]@{name=$_.Name;sha256=(Get-FileHash $_.FullName).Hash.ToLowerInvariant()}})
New-Item -ItemType Directory -Path $Output,(Join-Path $Output 'backup')|Out-Null;Copy-Item -LiteralPath $shortcut,$profile,(Join-Path $entry 'launch_workbench.py') -Destination (Join-Path $Output 'backup');$workspaceBefore|Set-Content (Join-Path $Output 'workspace-before.private.json') -Encoding utf8NoBOM;$prior|ConvertTo-Json -Depth 3|Set-Content (Join-Path $Output 'previous-shortcuts.json') -Encoding utf8NoBOM
& dotnet build (Join-Path $PSScriptRoot 'EntrySmoke8.csproj') -c Release --artifacts-path (Join-Path $Output 'build') -o (Join-Path $Output 'bin') -p:NuGetAudit=false --nologo *> (Join-Path $Output 'build.log');if($LASTEXITCODE){throw 'Smoke tool build failed'}
$linkBefore=(New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
$priorLink=[ordered]@{target=$linkBefore.TargetPath;arguments=$linkBefore.Arguments;workingDirectory=$linkBefore.WorkingDirectory;description=$linkBefore.Description}
$priorLink|ConvertTo-Json|Set-Content (Join-Path $Output 'link-before.json') -Encoding utf8NoBOM
$current.productDirectory=$product;$current.sourceCommit=$next.sourceCommit;$current.productVersion='2.3.0+'+$next.sourceCommit;$current.sha256=$next.binarySha256
if((Test-Path (Join-Path $entry 'active.json')) -or (Get-FileHash $shortcut).Hash.ToLowerInvariant() -ne $smoke.shortcutSha256 -or (Get-FileHash $profile).Hash -ne (Get-FileHash (Join-Path $Output 'backup/profile.json')).Hash){throw 'Entry changed while preparing smoke tool'}
$temp=Join-Path $entry ('profile-'+[guid]::NewGuid().ToString('N')+'.tmp');[IO.File]::WriteAllText($temp,($current|ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false));$py=@(Get-Command $Python -CommandType Application)[0].Source
& $py -B (Join-Path $PSScriptRoot 'check-idle.py') $entry $priorProduct $product
if($LASTEXITCODE){throw 'Entry became active before publication'}
& $py -B (Join-Path $PSScriptRoot 'publish-profile.py') $entry $temp (Join-Path $Output 'backup/profile.json') (Join-Path $PreviousRelease 'package.json') (Join-Path $Release 'package.json')
if($LASTEXITCODE){throw 'Atomic profile publication refused; original backup retained'}
$shell=New-Object -ComObject WScript.Shell;$link=$shell.CreateShortcut($shortcut);$link.IconLocation=(Join-Path $product 'KitaoPhotoSelector.exe')+',0';$link.Save()
$linkAfter=(New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
if($linkAfter.TargetPath -ne $priorLink.target -or $linkAfter.Arguments -cne $priorLink.arguments -or $linkAfter.WorkingDirectory -ne $priorLink.workingDirectory -or $linkAfter.Description -ne $priorLink.description){throw 'Shortcut command changed unexpectedly'}
$py=@(Get-Command $Python -CommandType Application)[0].Source
if((WorkspaceSnapshot) -cne $workspaceBefore){throw 'Workspace changed during entry update; preserve backup and investigate'}
[ordered]@{oldSource=$old.sourceCommit;newSource=$next.sourceCommit;workspaceUnchangedBeforeSmoke=$true;oldReleaseRetained=$true;profileBackupSha256=(Get-FileHash (Join-Path $Output 'backup/profile.json')).Hash.ToLowerInvariant();shortcutBackupSha256=(Get-FileHash (Join-Path $Output ('backup/'+[IO.Path]::GetFileName($shortcut)))).Hash.ToLowerInvariant()}|ConvertTo-Json|Set-Content (Join-Path $Output 'switch.json') -Encoding utf8NoBOM
& $py -B (Join-Path $tools '../workbench/desktop.py') -- (Join-Path $Output 'bin/EntrySmoke8.exe') $shortcut $entry (Join-Path $product 'KitaoPhotoSelector.exe') (Join-Path $Output 'entry-smoke.json') *> (Join-Path $Output 'smoke-launcher.log');if($LASTEXITCODE){throw 'Entry update smoke failed; backups preserved'}
foreach($item in $prior){if((Get-FileHash (Join-Path $desktop $item.name)).Hash.ToLowerInvariant() -ne $item.sha256){throw 'Other shortcut changed'}}
$verified=Get-Content (Join-Path $Output 'entry-smoke.json') -Raw|ConvertFrom-Json;$verified|Add-Member -NotePropertyName sourceCommit -NotePropertyValue $next.sourceCommit;$verified|Add-Member -NotePropertyName priorShortcutsUnchanged -NotePropertyValue $true;$verified|ConvertTo-Json -Depth 6|Set-Content (Join-Path $Output 'entry-summary.json') -Encoding utf8NoBOM
