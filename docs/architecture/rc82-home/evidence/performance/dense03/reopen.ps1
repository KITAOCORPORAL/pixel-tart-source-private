param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Results,[Parameter(Mandatory)][string]$Out)
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
$Results=(Resolve-Path -LiteralPath $Results).Path
$Release=(Resolve-Path -LiteralPath $Release).Path
$Out=[IO.Path]::GetFullPath($Out)
$sha='d5f856a8d6bebf41e4a9148be0aac1747d397f71'
$binding=Get-Content "$Results/binding.json" -Raw|ConvertFrom-Json
$product="$Release/unpacked/GuangJing-x64"
$manifest=Get-Content "$Release/package.json" -Raw|ConvertFrom-Json
if((Test-Path -LiteralPath $Out) -or $binding.sourceCommit -ne $sha -or $manifest.sourceCommit -ne $sha -or (Get-FileHash "$Release/package.json").Hash -ne $binding.manifestSha256){throw 'Wrong binding or existing output'}
foreach($pair in $manifest.binarySha256.PSObject.Properties){if((Get-FileHash -LiteralPath "$product/$($pair.Name)").Hash -ne $pair.Value){throw 'Binary mismatch'}}
if((Get-FileHash "$Results/dense/Driver.dll").Hash -ne $binding.driverSha256 -or (Get-FileHash "$Results/observe/Observer.dll").Hash -ne $binding.observerSha256){throw 'Wrong observer'}
$py=(Get-Command python.exe -CommandType Application)[0].Source
$sliders=@{exposure='BasicTone-exposure';temperature='WhiteBalance-temperature';highlights='BasicTone-highlights';shadows='BasicTone-shadows'}
foreach($name in 'exposure','temperature','highlights','shadows'){
    if(Get-Process testhost,GalleryStudy,Driver,InteractionDriver,Stress,KitaoPhotoSelector,KitaoPhotoSelector.UiReview,SceneProbe,Operators -ErrorAction SilentlyContinue){throw 'Other native task active'}
    $root="$Results/$name"; $target="$Out/$name"
    $guard=Get-Content "$root/exposure-exit.json" -Raw|ConvertFrom-Json
    $checks=Get-Content "$root/gesture-checks.json" -Raw|ConvertFrom-Json
    if($guard.stop -or $guard.ExitCode -ne 0 -or $checks.Count -ne 3 -or ($checks|Where-Object {!$_.dragOk})){throw 'Invalid production group'}
    $items=(Get-Content "$root/project.ptstudio.json" -Raw|ConvertFrom-Json).targets
    $hashes=foreach($item in $items){(Get-FileHash -LiteralPath $item.path).Hash}
    if($hashes.Count -ne 2 -or 'e5737fc8debb5ddea8d557de050565f3516635e093d246450ea2b3d1a27947a3' -notin $hashes -or '5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd' -notin $hashes){throw 'Expected isolated A330 and A550'}
    New-Item -ItemType Directory "$target/runtime-temp","$target/drag-evidence"|Out-Null
    foreach($part in 'runtime','runtime-local','project.ptstudio.json','saved.json'){Copy-Item -LiteralPath "$root/$part" -Destination "$target/$part" -Recurse}
    Copy-Item -LiteralPath "$root/gesture-checks.json" -Destination "$target/drag-evidence/gesture-checks.json"
    $env:GUANGJING_INTERACTION_SLIDER='CompactStudioSlider-'+$sliders[$name]
    $env:GUANGJING_INTERACTION_STRICT='1';$env:GUANGJING_INTERACTION_VERIFY='1'
    $env:GUANGJING_FRAME_EVIDENCE='1';$env:GUANGJING_PREVIEW_TRACE="$target/trace"
    & $py -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$Results/dense/Driver.exe" $target "$product/KitaoPhotoSelector.exe" "$Results/observe/Observer.dll" 3 *> "$target/reopen.log"
    if($LASTEXITCODE){throw "Independent reopen $name"}
    $exit=Get-Content "$target/exposure-exit.json" -Raw|ConvertFrom-Json
    if($exit.stop -or $exit.ExitCode -ne 0 -or !(Get-Content "$target/reopened.json" -Raw|ConvertFrom-Json).passed){throw 'Reopen check'}
    Write-Output "Verified $name in independent product process"
}
$env:GUANGJING_INTERACTION_VERIFY=$null;$env:GUANGJING_FRAME_EVIDENCE=$null;$env:GUANGJING_INTERACTION_SLIDER=$null;$env:GUANGJING_INTERACTION_STRICT=$null;$env:GUANGJING_PREVIEW_TRACE=$null
