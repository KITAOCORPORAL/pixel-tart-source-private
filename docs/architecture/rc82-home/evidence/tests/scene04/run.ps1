param([Parameter(Mandatory)][string]$TestRoot,[Parameter(Mandatory)][string]$RawA550,[Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$PsutilDirectory)
$ErrorActionPreference='Stop'
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Fresh isolated output required'}
$TestRoot=(Resolve-Path -LiteralPath $TestRoot).Path
$receipt=Get-Content (Join-Path $TestRoot 'candidate.json') -Raw|ConvertFrom-Json
if($receipt.sourceCommit -cne 'a654bd2dc92e1511fa240e637e28bd9072e9f884' -or $receipt.customBuildConstants){throw 'Fourth ordinary Release required'}
$expected='5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd'
if((Get-FileHash -LiteralPath $RawA550).Hash.ToLowerInvariant() -cne $expected){throw 'Authorized input SHA differs'}
$product=Join-Path $TestRoot 'build/bin/RAWSelectionAssistant.WpfTests/release'
$map=@{}
foreach($name in @('KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll','PixelTart.Modules.AssetLibrary.dll')){
 $image=@($receipt.binaryImages|Where-Object {$_.path -like '*RAWSelectionAssistant.WpfTests*' -and [IO.Path]::GetFileName($_.path) -eq $name})
 if($image.Count -ne 1 -or (Get-FileHash (Join-Path $product $name)).Hash.ToLowerInvariant() -cne $image[0].sha256){throw 'Production assembly binding differs'}
 $map[$name]=$image[0].sha256
}
New-Item -ItemType Directory -Path $Root | Out-Null
Copy-Item -LiteralPath $RawA550 -Destination (Join-Path $Root 'a550.ARW')
@{sourceCommit=$receipt.sourceCommit;binarySha256=$map}|ConvertTo-Json|Set-Content (Join-Path $Root 'binding.private.json') -Encoding utf8NoBOM
& dotnet build (Join-Path $PSScriptRoot '../scene03/SceneProbe.csproj') -c Release "-p:ProductDir=$product" --artifacts-path (Join-Path $Root 'build') -o (Join-Path $Root 'tools') -p:NuGetAudit=false --nologo *> (Join-Path $Root 'build.log')
if($LASTEXITCODE){throw 'Isolated helper build failed'}
$repo=(git rev-parse --show-toplevel).Trim()
$python=@(Get-Command python.exe -CommandType Application)[0].Source
foreach($phase in @('write','reopen')){
 Get-ChildItem Env: |Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART|ARCH_|DOTNET_STARTUP_HOOKS)'}|ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
 foreach($name in @('runtime','temp','local')){New-Item -ItemType Directory -Path (Join-Path $Root "$phase-$name")|Out-Null}
 $env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT=Join-Path $Root "$phase-runtime"
 $env:LOCALAPPDATA=Join-Path $Root "$phase-local";$env:TEMP=$env:TMP=Join-Path $Root "$phase-temp";$env:PYTHONPATH=$PsutilDirectory
 & $python -B (Join-Path $repo 'docs/architecture/20261213/evidence/workbench/desktop.py') --cwd (Join-Path $Root 'tools') -- $python -B (Join-Path $PSScriptRoot '../observe82.py') --trace (Join-Path $Root "$phase-processes.jsonl") -- $python -B (Join-Path $PSScriptRoot '../guard82.py') --receipt (Join-Path $Root "$phase-guard.json") -- (Join-Path $Root 'tools/SceneProbe.exe') $phase $Root $product *> (Join-Path $Root "$phase-launcher.log")
 if($LASTEXITCODE){throw "Original $phase assertions failed; preserve every output"}
}
if((Get-FileHash (Join-Path $Root 'a550.ARW')).Hash.ToLowerInvariant() -cne $expected){throw 'Isolated source changed'}
