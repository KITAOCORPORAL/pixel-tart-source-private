param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Seed,
      [Parameter(Mandatory)][string]$Out,[switch]$RenderObserve,[string[]]$Names=@('exposure','temperature','highlights','shadows'))
$ErrorActionPreference='Stop'
$sha='d5f856a8d6bebf41e4a9148be0aac1747d397f71'
$repo=(git rev-parse --show-toplevel).Trim()
$src=Join-Path $PSScriptRoot '../tools'
$Release=(Resolve-Path -LiteralPath $Release).Path
$Seed=(Resolve-Path -LiteralPath $Seed).Path
$Out=[IO.Path]::GetFullPath($Out)
$manifest=Get-Content "$Release/package.json" -Raw|ConvertFrom-Json
$product="$Release/unpacked/GuangJing-x64"
$exe="$product/KitaoPhotoSelector.exe"
if($sha -ne $manifest.sourceCommit -or !$manifest.verifiedEveryFile -or (Test-Path -LiteralPath $Out)){throw 'Use third verified package and a fresh output'}
foreach($pair in $manifest.binarySha256.PSObject.Properties){if((Get-FileHash -LiteralPath "$product/$($pair.Name)").Hash -ne $pair.Value){throw 'Binary mismatch'}}
function Confirm-Rc82DenseSeed {
    $hashes=@{A='e5737fc8debb5ddea8d557de050565f3516635e093d246450ea2b3d1a27947a3';B='5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd'}
    $paths=@((Get-Content -LiteralPath "$Seed/project.ptstudio.json" -Raw|ConvertFrom-Json).targets.path)
    if($paths.Count -ne 2){throw 'Two isolated sources required'}
    foreach($key in $hashes.Keys){
        $f=(Resolve-Path -LiteralPath "$Seed/sources/$key/FRAME.ARW").Path
        if($f -notin $paths -or (Get-FileHash -LiteralPath $f).Hash -ne $hashes[$key]){throw 'Wrong or changed isolated seed'}
    }
}
function Confirm-Rc82DenseIdle {
    if(Get-Process testhost,GalleryStudy,Driver,InteractionDriver,Stress,KitaoPhotoSelector,KitaoPhotoSelector.UiReview,SceneProbe,Operators -ErrorAction SilentlyContinue){throw 'Other native task active'}
}
Confirm-Rc82DenseSeed
Confirm-Rc82DenseIdle
$sliders=@{exposure='BasicTone-exposure';temperature='WhiteBalance-temperature';highlights='BasicTone-highlights';shadows='BasicTone-shadows'}
if(!$Names.Count -or @($Names|Where-Object {!$sliders.ContainsKey($_)}).Count -or ($Names|Sort-Object -Unique).Count -ne $Names.Count){throw 'Unexpected sliders'}
New-Item -ItemType Directory "$Out/temp"|Out-Null
$env:TEMP=$env:TMP="$Out/temp"
$py=(Get-Command python.exe -CommandType Application)[0].Source
# Only change the input density and transient snapshot handoff in an isolated driver copy.
# Retain the full original PID, desktop, gesture, photo identity, save and 2 GiB checks.
& "$src/build-native.ps1" -Root "$Out/native"
$driver="$Out/native/Driver.cs"
$text=[IO.File]::ReadAllText($driver)
$move='        File.Move(P("frame-request.tmp"), P("frame-request.txt"), true);'
$retry=@"
        for (int attempt=0;;attempt++)
        {
            try { File.Move(P("frame-request.tmp"), P("frame-request.txt"), true); break; }
            catch (Exception e) when (attempt<4 && e is IOException or UnauthorizedAccessException)
            { Log("Snapshot handoff retry "+(attempt+1)); Thread.Sleep(20); }
        }
