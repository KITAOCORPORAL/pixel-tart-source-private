param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Source,[Parameter(Mandatory)][string]$Out,[Parameter(Mandatory)][string]$PhotoA,[Parameter(Mandatory)][string]$PhotoB,[switch]$Enhanced)
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
if((git branch --show-current) -ne 'integration/guangjing-rc82-home'){throw 'branch'}
if(Test-Path -LiteralPath $Out){throw 'new performance root only'}
$manifest=Join-Path $Release 'package.json';$pkg=Get-Content $manifest -Raw|ConvertFrom-Json
if($pkg.sourceCommit -ne $Source){throw 'source'}
$product=Join-Path $Release 'unpacked/GuangJing-x64';$exe=Join-Path $product 'KitaoPhotoSelector.exe'
foreach($entry in $pkg.binarySha256.PSObject.Properties){if((Get-FileHash -LiteralPath (Join-Path $product $entry.Name)).Hash -ne $entry.Value){throw 'binary'}}
if(Get-Process testhost,GalleryStudy,Driver,InteractionDriver,KitaoPhotoSelector,KitaoPhotoSelector.UiReview,Psylos1Study -ErrorAction SilentlyContinue){throw 'other verification processes'}
$env:GUANGJING_FRAME_EVIDENCE=if($Enhanced){"1"}else{$null}
$py=@(Get-Command python.exe -CommandType Application)[0].Source
# Provide psutil through the caller's Python environment or PYTHONPATH.
$env:TEMP=$env:TMP=Join-Path $Out 'temp';New-Item -ItemType Directory -Path $Out,$env:TEMP | Out-Null
Copy-Item -LiteralPath $manifest -Destination "$Out/package.json"
$env:GUANGJING_TEST_SONY_PORTRAIT_PAIR=$null;$env:GUANGJING_INTERACTION_VERIFY=$null;$env:GUANGJING_INTERACTION_SLIDER=$null;$env:GUANGJING_INTERACTION_STRICT=$null
function Replay([string]$mode,[string]$round){
 $case=Join-Path $Out "stress-$mode-$round";$report=Join-Path $Out "report-$mode-$round.json"
 $env:GUANGJING_PREVIEW_TRACE=Join-Path $Out "trace-$mode-$round"
 $opts=@{Case=$case;Product=$product;Manifest=$manifest;PhotoA=$PhotoA;PhotoB=$PhotoB;Python=$py}
 if($mode -eq 'arrows'){$opts.Arrows=$true}
 try{& "$PSScriptRoot/run-preview.RC8.ps1" @opts *> "$Out/$mode-$round.log";$runCode=$LASTEXITCODE}
 catch{[IO.File]::WriteAllText("$Out/$mode-$round-driver-error.txt",[string]$_);$runCode=1}
 $v=@('-B',"$repo/docs/architecture/rc6/evidence/preview/verify.py",$case,$manifest,$report)
 if($mode -eq 'arrows'){$v+='--arrows'}
 & $py @v *> "$Out/$mode-$round-verify.log"
 if(!(Test-Path $report)){throw 'original verifier did not produce receipt'}
 $r=Get-Content $report -Raw|ConvertFrom-Json
 Write-Host "$mode $round run=$runCode verdict=$($r.status)"
 return $r.status
}
$status=Replay 'arrows' 'final01'
$null=Replay 'arrows' 'final02'
$null=Replay 'exposure' 'final01'
$seed=Join-Path $Out 'stress-arrows-final01';$tools=Join-Path $Out 'tools'
New-Item -ItemType Directory -Path $tools | Out-Null
foreach($one in @(@('temperature','CompactStudioSlider-WhiteBalance-temperature'),@('highlights','CompactStudioSlider-BasicTone-highlights'),@('shadows','CompactStudioSlider-BasicTone-shadows'))){
 $target=Join-Path $tools $one[0];New-Item -ItemType Directory "$target/runtime-temp"|Out-Null
 Copy-Item "$seed/runtime" "$target/runtime" -Recurse;Copy-Item "$seed/runtime-local" "$target/runtime-local" -Recurse
 Copy-Item "$seed/project.ptstudio.json" "$target/project.ptstudio.json"
 $env:GUANGJING_INTERACTION_SLIDER=$one[1];$env:GUANGJING_INTERACTION_STRICT='1';$env:GUANGJING_INTERACTION_VERIFY=$null;$env:GUANGJING_PREVIEW_TRACE="$target/trace"
 $info=[Diagnostics.ProcessStartInfo]::new($py);$info.UseShellExecute=$false;$info.CreateNoWindow=$true
 foreach($arg in @('-B',"$repo/docs/architecture/20261213/evidence/monitor.py",$target,$exe,'exposure')){$info.ArgumentList.Add($arg)}
 $watch=[Diagnostics.Process]::Start($info)
 try{
  & $py -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$PSScriptRoot/native/Driver/Driver.exe" $target $exe "$PSScriptRoot/native/Observer/Observer.dll" 3 *> "$tools/$($one[0])-drag.log"
  if($LASTEXITCODE){throw 'strict native tool drag failed'}
  if(!$watch.WaitForExit(10000) -or $watch.ExitCode){throw 'sampler'}
 }finally{if(!$watch.HasExited){New-Item -ItemType File -Path ([IO.Path]::ChangeExtension($target,'resources.stop'))|Out-Null;$watch.WaitForExit(12000)|Out-Null}}
 $checks=Get-Content "$target/gesture-checks.json" -Raw|ConvertFrom-Json
 if($checks.Count -ne 3 -or ($checks|Where-Object {!$_.dragOk})){throw 'native thumb checks'}
 New-Item -ItemType Directory "$target/drag-evidence"|Out-Null
 foreach($f in 'drawing.jsonl','input.jsonl','saved.json','exposure-exit.json','launch.json','project.ptstudio.json','gesture-checks.json'){Copy-Item "$target/$f" "$target/drag-evidence/$f"}
 foreach($f in 'thumb.json','frame-request.txt','settled-frame.json'){if(Test-Path -LiteralPath "$target/$f"){Remove-Item -LiteralPath "$target/$f"}}
 $env:GUANGJING_INTERACTION_VERIFY='1';$env:GUANGJING_PREVIEW_TRACE="$target/reopen-trace"
 & $py -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$PSScriptRoot/native/Driver/Driver.exe" $target $exe "$PSScriptRoot/native/Observer/Observer.dll" 3 *> "$tools/$($one[0])-reopen.log"
 if($LASTEXITCODE){throw 'tool reopen failed'}
 Write-Host "$($one[0]) native drag and reopen PASS"
}
$env:GUANGJING_INTERACTION_VERIFY=$null;$env:GUANGJING_INTERACTION_SLIDER=$null;$env:GUANGJING_INTERACTION_STRICT=$null
& $py -B "$repo/docs/architecture/rc6/evidence/interaction/release04/summarize.py" $Out $tools "$Out/measurements.json" --source $Source
if($LASTEXITCODE){throw 'summary failed'}
