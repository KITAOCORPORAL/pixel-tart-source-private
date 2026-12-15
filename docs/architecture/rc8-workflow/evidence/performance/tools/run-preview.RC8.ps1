param([Parameter(Mandatory)][string]$Case, [Parameter(Mandatory)][string]$Product,
      [Parameter(Mandatory)][string]$PhotoA,[Parameter(Mandatory)][string]$PhotoB,[string]$Python='python',[Parameter(Mandatory)][string]$Manifest,[switch]$Burst,[switch]$Clicks,[switch]$Keys,[switch]$Arrows)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Case){throw 'Use a new empty QA case.'}
$Case=[IO.Path]::GetFullPath($Case)
$Product=(Resolve-Path -LiteralPath $Product).Path
$Python=@(Get-Command $Python -CommandType Application)[0].Source
$repo=(git rev-parse --show-toplevel).Trim()
$exe=Join-Path $Product 'KitaoPhotoSelector.exe'
$version=(Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
$previous=(Resolve-Path -LiteralPath "$repo/docs/architecture/20261213/evidence").Path
$proof=Get-Content "$previous/rc4-MEASUREMENT.json" -Raw | ConvertFrom-Json
$package=Get-Content -LiteralPath $Manifest -Raw | ConvertFrom-Json
$proof.mapped.version='2.3.0+'+$package.sourceCommit
if($version -ne $proof.mapped.version){throw 'Source-bound RC6 product version mismatch'}
foreach($name in @($proof.mapped.images.PSObject.Properties.Name)){
 $proof.mapped.images.$name=$package.files.("GuangJing-x64/"+$name).sha256
 if([string]::IsNullOrWhiteSpace($proof.mapped.images.$name)){throw 'Missing binary hash in package manifest'}
}
foreach($image in $proof.mapped.images.PSObject.Properties){
 if((Get-FileHash -LiteralPath (Join-Path $Product $image.Name)).Hash -ne $image.Value){throw 'Different release binary'}
}
$validation=(Resolve-Path -LiteralPath "$repo/docs/validation").Path
$tools="$Case/tools"
foreach($folder in 'runtime','runtime-local','runtime-temp','sources/A','sources/B','tools'){New-Item -ItemType Directory -Path "$Case/$folder" | Out-Null}
foreach($label in 'A','B'){
 $file=if($label -eq 'A'){$PhotoA}else{$PhotoB}
 $dest="$Case/sources/$label/FRAME.ARW"
 Copy-Item -LiteralPath $file -Destination $dest
 if((Get-FileHash -LiteralPath $dest).Hash -ne $proof.content.$label.rawSHA256){throw 'Wrong reference source'}
}
@{product=$version;isolated=$true} | ConvertTo-Json | Set-Content "$Case/isolated-test.json"
foreach($mode in 'Photo','Gesture'){
 $obs=if($mode -eq 'Photo'){'company-sony-raw-delivery-20261209/desktop/observer/PhotoObserver.csproj'}else{'company-raw-darkroom-20261211/exposure/observer/ExposureObserver.csproj'}
 dotnet build "$validation/$obs" -c Release --artifacts-path "$tools/$mode/obs-build" -o "$tools/$mode/observer" -p:NuGetAudit=false --nologo *> "$tools/$mode-obs.log"
 if($LASTEXITCODE){throw 'Observer build failed'}
 dotnet build "$PSScriptRoot/Stress.RC8.csproj" -c Release "-p:ProductDir=$Product" "-p:Mode=$mode" --artifacts-path "$tools/$mode/driver-build" -o "$tools/$mode/driver" -p:NuGetAudit=false --nologo *> "$tools/$mode-build.log"
 if($LASTEXITCODE){throw 'Driver build failed'}
}
$stages=if($Arrows){@('fresh','arrows')}elseif($Keys){@('fresh','keys')}elseif($Clicks){@('fresh','clicks')}elseif($Burst){@('fresh','burst')}else{@('fresh','switch','exposure','verify1','verify2')}
$watchInfo=[Diagnostics.ProcessStartInfo]::new($Python)
$watchInfo.UseShellExecute=$false;$watchInfo.CreateNoWindow=$true
foreach($argument in @('-B',"$previous/monitor.py",$Case,$exe)+$stages){$watchInfo.ArgumentList.Add($argument)}
$watch=[Diagnostics.Process]::Start($watchInfo)
try {
 foreach($stage in $stages){
  $mode=if($stage -eq 'exposure'){'Gesture'}else{'Photo'}
  $obs=if($mode -eq 'Gesture'){'ExposureObserver.dll'}else{'PhotoObserver.dll'}
  & $Python -B "$previous/workbench/desktop.py" -- "$tools/$mode/driver/Stress.exe" $Case $exe "$tools/$mode/observer/$obs" $stage
  if($LASTEXITCODE){throw "Inspect $stage in isolated case log"}
  $exit=Get-Content -LiteralPath "$Case/$stage-exit.json" -Raw | ConvertFrom-Json
  if($exit.stop -or $exit.ExitCode -ne 0){throw "Guard stop on $stage"}
  Write-Output "$stage PASS, peak private bytes $($exit.peakPrivateBytes)"
 }
} finally {
 if(!$watch.WaitForExit(4500)){
  $marker=[IO.Path]::ChangeExtension($Case,'resources.stop')
  New-Item -ItemType File -Path $marker | Out-Null
  if(!$watch.WaitForExit(12500)){Write-Warning 'Sampler cleanup not confirmed. Inspect this case before reusing its artifacts.'}
 }
}
if($watch.ExitCode -ne 0){throw 'Resource collection incomplete. Inspect the case log.'}
