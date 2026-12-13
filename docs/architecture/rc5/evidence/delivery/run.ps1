param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$ProductDir,
    [string]$ServiceDir=$env:GJ_QA_SERVICE,[string]$Python='python',
    [string]$PhotoA=$env:GJ_QA_PHOTO_A,[string]$PhotoB=$env:GJ_QA_PHOTO_B,
    [string]$MiddleScript,[switch]$WaitMiddle,[switch]$ResumeAfterMiddle,
    [ValidateSet('None','Read','Delivery')][string]$HistoryMode='None',
    [string]$HistoryDeliveryText='已选 1 · RAW 已复制 1')
$ErrorActionPreference='Stop'
if(!$ServiceDir -or !$PhotoA -or !$PhotoB){throw 'Provide ServiceDir, PhotoA and PhotoB or GJ_QA_SERVICE/GJ_QA_PHOTO_A/GJ_QA_PHOTO_B.'}
$env:GJ_QA_PYTHON=(Get-Command $Python -CommandType Application).Source
if((Test-Path -LiteralPath $Case) -and !$ResumeAfterMiddle){throw 'Use a fresh isolated case directory.'}
$tools=$Case+'-tools'+$(if($ResumeAfterMiddle){'-resume-'+[Guid]::NewGuid().ToString('N')}else{''})
if(Test-Path -LiteralPath $tools){throw 'Use a fresh isolated tools directory.'}
$product=(Resolve-Path -LiteralPath $ProductDir).Path
$service=(Resolve-Path -LiteralPath $ServiceDir).Path
$oldReplay=(Resolve-Path -LiteralPath "$PSScriptRoot/../../../../validation/home-selection-delivery-20261212/replay").Path
$observerProject="$PSScriptRoot/../../../../validation/company-sony-raw-delivery-20261209/desktop/observer/PhotoObserver.csproj"
dotnet build $observerProject -c Release --artifacts-path "$tools/observer-build" -o "$tools/observer" --nologo -v quiet
if($LASTEXITCODE){throw 'Observer build failed.'}
dotnet build "$PSScriptRoot/Driver.csproj" -c Release "-p:ProductDir=$product" --artifacts-path "$tools/driver-build" -o "$tools/driver" --nologo -v quiet
if($LASTEXITCODE){throw 'Driver build failed.'}
$env:GJ_RC5_WAIT_MIDDLE=if($WaitMiddle){'1'}else{'0'}
$env:GJ_RC5_MIDDLE_SCRIPT=$MiddleScript
$env:ARCH_CAPTURE_ROOT=$Case
dotnet build "$PSScriptRoot/../../../20261213/evidence/workbench/observer/WindowCapture.csproj" -c Release --artifacts-path "$tools/capture-build" -o "$tools/capture" --nologo -v quiet
if($LASTEXITCODE){throw 'Capture build failed.'}
$env:GJ_RC5_CAPTURE_HOOK=(Resolve-Path -LiteralPath "$tools/capture/WindowCapture.dll").Path
$env:GJ_RC5_DESKTOP_DRIVER=(Resolve-Path -LiteralPath "$PSScriptRoot/../../../../validation/company-confirmed-edit-20261208/replay/desktop.py").Path
$flags=@('--delivery');if($ResumeAfterMiddle){$flags+='--resume-after-middle'}
& $Python -B "$PSScriptRoot/run.py" $Case "$product/KitaoPhotoSelector.exe" "$service/PixelTart.SelectionApi.Server.exe" "$tools/driver/Driver.exe" "$tools/observer/PhotoObserver.dll" $PhotoA $PhotoB @flags
if($LASTEXITCODE){throw 'RC5 replay stopped; explicit isolated case retained.'}
& $Python -B "$PSScriptRoot/verify_delivery.py" $Case
if($LASTEXITCODE){throw 'Independent RC5 delivery verification failed.'}
& $Python -B "$oldReplay/compare.py" --single $Case --output "$Case/MEASUREMENT.json"
if($LASTEXITCODE){throw 'RC5 timing evidence incomplete.'}
if($HistoryMode -ne 'None'){
    $env:SONY_OBSERVER=(Resolve-Path -LiteralPath "$tools/observer/PhotoObserver.dll").Path
    $env:GJ_QA_HISTORY_DELIVERY_TEXT=$HistoryDeliveryText
    $historyStage=if($HistoryMode -eq 'Delivery'){'history-delivery'}else{'history-read'}
    & $Python -B $env:GJ_RC5_DESKTOP_DRIVER -- "$tools/driver/Driver.exe" $Case "$product/KitaoPhotoSelector.exe" $historyStage
    if($LASTEXITCODE){throw 'Ordinary project history verification failed; original evidence retained.'}
    & $Python -B "$PSScriptRoot/verify_history_chain.py" $Case
    if($LASTEXITCODE){throw 'Read-only history and source relation checks failed.'}
}
