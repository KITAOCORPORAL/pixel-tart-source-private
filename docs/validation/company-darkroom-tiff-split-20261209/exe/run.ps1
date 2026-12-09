param([Parameter(Mandatory)][string]$RunRoot,[Parameter(Mandatory)][string]$CandidateDir,[Parameter(Mandatory)][string]$Tiff,[string]$SingleTargetWorkfile,[string]$BuildIdentity,[string]$Dotnet='dotnet.exe',[switch]$CaptureFit)
$ErrorActionPreference='Stop'
$RunRoot=[IO.Path]::GetFullPath($RunRoot)
$package=(Resolve-Path -LiteralPath $CandidateDir).Path
$names=@('KitaoPhotoSelector.exe','KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll')
$expected=@('7de871e700b758f5cab21a616b1d1063899972214c9a144c0456c3723a6c486f','5219c802812beedc6d4cdc1ece932301ba24c9a283d9fd84834152b3e2eaa79a','940937d839083ee9d8ef93a536ce98b32685a852d63a9303d9846383d92b7704')
if($BuildIdentity){
    $receipt=Get-Content -LiteralPath $BuildIdentity -Raw -Encoding utf8 | ConvertFrom-Json
    $expected=@($receipt.exe,$receipt.dll,$receipt.core)
    if($expected.Count -ne 3 -or @($expected | Where-Object {$_ -notmatch '^[0-9a-fA-F]{64}$'}).Count -ne 0){throw 'Invalid build identity'}
    $version=[Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $package $names[0])).ProductVersion
    if($receipt.version -ne $version){throw 'Product version does not match the supplied build identity'}
}
for($i=0;$i -lt $names.Count;$i++){if((Get-FileHash -LiteralPath (Join-Path $package $names[$i])).Hash -ne $expected[$i]){throw 'Wrong frozen ordinary binaries'}}
$prepareArgs = @($RunRoot,$Tiff)
if($SingleTargetWorkfile){$prepareArgs += $SingleTargetWorkfile}
python -B (Join-Path $PSScriptRoot 'prepare.py') @prepareArgs
if($LASTEXITCODE){throw 'Fixture preflight failed'}
if($CaptureFit){[IO.File]::WriteAllText((Join-Path $RunRoot 'capture-fit.flag'),'1')}
foreach($build in @(@('SplitReplay.csproj','driver'),@('observer/SplitObserver.csproj','observer'))){
    $intermediate=Join-Path $RunRoot ($build[1]+'-obj')
    & $Dotnet build (Join-Path $PSScriptRoot $build[0]) -c Release "-p:BaseIntermediateOutputPath=$intermediate/" "-p:CandidateDir=$package" -o (Join-Path $RunRoot $build[1]) --nologo
    if($LASTEXITCODE){throw 'Build failed'}
}
$env:DOTNET_ROOT=Split-Path -Parent (Get-Command $Dotnet).Source
python -B (Join-Path $PSScriptRoot '../../company-darkroom-brush-shapes-20261208/exe/desktop.py') --cwd (Join-Path $RunRoot 'driver') -- (Join-Path $RunRoot 'driver/SplitReplay.exe') $RunRoot (Join-Path $package 'KitaoPhotoSelector.exe') (Join-Path $RunRoot 'observer/SplitObserver.dll')
if($LASTEXITCODE){throw "Scenario failed. See $RunRoot/ui.log and guard."}
python -B (Join-Path $PSScriptRoot 'verify.py') $RunRoot
if($LASTEXITCODE){throw 'Split verification failed'}
