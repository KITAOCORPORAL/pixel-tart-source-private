param(
    [Parameter(Mandatory)][string]$ProductDir,
    [Parameter(Mandatory)][string]$ServiceExe,
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$Dotnet='dotnet.exe', [string]$Python='python.exe',
    [string]$Chrome="$env:ProgramFiles\Google\Chrome\Application\chrome.exe"
)
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($OutputRoot)
if(Test-Path -LiteralPath $root){throw 'A new output directory is required.'}
$sdk=(Get-Command $Dotnet -CommandType Application | Select-Object -First 1).Source
$package=(Resolve-Path $ProductDir).Path
$oldDotnet=$env:DOTNET_ROOT
$oldObserver=$env:FLOW_OBSERVER
$oldSeam=$env:FLOW_SEAM_DRIVER
try {
    $env:DOTNET_ROOT=Split-Path -Parent $sdk
    $previous=Join-Path $PSScriptRoot '../../company-darkroom-tiff-split-20261209/exe/observer/SplitObserver.csproj'
    foreach ($target in @(@('observer',$previous),@('seam',(Join-Path $PSScriptRoot 'seam/SeamDriver.csproj')),@('driver',(Join-Path $PSScriptRoot 'Driver.csproj')))) {
        $build=Join-Path $root ('build-'+$target[0]); $bin=Join-Path $root $target[0]
        & $sdk build $target[1] -c Release "-p:ProductDir=$package" --artifacts-path $build -o $bin -p:NuGetAudit=false --nologo
        if($LASTEXITCODE){throw "Could not build $($target[0])."}
    }
    $env:FLOW_OBSERVER=Join-Path $root 'observer/SplitObserver.dll'
    $env:FLOW_SEAM_DRIVER=Join-Path $root 'seam/SeamDriver.exe'
    & $Python -B (Join-Path $PSScriptRoot '../../company-confirmed-edit-20261208/replay/run.py') --app (Join-Path $package 'KitaoPhotoSelector.exe') --driver (Join-Path $root 'driver/Driver.exe') --service $ServiceExe --chrome $Chrome --run (Join-Path $root 'case') --mode candidate
    if($LASTEXITCODE){throw 'Ordinary Windows flow failed. Inspect case/ui.log.'}
    & $Python -B (Join-Path $PSScriptRoot 'verify.py') (Join-Path $root 'case') (Join-Path $root 'RESULTS.json')
    if($LASTEXITCODE){throw 'Flow verification failed.'}
} finally {
    $env:DOTNET_ROOT=$oldDotnet; $env:FLOW_OBSERVER=$oldObserver; $env:FLOW_SEAM_DRIVER=$oldSeam
}
