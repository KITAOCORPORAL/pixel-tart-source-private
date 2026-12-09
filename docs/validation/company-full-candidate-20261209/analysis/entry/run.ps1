[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Shortcut,
    [Parameter(Mandatory)][string]$EntryRoot,
    [Parameter(Mandatory)][string]$CandidateExe,
    [Parameter(Mandatory)][string]$SelectionServiceExe,
    [Parameter(Mandatory)][string]$RunRoot,
    [string]$Dotnet = 'dotnet.exe'
)
$ErrorActionPreference='Stop'
$run=[IO.Path]::GetFullPath($RunRoot)
if (Test-Path -LiteralPath $run) { throw 'Choose a fresh smoke-test output directory.' }
[void][IO.Directory]::CreateDirectory($run)
$inputs = foreach ($path in $Shortcut,$EntryRoot,$CandidateExe,$SelectionServiceExe) { (Resolve-Path -LiteralPath $path).Path }
$exe=(Get-Command $Dotnet -CommandType Application).Source
$oldDotnet=$env:DOTNET_ROOT
try {
    $env:DOTNET_ROOT=Split-Path -Parent $exe
    & $exe build (Join-Path $PSScriptRoot 'ShortcutSmoke.csproj') -c Release --artifacts-path (Join-Path $run 'artifacts') -o (Join-Path $run 'driver') --nologo
    if ($LASTEXITCODE) { throw 'Smoke driver build failed.' }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'live_identity.py') -Destination (Join-Path $run 'driver')
    $out=Join-Path $run 'SHORTCUT_RESULTS.json'
    $desktop=Join-Path $PSScriptRoot '../../../company-darkroom-brush-shapes-20261208/exe/desktop.py'
    python -B $desktop --cwd (Join-Path $run 'driver') -- (Join-Path $run 'driver/ShortcutSmoke.exe') @inputs $out
    if ($LASTEXITCODE -or !(Test-Path -LiteralPath $out)) { throw "Shortcut verification incomplete. See $out.failure" }
    Write-Output $out
} finally { $env:DOTNET_ROOT=$oldDotnet }
