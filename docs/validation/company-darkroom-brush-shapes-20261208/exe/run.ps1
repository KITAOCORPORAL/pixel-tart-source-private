param(
    [Parameter(Mandatory)][string]$RunRoot,
    [Parameter(Mandatory)][string]$CandidateDir,
    [string]$Dotnet = 'dotnet.exe'
)
$ErrorActionPreference = 'Stop'
$RunRoot = [IO.Path]::GetFullPath($RunRoot)
if (Test-Path -LiteralPath $RunRoot) { throw 'Choose a new, empty run directory' }
$package = (Resolve-Path -LiteralPath $CandidateDir).Path
$exe = Join-Path $package 'KitaoPhotoSelector.exe'
function CheckHash($path, $expected) {
    if ((Get-FileHash -LiteralPath $path).Hash -ne $expected) { throw "Identity changed: $path" }
}
CheckHash $exe '8514ef3853ee830101138e2672580a3651d23e803eeb0bf6204099996bb1761e'
CheckHash (Join-Path $package 'KitaoPhotoSelector.dll') '003e1d572bd2296a5cdc13fab044da27ed21139d30cd0201df9825362984c5b0'
CheckHash (Join-Path $package 'RAWSelectionAssistant.Core.dll') '2b7bc6d53061b75379e2ca775176f5d1db098e3799a5af721e356f8fc2f8cff8'
$fixture = Join-Path $PSScriptRoot '../replay'
CheckHash (Join-Path $fixture 'FRAME.jpg') 'f225f458908648a1c17925cbb9cd96988a43b24e15a94678c9231e3dcee2e507'
foreach ($dir in 'B','runtime','runtime-local','runtime-temp','build') {
    [IO.Directory]::CreateDirectory((Join-Path $RunRoot $dir)) | Out-Null
}
Copy-Item -LiteralPath (Join-Path $fixture 'FRAME.jpg') -Destination (Join-Path $RunRoot 'B/FRAME.jpg')
Copy-Item -LiteralPath (Join-Path $fixture 'SHAPES.json') -Destination $RunRoot
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'ShapeEntry.cs'),(Join-Path $PSScriptRoot 'NativeWindow.cs'),(Join-Path $PSScriptRoot 'ShapeReplay.csproj') -Destination (Join-Path $RunRoot 'build')
& $Dotnet build (Join-Path $RunRoot 'build/ShapeReplay.csproj') -c Release "-p:CandidateDir=$package" -o (Join-Path $RunRoot 'driver-out') --nologo
if ($LASTEXITCODE) { throw 'Driver build failed' }
$priorDotnet = $env:DOTNET_ROOT
try {
    $env:DOTNET_ROOT = Split-Path -Parent (Get-Command $Dotnet -CommandType Application | Select-Object -First 1).Source
    python -B (Join-Path $PSScriptRoot 'desktop.py') --cwd (Join-Path $RunRoot 'driver-out') -- (Join-Path $RunRoot 'driver-out/ShapeReplay.exe') $RunRoot $exe
    if ($LASTEXITCODE) { throw "Native scenario failed. See $RunRoot/ui.log" }
} finally {
    $env:DOTNET_ROOT = $priorDotnet
}
python -B (Join-Path $PSScriptRoot 'verify.py') $RunRoot
if ($LASTEXITCODE) { throw 'Decoded image verification failed' }