"@
if(!$text.Contains($move) -or !$text.Contains('step <= 14') -or !$text.Contains('step / 14') -or ([regex]::Matches($text,'Thread.Sleep\(35\);')).Count -ne 2){throw 'Driver changed'}
$text=$text.Replace('step <= 14','step <= 42').Replace('step / 14','step / 42').Replace('Thread.Sleep(35);','Thread.Sleep(12);').Replace($move,$retry)
[IO.File]::WriteAllText($driver,$text)
& dotnet build "$Out/native/Driver.csproj" -c Release --artifacts-path "$Out/dense-build" -o "$Out/dense" -p:NuGetAudit=false --nologo *> "$Out/driver.log"
if($LASTEXITCODE){throw 'Build driver'}
$seedHash=(Get-FileHash "$Seed/project.ptstudio.json").Hash
$observer="$Out/native/Observer/Observer.dll"
if($RenderObserve){
    $source="$Out/native/Observer.cs"
    $code=[IO.File]::ReadAllText($source)
    $marker='        var timer = new DispatcherTimer(DispatcherPriority.ContextIdle)'
    if(!$code.Contains($marker)){throw 'Observer changed'}
    $insert=[IO.File]::ReadAllText("$PSScriptRoot/render-observer.cs")
    [IO.File]::WriteAllText($source,$code.Replace($marker,$insert+[Environment]::NewLine+$marker))
    & dotnet build "$Out/native/Observer.csproj" -c Release --artifacts-path "$Out/observe-build" -o "$Out/observe" -p:NuGetAudit=false --nologo *> "$Out/observe.log"
    if($LASTEXITCODE){throw 'Build render observer'}
    $observer="$Out/observe/Observer.dll"
}
$binding=[ordered]@{sourceCommit=$sha;manifestSha256=(Get-FileHash "$Release/package.json").Hash;binarySha256=$manifest.binarySha256;driverSha256=(Get-FileHash "$Out/dense/Driver.dll").Hash;observerSha256=(Get-FileHash $observer).Hash;driverSourceSha256=(Get-FileHash $driver).Hash;steps=42;requestedSleepMs=12;names=$Names}
if($RenderObserve){$binding.renderObserverSha=(Get-FileHash $source).Hash}
$binding|ConvertTo-Json -Depth 4|Set-Content "$Out/binding.json" -Encoding utf8NoBOM
foreach($name in $Names){
    Confirm-Rc82DenseIdle
    $target="$Out/$name"
    New-Item -ItemType Directory "$target/runtime-temp"|Out-Null
    foreach($copy in 'runtime','runtime-local','project.ptstudio.json'){Copy-Item -LiteralPath "$Seed/$copy" -Destination "$target/$copy" -Recurse}
    $env:GUANGJING_INTERACTION_SLIDER='CompactStudioSlider-'+$sliders[$name]
    $env:GUANGJING_INTERACTION_STRICT='1';$env:GUANGJING_INTERACTION_VERIFY=$null
    $env:GUANGJING_FRAME_EVIDENCE='1';$env:GUANGJING_PREVIEW_TRACE="$target/trace"
    & $py -B "$repo/docs/architecture/20261213/evidence/workbench/desktop.py" -- "$Out/dense/Driver.exe" $target $exe $observer 3 *> "$target/driver.log"
    $code=$LASTEXITCODE
    Confirm-Rc82DenseSeed
    if((Get-FileHash "$Seed/project.ptstudio.json").Hash -ne $seedHash){throw 'Seed changed'}
    if($code){throw "Dense drag failed $name"}
    $guard=Get-Content "$target/exposure-exit.json" -Raw|ConvertFrom-Json
    $checks=Get-Content "$target/gesture-checks.json" -Raw|ConvertFrom-Json
    if($guard.stop -or $guard.ExitCode -ne 0 -or $checks.Count -ne 3 -or ($checks|Where-Object {!$_.dragOk})){throw 'Gesture or exit'}
    & $py -B "$src/analyze-interaction.py" $target "$target/analysis.json"
    if($LASTEXITCODE){throw 'Observation'}
    $info=Get-Content "$target/analysis.json" -Raw|ConvertFrom-Json
    $info.gestures|Select-Object @{Name='tool';Expression={$name}},heldMs,valueEvents,fullDistinctHashes,publicationOrderRegression|Format-Table -AutoSize
}
$env:GUANGJING_FRAME_EVIDENCE=$null;$env:GUANGJING_INTERACTION_SLIDER=$null;$env:GUANGJING_INTERACTION_STRICT=$null;$env:GUANGJING_PREVIEW_TRACE=$null
