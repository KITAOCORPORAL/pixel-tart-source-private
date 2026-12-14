param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Previous)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($Root)
$product="$root/unpacked/GuangJing-x64"
$desk=[Environment]::GetFolderPath('DesktopDirectory')
$entry="$env:LOCALAPPDATA/GuangJingRC6Workbench"
$shortcut=Join-Path $desk '光镜 RC6 工作台.lnk'
$current=Get-Content "$entry/profile.json" -Raw|ConvertFrom-Json
$manifest=Get-Content "$root/package.json" -Raw|ConvertFrom-Json
$old=Get-Content "$Previous/package.json" -Raw|ConvertFrom-Json
if((Test-Path "$entry/active.json") -or $current.sourceCommit -ne $old.sourceCommit -or (Get-FileHash $shortcut).Hash -ne (Get-Content "$Previous/entry-smoke.json" -Raw|ConvertFrom-Json).shortcutSha256){throw 'Workbench state changed'}
foreach($it in $manifest.binarySha256.psobject.Properties){if((Get-FileHash "$product/$($it.Name)").Hash -ne $it.Value){throw 'Manifest mismatch'}}
$version=(Get-Item "$product/KitaoPhotoSelector.exe").VersionInfo.ProductVersion
if ($version -ne "2.3.0+$($manifest.sourceCommit)"){throw 'Version mismatch'}
$backup=New-Item -ItemType Directory -Path "$root/entry-backup"
Copy-Item -LiteralPath $shortcut,"$entry/profile.json" -Destination $backup
$current.productDirectory=(Resolve-Path $product).Path
$current.productVersion=$version
$current.sourceCommit=$manifest.sourceCommit
$current.sha256=$manifest.binarySha256
[IO.File]::WriteAllText("$entry/profile.json",($current|ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false))
$shell=New-Object -ComObject WScript.Shell
$link=$shell.CreateShortcut($shortcut)
$link.IconLocation=(Join-Path $current.productDirectory 'KitaoPhotoSelector.exe')+',0'
$link.Save()
$smoke="$PSScriptRoot/../../20261213/evidence/workbench-entry"
dotnet build "$smoke/EntrySmoke.csproj" -c Release --artifacts-path "$root/entry-build" -o "$root/entry-tools" -p:NuGetAudit=false --nologo *> "$root/entry-build.log"
if($LASTEXITCODE){throw 'Entry tool build failed'}
python -B "$smoke/../workbench/desktop.py" -- "$root/entry-tools/EntrySmoke.exe" $shortcut $entry "$product/KitaoPhotoSelector.exe" "$root/entry-smoke.json"
if($LASTEXITCODE){throw 'Entry check failed'}
Get-Content "$root/entry-smoke.json" -Raw | ConvertFrom-Json|Select-Object status,workbenchVisible,appExitCode,normalCloseMs,activeRetired
