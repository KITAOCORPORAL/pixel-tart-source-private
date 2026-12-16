param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Raw,[Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop';$Release=(Resolve-Path $Release).Path;$Raw=(Resolve-Path $Raw).Path;$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path $Root){throw 'Fresh isolated output required'}
$manifest=Get-Content "$Release/package.json" -Raw|ConvertFrom-Json -AsHashtable
if(!(Test-Path "$Release/verified.json") -or !$manifest.verifiedEveryFile){throw 'Verified release required'}
$product=(Resolve-Path "$Release/unpacked/GuangJing-x64").Path
New-Item -ItemType Directory $Root,"$Root/temp","$Root/runtime"|Out-Null
$oldTemp=$env:TEMP;$oldTmp=$env:TMP;$oldIsolation=$env:PIXEL_TART_ISOLATED_RUNTIME;$oldRuntime=$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT
try {
 $env:TEMP=$env:TMP="$Root/temp";$env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT="$Root/runtime"
 Copy-Item "$PSScriptRoot/Operators.csproj","$PSScriptRoot/Program.cs" $Root
 dotnet build "$Root/Operators.csproj" -c Release "-p:ProductDir=$product" --artifacts-path "$Root/build" -o "$Root/bin" -p:NuGetAudit=false --nologo *> "$Root/build.log"
 if($LASTEXITCODE){throw 'Probe build failed'}
 $components=[ordered]@{}
 foreach($n in @('RAWSelectionAssistant.Core.dll','PixelTart.MatchV4.Dx12.dll','ComputeSharp.dll','ComputeSharp.Core.dll','Sdcb.LibRaw.dll','raw_r.dll','lcms2.dll','zlib1.dll','jpeg8.dll')) {
  $h=(Get-FileHash "$Root/bin/$n").Hash.ToLowerInvariant();if($h -ne $manifest.files["GuangJing-x64/$n"].sha256 -or $h -ne (Get-FileHash "$product/$n").Hash.ToLowerInvariant()){throw 'Loaded component mismatch'};$components[$n]=$h
 }
 [ordered]@{sourceCommit=$manifest.sourceCommit;components=$components;sourceSha256=(Get-FileHash $Raw).Hash.ToLowerInvariant();probeSourceSha256=(Get-FileHash "$Root/Program.cs").Hash.ToLowerInvariant()}|ConvertTo-Json -Depth 4|Set-Content "$Root/binding.json"
 python.exe -B "$PSScriptRoot/../../tests/guard82.py" --receipt "$Root/guard.json" -- "$Root/bin/Operators.exe" $Raw "$Root/run" *> "$Root/run.log"
 if($LASTEXITCODE){throw 'Guarded operator probe failed; preserve receipt/log'}
 python.exe -B "$PSScriptRoot/summarize.py" $Root
 if($LASTEXITCODE){throw 'Result validation failed'}
} finally { $env:TEMP=$oldTemp;$env:TMP=$oldTmp;$env:PIXEL_TART_ISOLATED_RUNTIME=$oldIsolation;$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT=$oldRuntime }
