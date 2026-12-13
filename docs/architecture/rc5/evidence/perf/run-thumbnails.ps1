param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$Product)
$ErrorActionPreference='Stop'
$Root=(Resolve-Path -LiteralPath $Root).Path
$Product=(Resolve-Path -LiteralPath $Product).Path
$env:TEMP=$env:TMP=Join-Path $Root 'temp'
$env:DOTNET_CLI_HOME=Join-Path $Root 'dotnet-home'
$env:NUGET_PACKAGES=Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages'
foreach($study in 'ThumbnailStudy','SustainedStudy'){
 $driver=Join-Path $Root "$study-driver"
 if((Test-Path -LiteralPath $driver) -or (Test-Path -LiteralPath "$Root/$study-final")){throw 'Use a new paired run'}
 dotnet build "$PSScriptRoot/$study.csproj" -c Release "-p:ProductDir=$Product" --artifacts-path "$Root/$study-build" -o $driver -p:NuGetAudit=false --nologo *> "$Root/$study-build.log"
 if($LASTEXITCODE){throw 'Thumbnail study build failed'}
 if((Get-FileHash "$driver/PixelTart.Modules.AssetLibrary.dll").Hash -ine (Get-FileHash "$Product/PixelTart.Modules.AssetLibrary.dll").Hash){throw 'Assembly mismatch'}
 $fixture="$Root/candidate"
 if($study -eq 'SustainedStudy'){$fixture="$fixture/5000/photos"}
 & "$driver/$study.exe" "$Root/$study-final" $fixture
 if($LASTEXITCODE){throw 'Thumbnail study failed'}
}
