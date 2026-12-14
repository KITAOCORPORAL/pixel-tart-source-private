param([Parameter(Mandatory)][string]$Case,[Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$PhotoA,[Parameter(Mandatory)][string]$PhotoB)
$ErrorActionPreference='Stop'
if((Test-Path -LiteralPath $Case) -or [IO.Path]::GetExtension($PhotoA) -ne '.arw' -or [IO.Path]::GetExtension($PhotoB) -ne '.arw'){throw 'Fresh isolated output and two ARW files required.'}
$py=@(Get-Command python.exe -CommandType Application)[0].Source
$env:GJ_RC5_REVIEW_PANEL='1';$env:GJ_CONTINUOUS='1'
$env:PATH="$(Split-Path (Get-Command pwsh).Source);$env:PATH"
$generated=$Case+'-qa'
& $py -B "$PSScriptRoot/prepare.py" $generated
if($LASTEXITCODE){throw 'Driver generation failed'}
$product="$Release/unpacked/GuangJing-x64";$service="$Release/unpacked/service"
& "$generated/run.ps1" -Case $Case -ProductDir $product -ServiceDir $service -Python $py -PhotoA $PhotoA -PhotoB $PhotoB -MiddleScript (Resolve-Path "$PSScriptRoot/../middle/run.ps1").Path -HistoryMode Delivery
if($LASTEXITCODE){throw 'Native workflow failed'}
& $py -B "$PSScriptRoot/../../../rc5/evidence/delivery/verify_formal.py" $Case $product $service "$Release/package.json"
if($LASTEXITCODE){throw 'Formal package validation failed'}
