[CmdletBinding()]
param(
 [Parameter(Mandatory)][string]$Release,
 [Parameter(Mandatory)][string]$Output,
 [string]$Python='python.exe'
)
$ErrorActionPreference='Stop'
$Release=(Resolve-Path -LiteralPath $Release).Path
$Output=[IO.Path]::GetFullPath($Output)
$manifest=Get-Content -LiteralPath (Join-Path $Release 'package.json') -Raw|ConvertFrom-Json
$product=(Resolve-Path -LiteralPath (Join-Path $Release 'unpacked/GuangJing-x64')).Path
$desktop=[Environment]::GetFolderPath('DesktopDirectory')
$entry=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'GuangJingRC82HomeWorkbench'
$shortcut=Join-Path $desktop '光镜 RC8.2 家庭工作流版.lnk'
if((Test-Path -LiteralPath $Output) -or (Test-Path -LiteralPath $entry) -or (Test-Path -LiteralPath $shortcut)){throw 'Use a fresh output and RC8 entry; preserve every existing entry.'}
if($manifest.sourceCommit -cnotmatch '^[a-f0-9]{40}$' -or !$manifest.verifiedEveryFile -or $manifest.configuration -ne 'Release win-x64 self-contained'){throw 'Verified ordinary self-contained release required'}
foreach($part in $manifest.binarySha256.PSObject.Properties){if((Get-FileHash -LiteralPath (Join-Path $product $part.Name)).Hash.ToLowerInvariant() -cne $part.Value){throw 'Release binary mismatch'}}
if((Get-Item -LiteralPath (Join-Path $product 'KitaoPhotoSelector.exe')).VersionInfo.ProductVersion -cne ('2.3.0+'+$manifest.sourceCommit)){throw 'Frozen release version differs'}
$py=@(Get-Command $Python -CommandType Application)[0].Source
$pythonw=Join-Path (Split-Path -Parent $py) 'pythonw.exe'
if(!(Test-Path -LiteralPath $pythonw)){throw 'Existing pythonw required for the isolated entry'}
$prior=@(Get-ChildItem -LiteralPath $desktop -Filter '*.lnk' -File |ForEach-Object {[ordered]@{name=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant()}})
New-Item -ItemType Directory -Path $Output | Out-Null
$prior|ConvertTo-Json -Depth 3|Set-Content -LiteralPath (Join-Path $Output 'previous-shortcuts.json') -Encoding utf8NoBOM
$sourceTools=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../20261213/evidence/workbench-entry')).Path
$desktopTools=(Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../20261213/evidence/workbench')).Path
& dotnet build (Join-Path $PSScriptRoot 'EntrySmoke8.csproj') -c Release --artifacts-path (Join-Path $Output 'build') -o (Join-Path $Output 'bin') -p:NuGetAudit=false --nologo *> (Join-Path $Output 'build.log')
if($LASTEXITCODE){throw 'Smoke tool build failed before installing entry'}
& (Join-Path $sourceTools 'install.ps1') -Product $product -Python $py -SourceCommit $manifest.sourceCommit -PackageManifest (Join-Path $Release 'package.json') -ExperienceFolder 'GuangJingRC82HomeWorkbench' -ShortcutName '光镜 RC8.2 家庭工作流版.lnk'
if((Test-Path -LiteralPath (Join-Path $entry 'active.json')) -or !(Test-Path -LiteralPath $shortcut)){throw 'Unexpected entry state'}
& $py -B (Join-Path $desktopTools 'desktop.py') -- (Join-Path $Output 'bin/EntrySmoke8.exe') $shortcut $entry (Join-Path $product 'KitaoPhotoSelector.exe') (Join-Path $Output 'entry-smoke.json') *> (Join-Path $Output 'smoke-launcher.log')
if($LASTEXITCODE){throw 'Entry smoke failed; preserve the new entry and diagnostics for investigation'}
foreach($previous in $prior){if((Get-FileHash -LiteralPath (Join-Path $desktop $previous.name)).Hash.ToLowerInvariant() -cne $previous.sha256){throw 'Previous shortcut changed'}}
$env:RC82_ENTRY=$entry
$env:RC82_ENTRY_OUTPUT=$Output
$env:RC82_ENTRY_PACKAGE=Join-Path $Release 'package.json'
& $py -B (Join-Path $PSScriptRoot 'verify-entry.py')
if($LASTEXITCODE){throw 'Entry data verification failed'}
Get-Content -LiteralPath (Join-Path $Output 'entry-summary.json') -Raw
