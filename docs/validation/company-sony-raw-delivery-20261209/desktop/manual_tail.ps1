param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$Sdk,[ValidateSet('manual-tail','continue-confirmed')][string]$Mode='manual-tail')
$ErrorActionPreference='Stop'
$prerequisites=if($Mode -eq 'manual-tail'){@('second','reopen-main','project.ptstudio.json','reopen-exit.json')}else{@('browser.json','after-confirm.json','project.ptstudio.json','grade-exit.json')}
foreach($n in $prerequisites){if(!(Test-Path (Join-Path $Case $n))){throw 'Required original project state missing.'}}
if(Test-Path (Join-Path $Case "$Mode-launch.json")){throw 'Mode already attempted; retain previous evidence.'}
if($Mode -eq 'manual-tail'){
    $guard=Get-Content -Raw (Join-Path $Case 'reopen-exit.json')|ConvertFrom-Json
    if($guard.ExitCode -ne 0 -or $guard.stop){throw 'Previous process has not exited normally.'}
}
$env:DOTNET_ROOT=Split-Path (Get-Command $Sdk).Source
& $Sdk build "$PSScriptRoot/Driver.csproj" -c Release "-p:ProductDir=$Product" --artifacts-path "$Case/$Mode-build" -o "$Case/$Mode-driver" -p:NuGetAudit=false --nologo
if($LASTEXITCODE){throw 'Tail build failed.'}
$env:SONY_OBSERVER=Join-Path $Case 'observer/PhotoObserver.dll'
python -B "$PSScriptRoot/../../company-confirmed-edit-20261208/replay/desktop.py" --cwd "$Case/$Mode-driver" -- "$Case/$Mode-driver/Driver.exe" $Case "$Product/KitaoPhotoSelector.exe" $Mode
if($LASTEXITCODE){throw 'Additional publication-independent exports failed.'}
