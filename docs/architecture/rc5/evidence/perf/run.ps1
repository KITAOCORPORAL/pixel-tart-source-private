param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$BaselineProduct,[Parameter(Mandatory)][string]$CandidateCore,[Parameter(Mandatory)][string]$SyntheticJpeg)
$ErrorActionPreference='Stop'
$runRoot=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $runRoot){throw 'Use a new performance root'}
New-Item -ItemType Directory -Path $runRoot,(Join-Path $runRoot 'temp') | Out-Null
$env:TEMP=$env:TMP=Join-Path $runRoot 'temp';$env:DOTNET_CLI_HOME=Join-Path $runRoot 'dotnet-home'
$env:NUGET_PACKAGES=Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages'
foreach($label in @('baseline','candidate')){
 $product=if($label -eq 'baseline'){$BaselineProduct}else{$CandidateCore}
 $driver=Join-Path $runRoot ($label+'-driver')
 dotnet build (Join-Path $PSScriptRoot 'PerfStudy.csproj') -c Release "-p:ProductDir=$product" --artifacts-path (Join-Path $runRoot ($label+'-build')) -o $driver -p:NuGetAudit=false --nologo *> (Join-Path $runRoot ($label+'-build.log'))
 if($LASTEXITCODE){throw 'Performance driver build failed'}
 & (Join-Path $driver 'PerfStudy.exe') (Join-Path $runRoot $label) $label $SyntheticJpeg
 if($LASTEXITCODE){throw 'Performance observation failed'}
}
dotnet build (Join-Path $PSScriptRoot 'ThumbnailStudy.csproj') -c Release "-p:ProductDir=$BaselineProduct" --artifacts-path (Join-Path $runRoot 'thumb-build') -o (Join-Path $runRoot 'thumb-driver') -p:NuGetAudit=false --nologo *> (Join-Path $runRoot 'thumb-build.log')
if($LASTEXITCODE){throw 'Thumbnail driver build failed'}
& (Join-Path $runRoot 'thumb-driver/ThumbnailStudy.exe') (Join-Path $runRoot 'thumbnails') (Join-Path $runRoot 'baseline')
if($LASTEXITCODE){throw 'Thumbnail observation failed'}
