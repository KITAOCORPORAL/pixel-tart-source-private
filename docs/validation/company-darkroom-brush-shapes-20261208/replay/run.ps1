# Run with PowerShell 7, a .NET 10 SDK and Python with NumPy. OutputRoot must be new.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][string]$FrozenCore,
    [Parameter(Mandatory)][string]$OutputRoot,
    [string]$Python = 'python'
)
$ErrorActionPreference = 'Stop'
$dotnetExe = (Resolve-Path -LiteralPath $Dotnet).Path
$core = (Resolve-Path -LiteralPath $FrozenCore).Path
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../../..')).Path
$root = [IO.Path]::GetFullPath($OutputRoot)
if (Test-Path -LiteralPath $root) { throw "OutputRoot exists: $root" }
[void](New-Item -ItemType Directory -Path $root)
$priorDotnet = $env:DOTNET_ROOT
$priorResults = $env:KITAO_BRUSH_SHAPE_RESULTS
$priorSources = $env:KITAO_TEST_RESOURCE_ROOT
try {
    $env:DOTNET_ROOT = Split-Path -Parent $dotnetExe
    $env:KITAO_TEST_RESOURCE_ROOT = $repo
    $env:KITAO_BRUSH_SHAPE_RESULTS = Join-Path $root 'results'
    foreach ($setting in 'ExposureBrushCandidateBuild', 'WholeAppDiagnosticBuild') {
        $project = Join-Path $repo 'tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj'
        & $dotnetExe test $project -c Release "-p:$setting=true" --artifacts-path (Join-Path $root $setting) --filter 'FullyQualifiedName~ExposureBrushShapeTests' --logger 'console;verbosity=normal'
        if ($LASTEXITCODE) { throw "$setting tests failed with $LASTEXITCODE" }
    }
    & $Python (Join-Path $PSScriptRoot 'verify_shapes.py') --dotnet $dotnetExe --frozen-core $core --wpf-results $env:KITAO_BRUSH_SHAPE_RESULTS --output (Join-Path $root 'MASK_RESULTS.json')
    if ($LASTEXITCODE) { throw "Coverage verification failed with $LASTEXITCODE" }
} finally {
    $env:DOTNET_ROOT = $priorDotnet
    $env:KITAO_BRUSH_SHAPE_RESULTS = $priorResults
    $env:KITAO_TEST_RESOURCE_ROOT = $priorSources
}
