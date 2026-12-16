$ErrorActionPreference='Stop'
. ./artifacts/rc82-local/env.ps1
$source='d5f856a8d6bebf41e4a9148be0aac1747d397f71';$base="$r/perf-final03";$tools="$r/performance-tools04";$release="$r/release03";$manifest="$release/package.json";$product="$release/unpacked/GuangJing-x64";$exe="$product/KitaoPhotoSelector.exe";$seed="$base/stress-arrows-final01";$py=@(Get-Command python.exe -CommandType Application)[0].Source;$repo=(git rev-parse --show-toplevel).Trim()
$package=Get-Content $manifest -Raw|ConvertFrom-Json;if($package.sourceCommit-ne$source){throw 'source'}
foreach($entry in $package.binarySha256.PSObject.Properties){if((Get-FileHash -LiteralPath "$product/$($entry.Name)").Hash-ne$entry.Value){throw 'binary'}}
foreach($one in @(@('temperature','temperature02','CompactStudioSlider-WhiteBalance-temperature'),@('highlights','highlights','CompactStudioSlider-BasicTone-highlights'),@('shadows','shadows','CompactStudioSlider-BasicTone-shadows'))){
 if(Get-Process testhost,GalleryStudy,Driver,InteractionDriver,KitaoPhotoSelector,KitaoPhotoSelector.UiReview,Psylos1Study -ErrorAction SilentlyContinue){throw 'other verification processes'}
 $target="$base/tools/$($one[1])";if(Test-Path -LiteralPath $target){throw 'fresh target required'}
 New-Item -ItemType Directory "$target/runtime-temp"|Out-Null;Copy-Item "$seed/runtime" "$target/runtime" -Recurse;Copy-Item "$seed/runtime-local" "$target/runtime-local" -Recurse;Copy-Item "$seed/project.ptstudio.json" "$target/project.ptstudio.json"
 $env:GUANGJING_INTERACTION_SLIDER=$one[2];$env:GUANGJING_INTERACTION_STRICT='1';$env:GUANGJING_INTERACTION_VERIFY=$null;$env:GUANGJING_FRAME_EVIDENCE=$null;$env:GUANGJING_PREVIEW_TRACE="$target/trace"
 $info=[Diagnostics.ProcessStartInfo]::new($py);$info.UseShellExecute=$false;$info.CreateNoWindow=$true;foreach($arg in @('-B',"$repo/docs/architecture/20261213/evidence/monitor.py",$target,$exe,'exposure')){$info.ArgumentList.Add($arg)};$watch=[Diagnostics.Process]::Start($info)
 try{
 & $py -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$tools/native/Driver/Driver.exe" $target $exe "$tools/native/Observer/Observer.dll" 3 *> "$base/tools/$($one[1])-drag.log"
 if($LASTEXITCODE){throw 'strict native tool drag failed'}
 if(!$watch.WaitForExit(10000)-or$watch.ExitCode){throw 'sampler'}
 }finally{if(!$watch.HasExited){New-Item -ItemType File -Path ([IO.Path]::ChangeExtension($target,'resources.stop'))|Out-Null;$watch.WaitForExit(12000)|Out-Null}}
 $checks=Get-Content "$target/gesture-checks.json" -Raw|ConvertFrom-Json;if($checks.Count-ne3-or($checks|Where-Object {!$_.dragOk})){throw 'native thumb checks'}
 New-Item -ItemType Directory "$target/drag-evidence"|Out-Null;foreach($f in 'drawing.jsonl','input.jsonl','saved.json','exposure-exit.json','launch.json','project.ptstudio.json','gesture-checks.json'){Copy-Item "$target/$f" "$target/drag-evidence/$f"}
 foreach($f in 'thumb.json','frame-request.txt','settled-frame.json'){if(Test-Path -LiteralPath "$target/$f"){Remove-Item -LiteralPath "$target/$f"}}
 $env:GUANGJING_INTERACTION_VERIFY='1';$env:GUANGJING_PREVIEW_TRACE="$target/reopen-trace"
 & $py -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$tools/native/Driver/Driver.exe" $target $exe "$tools/native/Observer/Observer.dll" 3 *> "$base/tools/$($one[1])-reopen.log"
 if($LASTEXITCODE){throw 'tool reopen failed'}
 Write-Output "$($one[1]) complete native 3 gestures and independent reopen PASS"
}
$env:GUANGJING_INTERACTION_VERIFY=$null;$env:GUANGJING_INTERACTION_SLIDER=$null;$env:GUANGJING_INTERACTION_STRICT=$null
& "$tools/run-highlight-enhanced.ps1" -Release $release -Source $source -Out "$r/perf-enhanced03" -Seed $seed *> "$r/perf-enhanced03.log"
if(!(Test-Path -LiteralPath "$r/perf-enhanced03/analysis.json")){throw 'enhanced incomplete'}
