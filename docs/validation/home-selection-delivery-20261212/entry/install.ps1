[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Case,
    [Parameter(Mandatory)][string]$DeliveryResult,
    [string]$ProductDir = 'ordinary-published',
    [string]$ServiceDir = 'selection-service',
    [Parameter(Mandatory)][string]$RunRoot,
    [string]$ShortcutFileName = '打开光镜送选与交付测试.lnk',
    [string]$Python = 'python',
    [switch]$ManualMixedRaw
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $RunRoot).Path
$casePath = (Resolve-Path -LiteralPath $Case).Path
$proof = (Resolve-Path -LiteralPath $DeliveryResult).Path
$entry = Join-Path $root 'entry'
$product = Join-Path ([IO.Path]::GetFullPath($ProductDir, $root)) 'KitaoPhotoSelector.exe'
$launcher = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'open_candidate.py')).Path
$linkPath = & (Join-Path $PSScriptRoot 'shortcut_path.ps1') -FileName $ShortcutFileName
$name = [IO.Path]::GetFileNameWithoutExtension($linkPath)
$version = (Get-Item -LiteralPath $product).VersionInfo.ProductVersion
$python = (Get-Command $Python -CommandType Application).Source
$profileArgs = @($root, $casePath, $proof, $version, '--product-dir', $ProductDir, '--service-dir', $ServiceDir)
if ($ManualMixedRaw) { $profileArgs += '--manual-mixed-raw' }
$profile = & $python -B (Join-Path $PSScriptRoot 'raw_case.py') @profileArgs
if ($LASTEXITCODE -ne 0) { throw 'The verified RAW project and delivery receipt are required.' }
$pythonw = & $python -B -c "import psutil, sys; from pathlib import Path; launcher = Path(sys.executable).with_name('pythonw.exe'); launcher.stat(); print(launcher)"
if ($LASTEXITCODE -ne 0) { throw 'The launcher requires the Windows Python interpreter with psutil.' }
$scriptPath = Join-Path $entry 'open_candidate.py'
$profilePath = Join-Path $entry 'profile.json'
$linkArgs = '-B "{0}" --profile "{1}"' -f $scriptPath, $profilePath
$shell = New-Object -ComObject WScript.Shell
if (Test-Path -LiteralPath $linkPath) {
    $existing = $shell.CreateShortcut($linkPath)
    if ($existing.TargetPath -ne $pythonw -or $existing.Arguments -cne $linkArgs) { throw 'The existing RAW shortcut belongs to another installation.' }
}
if (Test-Path -LiteralPath (Join-Path $entry 'active.json')) { throw 'The entry still has an active-run receipt. Close the verified instance and retry; do not overwrite its profile.' }
if ((Test-Path -LiteralPath $profilePath) -and
    (Get-Content -LiteralPath $profilePath -Raw -Encoding utf8).TrimEnd() -cne $profile) {
    throw 'The entry directory belongs to another verified case or build. Use a new RunRoot.'
}
[void][IO.Directory]::CreateDirectory($entry)
$stage = Join-Path $entry ('.install-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)
$temporaryLink = Join-Path $stage $ShortcutFileName
try {
    Copy-Item -LiteralPath $launcher -Destination (Join-Path $stage 'open_candidate.py')
    Copy-Item -LiteralPath $proof -Destination (Join-Path $stage 'verified-delivery.json')
    [IO.File]::WriteAllText((Join-Path $stage 'profile.json'), ($profile + "`n"), [Text.UTF8Encoding]::new($false))
    $link = $shell.CreateShortcut($temporaryLink)
    $link.TargetPath = $pythonw
    $link.Arguments = $linkArgs
    $link.WorkingDirectory = $entry
    $link.IconLocation = $product + ',0'
    $link.Description = $name
    $link.Save()
    foreach ($file in 'open_candidate.py','verified-delivery.json','profile.json') {
        [IO.File]::Move((Join-Path $stage $file), (Join-Path $entry $file), $true)
    }
    Copy-Item -LiteralPath $temporaryLink -Destination $linkPath -Force
    $deployed = $shell.CreateShortcut($linkPath)
    if ($deployed.TargetPath -ne $pythonw -or $deployed.Arguments -cne $linkArgs) { throw 'Shortcut target readback failed.' }
    Write-Output $linkPath
} finally {
    foreach ($file in $ShortcutFileName,'open_candidate.py','verified-delivery.json','profile.json') {
        $temporary = Join-Path $stage $file
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary }
    }
    [IO.Directory]::Delete($stage)
}
