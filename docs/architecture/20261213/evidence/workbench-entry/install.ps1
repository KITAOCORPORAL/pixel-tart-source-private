param(
 [Parameter(Mandatory)][string]$Product,
 [string]$Python='python',
 [ValidatePattern('^[0-9a-f]{40}$')][string]$SourceCommit='2f2d506b2a826087a6f5076669fa7aeb203a5108',
 [string]$PackageManifest,
 [ValidatePattern('^[A-Za-z0-9_-]+$')][string]$ExperienceFolder='GuangJing1213RC3Workbench',
 [string]$ShortcutName='光镜 1213 RC3 工作台.lnk'
)
$ErrorActionPreference='Stop'
if($ShortcutName -ne [IO.Path]::GetFileName($ShortcutName) -or [IO.Path]::GetExtension($ShortcutName) -ine '.lnk' -or $ShortcutName.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0){throw 'ShortcutName must be one .lnk filename'}
$experience=Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) $ExperienceFolder
$shortcut=Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) $ShortcutName
if((Test-Path -LiteralPath $experience) -or (Test-Path -LiteralPath $shortcut)){throw 'New workbench experience root and shortcut must not already exist'}
$productRoot=(Resolve-Path -LiteralPath $Product).Path
$expected=[ordered]@{
 'KitaoPhotoSelector.exe'='2d6ada0de7140bcc3d2fea79c1a3b162c44a5096154df49b22747d3a696b6335'
 'KitaoPhotoSelector.dll'='e4ebc60bf80344776d6a6923417f95753bf5266a5e82a088df0d4720b2f6ec51'
 'RAWSelectionAssistant.Core.dll'='0e92388f440778505f779ec28326dd8568ae13b7c4dac7b36502be08b0ddf9ad'
 'PixelTart.Modules.AssetLibrary.dll'='7c0cb5700291645b47092d39072616ab1fb24c6fd935f3d656fa999f3f0cbd0f'
}
if($PackageManifest){
 $manifest=Get-Content -LiteralPath (Resolve-Path -LiteralPath $PackageManifest).Path -Raw -Encoding utf8 | ConvertFrom-Json
 if($manifest.sourceCommit -cne $SourceCommit){throw 'Package manifest sourceCommit does not match the requested full source hash'}
 $expected=[ordered]@{}
 foreach($name in @('KitaoPhotoSelector.exe','KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll','PixelTart.Modules.AssetLibrary.dll')){
  $property=$manifest.binarySha256.PSObject.Properties[$name]
  if(!$property -or $property.Value -cnotmatch '^[0-9a-f]{64}$'){throw 'Manifest must provide binarySha256 for all four product binaries'}
  $expected[$name]=$property.Value
 }
}elseif($SourceCommit -cne '2f2d506b2a826087a6f5076669fa7aeb203a5108'){
 throw 'A new source hash requires an explicit verified PackageManifest'
}
if($SourceCommit -cne '2f2d506b2a826087a6f5076669fa7aeb203a5108' -and ($ExperienceFolder -eq 'GuangJing1213RC3Workbench' -or $ShortcutName -eq '光镜 1213 RC3 工作台.lnk')){throw 'A new candidate needs a new experience folder and a new shortcut filename'}
foreach($name in $expected.Keys){if((Get-FileHash -LiteralPath (Join-Path $productRoot $name) -Algorithm SHA256).Hash.ToLowerInvariant() -cne $expected[$name]){throw 'Unexpected product binary'}}
$version=(Get-Item -LiteralPath (Join-Path $productRoot 'KitaoPhotoSelector.exe')).VersionInfo.ProductVersion
if(!$version.EndsWith('+'+$SourceCommit,[StringComparison]::Ordinal)){throw 'Product version does not contain requested full source commit'}
$pythonPath=(Get-Command $Python -CommandType Application | Select-Object -First 1).Source
$pythonw=Join-Path (Split-Path -Parent $pythonPath) 'pythonw.exe'
if(!(Test-Path -LiteralPath $pythonw)){throw 'Installed pythonw is required'}
New-Item -ItemType Directory -Path $experience,(Join-Path $experience 'runtime'),(Join-Path $experience 'local'),(Join-Path $experience 'temp') | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'launch_workbench.py') -Destination (Join-Path $experience 'launch_workbench.py')
$profile=[ordered]@{experienceDirectory=$experience;productDirectory=$productRoot;productVersion=$version;sourceCommit=$SourceCommit;sha256=$expected}
[IO.File]::WriteAllText((Join-Path $experience 'profile.json'),($profile|ConvertTo-Json -Depth 5),[Text.UTF8Encoding]::new($false))
# Only new isolated preferences; no old project or account data is imported.
$settings=[ordered]@{LastPrimaryPage='Workbench';OnboardingVersion=1;OnboardingLegacyUser=$true;OnboardingUpgradeOfferShown=$true;Weather=@{Enabled=$false;AutoRefreshEnabled=$false}}
[IO.File]::WriteAllText((Join-Path $experience 'runtime/settings.json'),($settings|ConvertTo-Json -Depth 4),[Text.UTF8Encoding]::new($false))
$shell=New-Object -ComObject WScript.Shell
$link=$shell.CreateShortcut($shortcut);$link.TargetPath=$pythonw
$link.Arguments='-B "{0}"' -f (Join-Path $experience 'launch_workbench.py')
$link.WorkingDirectory=$experience;$link.IconLocation=(Join-Path $productRoot 'KitaoPhotoSelector.exe')+',0'
$link.Description='光镜工作台：独立持久数据，无演示项目，无回归内存停止器'
$link.WindowStyle=7;$link.Save()
$check=$shell.CreateShortcut($shortcut)
if($check.TargetPath -ne $pythonw -or $check.Arguments -cne $link.Arguments){throw 'Shortcut readback mismatch'}
Write-Output 'Installed new isolated workbench shortcut; existing entries preserved.'
