param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Source,[Parameter(Mandatory)][string]$Reference)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Root){throw 'Fresh evidence directory required'}
$product=(Resolve-Path -LiteralPath "$Release/unpacked/GuangJing-x64").Path
$manifest=Get-Content "$Release/package.json" -Raw|ConvertFrom-Json -AsHashtable
New-Item -ItemType Directory -Path $Root|Out-Null
$env:TEMP=$env:TMP=(New-Item -ItemType Directory -Path "$Root/temp").FullName
$env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT=(New-Item -ItemType Directory -Path "$Root/runtime").FullName
$orig=@($Source,$Reference)|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash}
dotnet build "$PSScriptRoot/PackageGpu.csproj" -c Release "-p:ProductDir=$product" --artifacts-path "$Root/build" -o "$Root/bin" -p:NuGetAudit=false --nologo *> "$Root/build.log"
if($LASTEXITCODE){throw 'Probe failed to build'}
$images=[ordered]@{}
foreach($name in 'KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll','PixelTart.MatchV4.Dx12.dll','ComputeSharp.Core.dll','ComputeSharp.dll','raw_r.dll','Sdcb.LibRaw.dll'){
 $hash=(Get-FileHash -LiteralPath "$Root/bin/$name").Hash.ToLowerInvariant()
 if($hash -ne $manifest.files["GuangJing-x64/$name"].sha256){throw "Not the published binary $name"}
 $images[$name]=$hash
}
& "$Root/bin/PackageGpu.exe" $Source $Reference "$Root/preview.json" *> "$Root/preview.log"
if($LASTEXITCODE){throw 'Preview measurement failed'}
& "$Root/bin/PackageGpu.exe" $Source $Reference "$Root/full.json" stream *> "$Root/full.log"
if($LASTEXITCODE){throw 'Bounded full resolution measurement failed'}
$after=@($Source,$Reference)|ForEach-Object {(Get-FileHash -LiteralPath $_).Hash}
if(Compare-Object $orig $after){throw 'Sources changed'}
[ordered]@{sourceCommit=$manifest.sourceCommit;binarySha256=$images;inputsUnchanged=$true;source=$orig[0];reference=$orig[1]}|ConvertTo-Json -Depth 4|Set-Content "$Root/binding.json"
