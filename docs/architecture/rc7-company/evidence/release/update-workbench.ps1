[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Release,
    [Parameter(Mandatory)][string]$Previous,
    [Parameter(Mandatory)][string]$Sdk
)
$ErrorActionPreference = 'Stop'
$Release = (Resolve-Path -LiteralPath $Release).Path
$Previous = (Resolve-Path -LiteralPath $Previous).Path
$tools = (Resolve-Path -LiteralPath "$PSScriptRoot/../../../20261213/evidence").Path
$entry = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'GuangJingRC7CompanyWorkbench'
$shortcut = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) '光镜 RC7 色彩工作台.lnk'
$profilePath = Join-Path $entry 'profile.json'
$product = (Resolve-Path -LiteralPath "$Release/unpacked/GuangJing-x64").Path
$before = Get-Content -Raw -LiteralPath "$Previous/package.json" | ConvertFrom-Json
$priorSmoke = Get-Content -Raw -LiteralPath "$Previous/entry-smoke.json" | ConvertFrom-Json
$package = Get-Content -Raw -LiteralPath "$Release/package.json" | ConvertFrom-Json
$current = Get-Content -Raw -LiteralPath $profilePath | ConvertFrom-Json
$profileHash = (Get-FileHash -LiteralPath $profilePath).Hash
$version = (Get-Item -LiteralPath "$product/KitaoPhotoSelector.exe").VersionInfo.ProductVersion
if ($version -cne "2.3.0+$($package.sourceCommit)" -or $package.sourceCommit -cnotmatch '^[a-f0-9]{40}$' -or
    $package.sourceCommit -eq $before.sourceCommit -or $current.sourceCommit -cne $before.sourceCommit -or
    $current.experienceDirectory -ne $entry -or $current.productDirectory -ne (Resolve-Path "$Previous/unpacked/GuangJing-x64").Path -or
    $priorSmoke.status -ne 'PASS' -or !$package.verifiedEveryFile -or (Test-Path "$Release/entry-smoke.json")) { throw 'Unexpected release or profile' }
foreach ($name in 'KitaoPhotoSelector.exe','KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll','PixelTart.Modules.AssetLibrary.dll') {
    if ($current.sha256.$name -ne $before.binarySha256.$name -or (Get-FileHash -LiteralPath "$product/$name").Hash -ne $package.binarySha256.$name) { throw "Binary mismatch for $name" }
}
if ((Get-FileHash -LiteralPath "$entry/launch_workbench.py").Hash -ne (Get-FileHash -LiteralPath "$tools/workbench-entry/launch_workbench.py").Hash) { throw 'Unexpected launcher' }
$env:DOTNET_ROOT = Split-Path -Parent (Get-Command $Sdk -CommandType Application).Source
& $Sdk build "$tools/workbench-entry/EntrySmoke.csproj" -c Release --artifacts-path "$Release/entry-build" -o "$Release/entry-tools" -p:NuGetAudit=false --nologo *> "$Release/entry-build.log"
if ($LASTEXITCODE) { throw 'Workbench checker build failed' }
if ((Test-Path "$entry/active.json") -or (Get-FileHash -LiteralPath $shortcut).Hash -ne $priorSmoke.shortcutSha256 -or
    (Get-FileHash -LiteralPath $profilePath).Hash -ne $profileHash) { throw 'Entry changed or currently running' }
$backup = New-Item -ItemType Directory -Path "$Release/entry-backup"
Copy-Item -LiteralPath $shortcut,$profilePath -Destination $backup.FullName
$current.productDirectory = $product
$current.productVersion = $version
$current.sourceCommit = $package.sourceCommit
$current.sha256 = $package.binarySha256
$next = Join-Path $entry ("profile-"+[guid]::NewGuid().ToString('N')+'.tmp')
[IO.File]::WriteAllText($next, ($current | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
[IO.File]::Replace($next, $profilePath, (Join-Path $entry ('profile-'+$before.sourceCommit+'.bak')))
$link = (New-Object -ComObject WScript.Shell).CreateShortcut($shortcut)
$link.IconLocation = (Join-Path $product 'KitaoPhotoSelector.exe')+',0'
$link.Save()
python -B "$tools/workbench/desktop.py" -- "$Release/entry-tools/EntrySmoke.exe" $shortcut $entry "$product/KitaoPhotoSelector.exe" "$Release/entry-smoke.json"
if ($LASTEXITCODE) { throw 'Smoke test failed. Inspect the private receipt and preserve the backup.' }
Get-Content -Raw -LiteralPath "$Release/entry-smoke.json"
