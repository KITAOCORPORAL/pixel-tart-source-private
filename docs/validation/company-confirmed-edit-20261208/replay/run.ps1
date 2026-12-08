param(
    [Parameter(Mandatory)][string]$ProductDir,
    [Parameter(Mandatory)][string]$ServiceExe,
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$Dotnet = 'dotnet.exe',
    [string]$Python = 'python.exe',
    [string]$Chrome = "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
    [switch]$Baseline
)
$ErrorActionPreference = 'Stop'
$output = [IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $output) { throw 'OutputRoot must be a new directory.' }
$sdk = (Get-Command $Dotnet -CommandType Application | Select-Object -First 1).Source
$pythonPath = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
$package = (Resolve-Path -LiteralPath $ProductDir).Path
$server = (Resolve-Path -LiteralPath $ServiceExe).Path
$browser = (Resolve-Path -LiteralPath $Chrome).Path
$exe = (Get-Item -LiteralPath (Join-Path $package 'KitaoPhotoSelector.exe')).FullName
$mode = if ($Baseline) { 'baseline' } else { 'candidate' }
$case = Join-Path $output 'case'
$result = Join-Path $output 'RESULTS.json'
$build = Join-Path $output 'build'
$bin = Join-Path $output 'driver'
$priorDotnet = $env:DOTNET_ROOT
try {
    $env:DOTNET_ROOT = Split-Path -Parent $sdk
    & $sdk build (Join-Path $PSScriptRoot 'Driver.csproj') -c Release "-p:ProductDir=$package" --artifacts-path $build -o $bin -p:NuGetAudit=false --nologo
    if ($LASTEXITCODE) { throw 'Could not build the ordinary-window replay.' }
    & $pythonPath -B (Join-Path $PSScriptRoot 'run.py') --app $exe --driver (Join-Path $bin 'Driver.exe') --service $server --chrome $browser --run $case --mode $mode
    if ($LASTEXITCODE) { throw "See the run diagnostics in $case." }
    $verifyArgs = @($case, $result)
    if ($Baseline) { $verifyArgs += '--baseline' }
    & $pythonPath -B (Join-Path $PSScriptRoot 'verify.py') @verifyArgs
    if ($LASTEXITCODE) { throw 'File, identity, UI or pixel verification failed.' }
    Write-Output $result
} finally {
    $env:DOTNET_ROOT = $priorDotnet
}
