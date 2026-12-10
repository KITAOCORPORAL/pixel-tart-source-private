param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$Sdk,[ValidateSet('manual-tail','continue-confirmed','customer-jpeg','control-jpeg')][string]$Mode='manual-tail',[ValidateRange(1,99)][int]$Attempt=1)
$ErrorActionPreference='Stop'
$prerequisites=if($Mode -ne 'continue-confirmed'){@('second','reopen-main','project.ptstudio.json','reopen-exit.json')}else{@('browser.json','after-confirm.json','project.ptstudio.json','grade-exit.json')}
foreach($n in $prerequisites){if(!(Test-Path (Join-Path $Case $n))){throw 'Required original project state missing.'}}
if($Attempt -gt 1 -and $Mode -notin 'customer-jpeg','control-jpeg'){throw 'Only the JPEG pass supports a separately recorded retry.'}
$pass=if($Attempt -eq 1){$Mode}else{"$Mode-attempt$Attempt"}
if(Test-Path (Join-Path $Case "$pass-launch.json")){throw 'Mode already attempted; retain previous evidence.'}
if($Mode -eq 'manual-tail'){
    $guard=Get-Content -Raw (Join-Path $Case 'reopen-exit.json')|ConvertFrom-Json
    if($guard.ExitCode -ne 0 -or $guard.stop){throw 'Previous process has not exited normally.'}
}
$env:DOTNET_ROOT=Split-Path (Get-Command $Sdk).Source
& $Sdk build "$PSScriptRoot/Driver.csproj" -c Release "-p:ProductDir=$Product" --artifacts-path "$Case/$pass-build" -o "$Case/$pass-driver" -p:NuGetAudit=false --nologo
if($LASTEXITCODE){throw 'Tail build failed.'}
$env:SONY_OBSERVER=Join-Path $Case 'observer/PhotoObserver.dll'
[string[]]$tailArgs = @($Mode)
if($Attempt -gt 1){$tailArgs += $pass}
python -B "$PSScriptRoot/../../company-confirmed-edit-20261208/replay/desktop.py" --cwd "$Case/$pass-driver" -- "$Case/$pass-driver/Driver.exe" $Case "$Product/KitaoPhotoSelector.exe" @tailArgs
if($LASTEXITCODE){throw 'Additional publication-independent exports failed.'}
