[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$ProductDir,
    [string]$ServiceDir,
    [Parameter(Mandatory)][string]$RunRoot,
    [string]$Dotnet = 'dotnet.exe',
    [string]$ShortcutFileName = '打开光镜送选与交付测试.lnk'
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $RunRoot).Path
$entry = Join-Path $root 'entry'
$shortcut = & (Join-Path $PSScriptRoot 'shortcut_path.ps1') -FileName $ShortcutFileName
if (!(Test-Path -LiteralPath $shortcut -PathType Leaf)) { throw 'The requested desktop shortcut has not been installed.' }
$shell = New-Object -ComObject WScript.Shell
$link = $shell.CreateShortcut($shortcut)
$launcher = Join-Path $entry 'open_candidate.py'
$profilePath = Join-Path $entry 'profile.json'
$python = Join-Path (Split-Path -Parent $link.TargetPath) 'python.exe'
if (!(Test-Path -LiteralPath $python -PathType Leaf)) { throw 'The installed launcher Python is missing.' }
$expectedArguments = '-B "{0}" --profile "{1}"' -f $launcher, $profilePath
if ($link.Arguments -cne $expectedArguments -or $link.WorkingDirectory -ne $entry) {
    throw 'The desktop shortcut belongs to a different project entry.'
}
$profile = Get-Content -LiteralPath (Join-Path $entry 'profile.json') -Raw -Encoding utf8 | ConvertFrom-Json
$expectedProduct = [IO.Path]::GetFullPath(($profile.productDir ?? 'ordinary-published'), $root)
$expectedService = [IO.Path]::GetFullPath(($profile.serviceDir ?? 'selection-service'), $root)
if (($ProductDir -and [IO.Path]::GetFullPath($ProductDir,$root) -ne $expectedProduct) -or
    ($ServiceDir -and [IO.Path]::GetFullPath($ServiceDir,$root) -ne $expectedService)) {
    throw 'Requested publish directories differ from the installed RAW shortcut profile.'
}
$exe = Join-Path $expectedProduct 'KitaoPhotoSelector.exe'
$server = Join-Path $expectedService 'PixelTart.SelectionApi.Server.exe'
$desktop = (Resolve-Path (Join-Path $PSScriptRoot '../../company-darkroom-brush-shapes-20261208/exe/desktop.py')).Path
$out = [IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $out) { throw 'Choose a new output directory for the shortcut smoke test.' }
[void][IO.Directory]::CreateDirectory($out)
$driver = Join-Path $out 'driver'
$sdk = (Get-Command $Dotnet -CommandType Application).Source
$oldRoot = $env:DOTNET_ROOT
$oldPython = $env:KITAO_QA_PYTHON
try {
    $env:DOTNET_ROOT = Split-Path -Parent $sdk
    $env:KITAO_QA_PYTHON = $python
    & $sdk build (Join-Path $PSScriptRoot 'ShortcutSmoke.csproj') -c Release --artifacts-path (Join-Path $out 'artifacts') -o $driver --nologo
    if ($LASTEXITCODE) { throw 'Shortcut smoke driver build failed.' }
    foreach ($file in 'live_identity.py','raw_case.py') { Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $driver }
    $result = Join-Path $out 'SHORTCUT_RESULTS.json'
    & $python -B $desktop --cwd $driver -- (Join-Path $driver 'ShortcutSmoke.exe') $shortcut $entry $exe $server $result
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $result)) { throw "Shortcut smoke failed. See $result.failure" }
    Write-Output $result
} finally {
    $env:DOTNET_ROOT = $oldRoot
    $env:KITAO_QA_PYTHON = $oldPython
}
