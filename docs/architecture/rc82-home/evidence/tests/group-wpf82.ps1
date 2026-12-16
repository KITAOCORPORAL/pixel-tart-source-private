param([Parameter(Mandatory)][string]$SourceCommit,[Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$BuildRoot,[Parameter(Mandatory)][string]$PsutilDirectory,[string]$RawA330,[string]$RawA550)
$ErrorActionPreference='Stop'
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Fresh grouped coverage root required'}
if((git rev-parse HEAD).Trim() -ne $SourceCommit){throw 'Source differs'}
New-Item -ItemType Directory -Path $Root | Out-Null
# This partition is exhaustive by construction: the original remainder plus every
# new RC82 class, with unchanged class-internal ordering and assertions.
$classes=@('Rc82CmsTests','Rc82CurveTests','Rc82FrameEvidenceTests','Rc82GraphSelectionWpfTests','Rc82LinearQualifierTests','Rc82MixerTests','Rc82SkinSafetyTests','Rc82WorkflowTests','Rc82RestoredNavigationTests')
$groups=@([ordered]@{name='original-remainder';filter=($classes|ForEach-Object {"FullyQualifiedName!~.$_."}) -join '&'})
foreach($class in $classes){$groups+=@([ordered]@{name=$class;filter="FullyQualifiedName~.$class."})}
$project='tests/RAWSelectionAssistant.WpfTests/RAWSelectionAssistant.WpfTests.csproj'
$groups|ConvertTo-Json|Set-Content (Join-Path $Root 'groups.json') -Encoding utf8NoBOM
$build=Join-Path $BuildRoot 'build'
# Discovery only, before any tests. Preserve every duplicate display-name occurrence.
$dotnet=@(Get-Command dotnet -CommandType Application)[0].Source
& $dotnet test $project -c Release --artifacts-path $build --no-build --list-tests --nologo *> (Join-Path $Root 'all-discovery.log')
if($LASTEXITCODE){throw 'Full discovery failed'}
foreach($group in $groups){
 & $dotnet test $project -c Release --artifacts-path $build --no-build --list-tests --nologo --filter $group.filter *> (Join-Path $Root ($group.name+'.discovery.log'))
 if($LASTEXITCODE){throw 'Partition discovery failed'}
}
& python.exe -B (Join-Path $PSScriptRoot 'group-coverage82.py') --root $Root --mode discovery
if($LASTEXITCODE){throw 'Partition does not match complete discovery; do not run'}
foreach($group in $groups){
 & (Join-Path $PSScriptRoot 'rerun-wpf82.ps1') -SourceCommit $SourceCommit -Root (Join-Path $Root $group.name) -BuildRoot $BuildRoot -PsutilDirectory $PsutilDirectory -RawA330 $RawA330 -RawA550 $RawA550 -Filter $group.filter
}
& python.exe -B (Join-Path $PSScriptRoot 'group-coverage82.py') --root $Root --mode results
if($LASTEXITCODE){throw 'Grouped execution incomplete; original outcomes retained'}
