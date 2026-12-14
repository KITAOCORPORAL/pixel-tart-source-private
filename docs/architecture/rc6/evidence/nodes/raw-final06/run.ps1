param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Raw,[Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Root){throw 'Use a fresh output directory'}
$product=(Resolve-Path "$Release/unpacked/GuangJing-x64").Path
$manifest=Get-Content "$Release/package.json" -Raw | ConvertFrom-Json -AsHashtable
$probe="$PSScriptRoot/../raw-final05"
$prior=Get-Content "$probe/binding.json" -Raw|ConvertFrom-Json -AsHashtable
$old=Get-Content "$probe/result.json" -Raw|ConvertFrom-Json
$rawHash=(Get-FileHash -LiteralPath $Raw).Hash
if($rawHash -ne $old.inputSha256 -or $manifest.sourceCommit -notmatch '^[0-9a-f]{40}$'){throw 'Source mismatch'}
New-Item -ItemType Directory -Path $Root|Out-Null
$env:TEMP=$env:TMP=(New-Item -ItemType Directory -Path "$Root/temp").FullName
# The original proof harness emitted a fixed candidate label. Bind only that label
# to the new manifest before building. Keep the original algorithm and checks.
$original=[IO.File]::ReadAllText("$probe/Program.cs")
$pattern='sourceCommit="'+$old.sourceCommit+'"'
if([regex]::Matches($original,[regex]::Escape($pattern)).Count -ne 1){throw 'Unexpected original harness'}
$generated=$original.Replace($pattern,('sourceCommit="'+$manifest.sourceCommit+'"'))
[IO.File]::WriteAllText("$Root/Program.cs",$generated)
Copy-Item -LiteralPath "$probe/Probe.csproj" -Destination $Root
dotnet build "$Root/Probe.csproj" -c Release "-p:ProductDir=$product" --artifacts-path "$Root/build" -o "$Root/bin" -p:NuGetAudit=false --nologo *> "$Root/build.log"
if($LASTEXITCODE){throw 'Probe failed to build'}
$images=[ordered]@{}
foreach($name in $prior.loadedPublishedComponents.Keys){
    $hash=(Get-FileHash -LiteralPath "$Root/bin/$name").Hash.ToLowerInvariant()
    if($hash -ne $manifest.files["GuangJing-x64/$name"].sha256){throw 'Incorrect loaded binary'}
    $images[$name]=$hash
}
& "$Root/bin/Probe.exe" $Raw "$Root/result" *> "$Root/run.log"
if($LASTEXITCODE -or (Get-FileHash -LiteralPath $Raw).Hash -ne $rawHash){throw 'Probe or source validation failed'}
$actual=Get-Content "$Root/result/result.json" -Raw|ConvertFrom-Json
if($actual.status -ne 'PASS' -or $actual.coreSha256 -ne $images['RAWSelectionAssistant.Core.dll'] -or $actual.sourceCommit -ne $manifest.sourceCommit){throw 'Probe failed'}
$files=@('nodes-full.tif','nodes-reloaded.tif')|ForEach-Object {(Get-FileHash -LiteralPath "$Root/result/$_").Hash}
if($files[0] -ne $files[1] -or $files[0] -ne $prior.outputsKeptLocalOnly.tiffFileHashes[0]){throw 'Full output changed'}
[ordered]@{sourceCommit=$manifest.sourceCommit;loadedPublishedComponents=$images;rawUnchanged=$true;sourceSha256=$rawHash;probeSource=(Get-FileHash "$Root/Program.cs").Hash;tiffFileHashes=$files}|ConvertTo-Json -Depth 4|Set-Content "$Root/binding.json"
