param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$SourceCommit)
$ErrorActionPreference='Stop'
if ((git rev-parse HEAD).Trim() -ne $SourceCommit -or (git status --porcelain -- src tests build Directory.Build.props)) { throw 'Use the exact clean product checkout.' }
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Use an empty new build directory'}
$env:TEMP=$env:TMP=Join-Path $Root 'temp'
New-Item -ItemType Directory -Path $Root,$env:TEMP | Out-Null
$jobs=@(
 @('GuangJing-x64','src/RAWSelectionAssistant/RAWSelectionAssistant.csproj','KitaoPhotoSelector.exe'),
 @('service','src/PixelTart.SelectionApi.Server/PixelTart.SelectionApi.Server.csproj','PixelTart.SelectionApi.Server.exe')
)
$entries=@()
foreach($job in $jobs){
 $name=$job[0];$dest=Join-Path $Root "stage/$name"; $timer=[Diagnostics.Stopwatch]::StartNew()
 dotnet publish $job[1] -c Release -r win-x64 --self-contained true --artifacts-path "$Root/build-$name" -p:NuGetAudit=false -p:IncludeSourceRevisionInInformationalVersion=false "-p:InformationalVersion=2.3.0+$SourceCommit" -o $dest --nologo *> "$Root/$name.log"
 if($LASTEXITCODE){Get-Content "$Root/$name.log" -Tail 10;throw 'Publish failed'}
 $timer.Stop();$version=(Get-Item -LiteralPath (Join-Path $dest $job[2])).VersionInfo.ProductVersion
 if($version -cne "2.3.0+$SourceCommit"){throw "Unexpected image version $version"}
 $entries+=[ordered]@{component=$name;productVersion=$version;seconds=[math]::Round($timer.Elapsed.TotalSeconds,3);warningLines=@(Select-String -LiteralPath "$Root/$name.log" -Pattern ': warning [A-Z]+[0-9]+').Count}
 Write-Output "$name $version"
}
$entries|ConvertTo-Json -Depth 4|Set-Content -LiteralPath "$Root/publish.json" -Encoding utf8
