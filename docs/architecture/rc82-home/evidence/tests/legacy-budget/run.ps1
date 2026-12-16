param([Parameter(Mandatory)][string]$TestRoot,[Parameter(Mandatory)][string]$SourceCommit,[Parameter(Mandatory)][string]$RawA330,[Parameter(Mandatory)][string]$RawA550,[Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$PsutilDirectory)
$ErrorActionPreference='Stop';$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Fresh independent output required'}
$TestRoot=(Resolve-Path -LiteralPath $TestRoot).Path
$candidate=Get-Content (Join-Path $TestRoot 'candidate.json') -Raw|ConvertFrom-Json
if($candidate.sourceCommit -cne $SourceCommit -or $candidate.customBuildConstants){throw 'Ordinary source-bound test components required'}
$seeds=@(@{path=$RawA330;sha='e5737fc8debb5ddea8d557de050565f3516635e093d246450ea2b3d1a27947a3'},@{path=$RawA550;sha='5f1f9b5b7899d983042ca038e7718b4ef6bb9d0f54ce05c15b66bf86316c02dd'})
foreach($seed in $seeds){if((Get-FileHash -LiteralPath $seed.path).Hash.ToLowerInvariant() -cne $seed.sha){throw 'Authorized input SHA differs'}}
$product=Join-Path $TestRoot 'build/bin/RAWSelectionAssistant.WpfTests/release';$map=@{}
foreach($name in @('KitaoPhotoSelector.dll','RAWSelectionAssistant.Core.dll','PixelTart.Modules.AssetLibrary.dll')){
 $image=@($candidate.binaryImages|Where-Object {$_.path -like '*RAWSelectionAssistant.WpfTests*' -and [IO.Path]::GetFileName($_.path) -eq $name})
 if($image.Count-ne 1 -or (Get-FileHash (Join-Path $product $name)).Hash.ToLowerInvariant() -cne $image[0].sha256){throw 'Production component differs'};$map[$name]=$image[0].sha256
}
New-Item -ItemType Directory -Path $Root,(Join-Path $Root 'runtime'),(Join-Path $Root 'temp'),(Join-Path $Root 'local')|Out-Null
@{sourceCommit=$SourceCommit;binarySha256=$map}|ConvertTo-Json|Set-Content (Join-Path $Root 'binding.private.json') -Encoding utf8NoBOM
$manifest=for($i=0;$i-lt 6;$i++){$seed=$seeds[$i%2];$name='photo-{0:D2}.ARW'-f $i;Copy-Item -LiteralPath $seed.path -Destination (Join-Path $Root $name);@{name=$name;sha256=$seed.sha}}
ConvertTo-Json -InputObject @($manifest)|Set-Content (Join-Path $Root 'input.private.json') -Encoding utf8NoBOM
& dotnet build (Join-Path $PSScriptRoot 'LegacyBudget.csproj') -c Release "-p:ProductDir=$product" --artifacts-path (Join-Path $Root 'build') -o (Join-Path $Root 'tools') -p:NuGetAudit=false --nologo *> (Join-Path $Root 'build.log')
if($LASTEXITCODE){throw 'Helper build failed'}
$repo=(git rev-parse --show-toplevel).Trim();$python=@(Get-Command python.exe -CommandType Application)[0].Source
Get-ChildItem Env: |Where-Object {$_.Name -match '^(KITAO_|PIXEL_?TART|ARCH_|DOTNET_STARTUP_HOOKS)'}|ForEach-Object {Remove-Item -LiteralPath ('Env:'+$_.Name)}
$env:PIXEL_TART_ISOLATED_RUNTIME='1';$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT=Join-Path $Root 'runtime';$env:TEMP=$env:TMP=Join-Path $Root 'temp';$env:LOCALAPPDATA=Join-Path $Root 'local';$env:PYTHONPATH=$PsutilDirectory
& $python -B (Join-Path $repo 'docs/architecture/20261213/evidence/workbench/desktop.py') --cwd (Join-Path $Root 'tools') -- $python -B (Join-Path $PSScriptRoot '../observe82.py') --trace (Join-Path $Root 'processes.jsonl') -- $python -B (Join-Path $PSScriptRoot '../guard82.py') --receipt (Join-Path $Root 'guard.json') -- (Join-Path $Root 'tools/LegacyBudget.exe') $Root *> (Join-Path $Root 'launcher.log')
if($LASTEXITCODE){throw 'Original probe failed; preserve every output'}
Get-Content (Join-Path $Root 'result.json') -Raw
