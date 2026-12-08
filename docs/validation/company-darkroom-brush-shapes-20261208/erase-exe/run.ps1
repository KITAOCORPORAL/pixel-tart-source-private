# With -DiagnosticDir, verify the archived binary identities. Otherwise rebuild the full diagnostic shell from this checkout.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RunRoot,
    [string]$DiagnosticDir,
    [string]$Dotnet = 'dotnet.exe'
)
$ErrorActionPreference = 'Stop'
$RunRoot = [IO.Path]::GetFullPath($RunRoot)
if (Test-Path -LiteralPath $RunRoot) { throw 'Choose a new run directory' }
$dotnetExe = (Get-Command $Dotnet -CommandType Application | Select-Object -First 1).Source
$priorDotnet = $env:DOTNET_ROOT
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$archive = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'ERASE_RESULTS.json') | ConvertFrom-Json
$driver = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../exe')).Path
$fixture = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../replay')).Path
function Sha($path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Get-BinaryIdentity($path) {
    [ordered]@{
        exeSha256 = Sha (Join-Path $path 'KitaoPhotoSelector.exe')
        appDllSha256 = Sha (Join-Path $path 'KitaoPhotoSelector.dll')
        coreDllSha256 = Sha (Join-Path $path 'RAWSelectionAssistant.Core.dll')
    }
}
try {
    $env:DOTNET_ROOT = Split-Path -Parent $dotnetExe
    if ($DiagnosticDir) {
        $mode = 'archived diagnostic build'
        $package = (Resolve-Path -LiteralPath $DiagnosticDir).Path
        $identity = Get-BinaryIdentity $package
        foreach ($key in $identity.Keys) {
            if ($identity[$key] -ne $archive.$key) { throw "Pinned diagnostic binary differs: $key" }
        }
    } else {
        $mode = 'rebuilt from checkout, Release win-x64 WholeAppDiagnosticBuild=true'
        $project = Join-Path $repo 'src/RAWSelectionAssistant/RAWSelectionAssistant.csproj'
        $build = Join-Path $RunRoot 'diagnostic-build'
        & $dotnetExe build $project -c Release -r win-x64 -p:WholeAppDiagnosticBuild=true -p:PhotographerTrialBuild=false -p:ExposureBrushCandidateBuild=false --artifacts-path $build --nologo
        if ($LASTEXITCODE) { throw 'Diagnostic build failed' }
        $package = Join-Path $build 'bin/RAWSelectionAssistant/release_win-x64'
        $identity = Get-BinaryIdentity $package
    }
    if ((Sha (Join-Path $fixture 'FRAME.jpg')) -ne $archive.source.sourceSha256) { throw 'Unexpected source JPEG' }
    foreach ($dir in 'B','runtime','runtime-local','runtime-temp','build') {
        [void][IO.Directory]::CreateDirectory((Join-Path $RunRoot $dir))
    }
    [ordered]@{mode=$mode; identity=$identity} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $RunRoot 'build-identity.json') -Encoding utf8
    Copy-Item -LiteralPath (Join-Path $fixture 'FRAME.jpg') -Destination (Join-Path $RunRoot 'B/FRAME.jpg')
    Copy-Item -LiteralPath (Join-Path $fixture 'SHAPES.json') -Destination $RunRoot
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'EraseEntry.cs'),(Join-Path $PSScriptRoot 'EraseReplay.csproj'),(Join-Path $driver 'NativeWindow.cs') -Destination (Join-Path $RunRoot 'build')
    & $dotnetExe build (Join-Path $RunRoot 'build/EraseReplay.csproj') -c Release "-p:CandidateDir=$package" -o (Join-Path $RunRoot 'driver-out') --nologo
    if ($LASTEXITCODE) { throw 'Driver build failed' }
    $exe = Join-Path $package 'KitaoPhotoSelector.exe'
    python -B (Join-Path $driver 'desktop.py') --cwd (Join-Path $RunRoot 'driver-out') -- (Join-Path $RunRoot 'driver-out/EraseReplay.exe') $RunRoot $exe
    if ($LASTEXITCODE) { throw "Native scenario failed. See $RunRoot/ui.log" }
    $after = Get-BinaryIdentity $package
    foreach ($key in $identity.Keys) {
        if ($identity[$key] -ne $after[$key]) { throw "Diagnostic binary changed during replay: $key" }
    }
    python -B (Join-Path $PSScriptRoot 'verify.py') $RunRoot
    if ($LASTEXITCODE) { throw 'Decoded image verification failed' }
} finally { $env:DOTNET_ROOT = $priorDotnet }
