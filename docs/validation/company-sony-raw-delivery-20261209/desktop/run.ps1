param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$Sources,[string]$Sdk='dotnet.exe',[string]$Service,[ValidateSet('full','fresh','grade','prepare','pv8-delivery')][string]$Phase='full',[string]$Chrome="$env:ProgramFiles\Google\Chrome\Application\chrome.exe",[switch]$HardLinkIsolatedRawCopies)
$ErrorActionPreference='Stop'
if(Test-Path $Root){throw 'Fresh root required'}
foreach($n in 'runtime','runtime-local','runtime-temp','private','reference','sources/A','sources/B'){ New-Item -ItemType Directory -Path (Join-Path $Root $n) -Force | Out-Null }
foreach($n in 'A','B'){
    $source = (Resolve-Path -LiteralPath (Join-Path $Sources "$n/FRAME.ARW")).Path
    $destination = Join-Path $Root "sources/$n/FRAME.ARW"
    if ($HardLinkIsolatedRawCopies) { New-Item -ItemType HardLink -Path $destination -Target $source | Out-Null }
    else { Copy-Item -LiteralPath $source -Destination $destination }
    Copy-Item -LiteralPath (Join-Path $Sources "$n-decoded.png") -Destination (Join-Path $Root "reference/$n-decoded.png")
}
if ($env:SONY_COMPOSITION -eq '1') {
    foreach ($n in 'A','B') {
        $larger = Join-Path $Sources "$n-reference1024.png"
        if (Test-Path -LiteralPath $larger -PathType Leaf) { Copy-Item -LiteralPath $larger -Destination (Join-Path $Root "reference/$n-reference1024.png") }
    }
}
$env:DOTNET_ROOT=Split-Path (Get-Command $Sdk).Source
$observer=Join-Path $PSScriptRoot 'observer/PhotoObserver.csproj'
& $Sdk build $observer -c Release --artifacts-path "$Root/observer-build" -o "$Root/observer" -p:NuGetAudit=false --nologo
if($LASTEXITCODE){throw 'Observer build failed'}
& $Sdk build "$PSScriptRoot/Driver.csproj" -c Release "-p:ProductDir=$Product" --artifacts-path "$Root/build" -o "$Root/driver" -p:NuGetAudit=false --nologo
if($LASTEXITCODE){throw 'Driver build failed'}
$env:SONY_OBSERVER=Join-Path $Root 'observer/PhotoObserver.dll';$env:SONY_FLOW_PHASE=$Phase
python -B "$PSScriptRoot/run.py" $Root "$Product/KitaoPhotoSelector.exe" $Service $Chrome "$Root/driver/Driver.exe"
if($LASTEXITCODE){throw 'See case ui.log'}
