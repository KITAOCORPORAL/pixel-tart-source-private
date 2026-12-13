param(
 [Parameter(Mandatory)][string]$Root,
 [Parameter(Mandatory)][string]$Product,
 [Parameter(Mandatory)][string]$Package,
 [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$SourceCommit,
 [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{64}$')][string]$ExeSha256,
 [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9-]+$')][string]$EvidencePrefix
)
$ErrorActionPreference='Stop'
$suiteRoot=[IO.Path]::GetFullPath($Root);$exe=(Resolve-Path -LiteralPath $Product).Path;$manifest=(Resolve-Path -LiteralPath $Package).Path
if(Test-Path -LiteralPath $suiteRoot){throw 'Suite root must never have existed'}
$packageData=Get-Content -LiteralPath $manifest -Raw|ConvertFrom-Json
if($packageData.sourceCommit -ne $SourceCommit -or $packageData.binarySha256.'KitaoPhotoSelector.exe' -ne $ExeSha256 -or (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant() -ne $ExeSha256){throw 'Product, package and requested source/hash disagree'}
$cases=@('repair','normal','watch','immediate','locked')
foreach($name in $cases+@('suite')){if(Test-Path -LiteralPath (Join-Path $PSScriptRoot ($EvidencePrefix+'-'+$name+'.json'))){throw 'Evidence prefix already used; no result may be overwritten'}}
New-Item -ItemType Directory -Path $suiteRoot|Out-Null
Copy-Item -LiteralPath $manifest -Destination (Join-Path $suiteRoot 'package.snapshot.json')
$snapshot=Join-Path $suiteRoot 'package.snapshot.json';$records=[Collections.Generic.List[object]]::new()
foreach($name in $cases){
 $caseRoot=Join-Path $suiteRoot $name;$result=Join-Path $PSScriptRoot ($EvidencePrefix+'-'+$name+'.json');$watch=[Diagnostics.Stopwatch]::StartNew();$runStatus='PASS';$runError=$null
 try{
  if((Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash.ToLowerInvariant() -ne $ExeSha256){throw 'Binary changed during suite'}
  switch($name){
   'repair'{& "$PSScriptRoot/run.ps1" -Case $caseRoot -Product $exe -RecoverInterrupted}
   'normal'{& "$PSScriptRoot/run.ps1" -Case $caseRoot -Product $exe}
   'watch'{& "$PSScriptRoot/run.ps1" -Case $caseRoot -Product $exe -WatchClose}
   default{& "$PSScriptRoot/run-close.ps1" -Case $caseRoot -Product $exe -Mode $name}
  }
 }catch{$runStatus='BLOCKED';$runError=$_.Exception.GetType().Name}
 switch($name){
  'repair'{python -B "$PSScriptRoot/verify_delayed.py" --case $caseRoot --output $result --repaired --package $snapshot}
  'normal'{python -B "$PSScriptRoot/verify.py" --case $caseRoot --output $result --package $snapshot}
  'watch'{python -B "$PSScriptRoot/verify.py" --case $caseRoot --output $result --watch-close --package $snapshot}
  default{python -B "$PSScriptRoot/verify_close.py" --case $caseRoot --output $result --mode $name --package $snapshot}
 }
 $verifyExit=$LASTEXITCODE
 $verdict=if(Test-Path -LiteralPath $result){Get-Content -LiteralPath $result -Raw|ConvertFrom-Json}else{$null}
 $records.Add([pscustomobject]@{scenario=$name;runnerStatus=$runStatus;runnerErrorType=$runError;verificationStatus=if($verdict){$verdict.status}else{'BLOCKED'};verificationExitCode=$verifyExit;passedChecks=if($verdict){@($verdict.checks.psobject.Properties|Where-Object Value -eq $true).Count}else{0};totalChecks=if($verdict){@($verdict.checks.psobject.Properties).Count}else{0};seconds=$watch.Elapsed.TotalSeconds;report=[IO.Path]::GetFileName($result)})
 # Each scenario owns an independent desktop/root. Retain failures; never retry or kill automatically.
}
$allPassed=@($records|Where-Object {$_.runnerStatus -ne 'PASS' -or $_.verificationStatus -ne 'PASS' -or $_.verificationExitCode -ne 0}).Count -eq 0
$summary=[ordered]@{scope='Five sequential ordinary Windows scenarios, separate fresh roots/private non-input desktops; no automatic kill or retries.';sourceCommit=$SourceCommit;exeSha256=$ExeSha256;packageSha256=(Get-FileHash -LiteralPath $snapshot -Algorithm SHA256).Hash.ToLowerInvariant();status=if($allPassed){'PASS'}else{'PARTIAL'};scenarios=$records}
$summary|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $PSScriptRoot ($EvidencePrefix+'-suite.json')) -Encoding utf8
if(-not $allPassed){throw 'Suite contains an actual failure or unverified scenario; retain every original case'}
