param([Parameter(Mandatory)][string]$Artifacts)
$ErrorActionPreference='Stop'
$fixtures=Get-ChildItem 'docs/validation/home-r55-v3-numerical-20261101/fixtures' -Recurse -File | Where-Object Extension -In '.jpg','.png','.tif','.tiff' | Sort-Object Name
if($fixtures.Count -lt 2 -or ($fixtures | Group-Object BaseName | Where-Object Count -gt 1)){throw 'Invalid or ambiguous fixture list'}
$root=Join-Path $Artifacts 'image-check-rc4'
if(Test-Path -LiteralPath $root){throw 'Use a new artifacts root'}
New-Item -ItemType Directory -Path $root | Out-Null
$env:PIXEL_TART_ISOLATED_RUNTIME='1'; $env:KITAO_TEST_RESOURCE_ROOT=$pwd.Path
$env:KITAO_V3_NUMERIC_INPUTS=Join-Path $root 'input-list.json'
$fixtures.FullName | ConvertTo-Json | Set-Content -Encoding utf8 -LiteralPath $env:KITAO_V3_NUMERIC_INPUTS
$env:KITAO_V3_NUMERIC_OUTPUT=Join-Path $root 'numerical'
$env:KITAO_DARKROOM_AB=Join-Path $root 'pixel'
$env:KITAO_COLOR_TOOLS_FILM=Join-Path $root 'film'
$env:KITAO_COLOR_TOOLS_VISUAL=Join-Path $root 'visual'
$targets=@('V3NumericalStageTests.ExtractNativeColorAndOrientationStages','DarkroomPixelABTests.FixedInputPreviewAndEncodedPixels','ColorToolsFilmWorkflowTests.WideToolsMaskUndoVariantResourceDraftFilmAndPublishing','ColorToolsFilmWorkflowTests.IndependentProcessWideToolsAndFilmReopen')
foreach($target in $targets){
 if($target -match 'IndependentProcess'){
   $env:KITAO_COLOR_TOOLS_REOPEN=Join-Path $env:KITAO_COLOR_TOOLS_FILM 'workflow'
   if(!(Test-Path -LiteralPath "$env:KITAO_COLOR_TOOLS_REOPEN/wide-tools.ptstudio.json") -or !(Test-Path -LiteralPath "$env:KITAO_COLOR_TOOLS_REOPEN/film.ptstudio.json")) {Write-Output 'Reopen blocked by absent preceding sessions';continue}
 }
 $out=Join-Path $root $target
 $env:PIXEL_TART_ISOLATED_RUNTIME_ROOT=Join-Path $out 'runtime'; $env:TMP=$env:TEMP=Join-Path $out 'temp'
 New-Item -ItemType Directory -Path $env:TEMP,$env:PIXEL_TART_ISOLATED_RUNTIME_ROOT | Out-Null
 dotnet test tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj -c Release --no-build --nologo --filter "FullyQualifiedName~.$target" --logger 'trx;LogFileName=run.trx' --results-directory $out --blame-hang --blame-hang-timeout 4m --blame-hang-dump-type none *> "$out/test.log"
 "$target $LASTEXITCODE" | Tee-Object -FilePath "$root/status.txt" -Append
 Get-Content "$out/test.log" -Tail 1
}
