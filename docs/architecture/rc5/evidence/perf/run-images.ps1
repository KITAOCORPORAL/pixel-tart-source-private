param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$BaselineProduct,[Parameter(Mandatory)][string]$CandidateCore,[Parameter(Mandatory)][string]$RawA,[Parameter(Mandatory)][string]$RawB)
$ErrorActionPreference='Stop'
$runRoot=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $runRoot){throw 'Use a new image-performance root'}
foreach($inputPath in @($BaselineProduct,$CandidateCore,$RawA,$RawB)){if(-not(Test-Path -LiteralPath $inputPath)){throw 'Missing input; no run started'}}
New-Item -ItemType Directory -Path $runRoot,(Join-Path $runRoot 'temp') | Out-Null
$env:TEMP=$env:TMP=Join-Path $runRoot 'temp';$env:DOTNET_CLI_HOME=Join-Path $runRoot 'dotnet-home'
$env:NUGET_PACKAGES=Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget/packages'
foreach($label in @('baseline','candidate')){
 $core=if($label -eq 'baseline'){$BaselineProduct}else{$CandidateCore}
 foreach($study in @('ExportStudy','ProxyStudy')){
  $driver=Join-Path $runRoot ($label+'-'+$study+'-driver')
  dotnet build (Join-Path $PSScriptRoot ($study+'.csproj')) -c Release "-p:ProductDir=$BaselineProduct" "-p:CoreDir=$core" --artifacts-path (Join-Path $runRoot ($label+'-'+$study+'-build')) -o $driver -p:NuGetAudit=false --nologo *> (Join-Path $runRoot ($label+'-'+$study+'-build.log'))
  if($LASTEXITCODE){throw 'Image service probe build failed'}
  if($study -eq 'ExportStudy'){
   & (Join-Path $driver 'ExportStudy.exe') (Join-Path $runRoot ($label+'-export')) $label $RawA $RawB
  }else{
   & (Join-Path $driver 'ProxyStudy.exe') (Join-Path $runRoot ($label+'-proxy')) $label (Join-Path $runRoot ($label+'-export/outputs')) $RawA $RawB
  }
  if($LASTEXITCODE){throw 'Image service observation failed; preserve this root and use a new root for retry'}
 }
}
