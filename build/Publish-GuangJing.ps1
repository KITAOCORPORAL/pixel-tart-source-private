param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$SourceCommit)
$ErrorActionPreference='Stop'
$Root=[IO.Path]::GetFullPath($Root)
if (![IO.Path]::IsPathFullyQualified([string]$env:GUANGJING_HOME) -or
    ![IO.Path]::GetRelativePath((Join-Path $env:GUANGJING_HOME 'Artifacts'), $Root).StartsWith('RC83-') -or
    (Split-Path (Split-Path (Split-Path $Root -Parent) -Parent) -Leaf) -ne 'Artifacts') {throw 'Use Invoke-GuangJing -Stage Publish'}
if ((Test-Path -LiteralPath $Root) -or $SourceCommit -cnotmatch '^[0-9a-f]{40}$' -or (git rev-parse HEAD).Trim() -ne $SourceCommit -or (git status --porcelain -- src tests build RAWSelectionAssistant.sln)) {
    throw 'Use the frozen checkout and a new output directory.'
}
New-Item -ItemType Directory -Path "$Root/temp" | Out-Null
$env:TEMP=$env:TMP="$Root/temp"
$records=foreach($target in @(
    @('GuangJing-x64','src/RAWSelectionAssistant/RAWSelectionAssistant.csproj','KitaoPhotoSelector.exe'),
    @('service','src/PixelTart.SelectionApi.Server/PixelTart.SelectionApi.Server.csproj','PixelTart.SelectionApi.Server.exe')
)) {
    $name=$target[0];$project=$target[1];$exe=$target[2]
    $folder="$Root/stage/$name";$log="$Root/$name.log"
    $watch=[Diagnostics.Stopwatch]::StartNew()
    & dotnet publish $project -c Release -r win-x64 --self-contained true -o $folder --artifacts-path "$Root/build-$name" -p:ShouldUnsetParentConfigurationAndPlatform=false -p:NuGetAudit=false -p:DebugType=None -p:DebugSymbols=false -p:IncludeSourceRevisionInInformationalVersion=false "-p:InformationalVersion=2.3.0+$SourceCommit" -m:3 --nologo *> $log
    $watch.Stop()
    if ($LASTEXITCODE) {throw "Publishing $name failed"}
    $version=(Get-Item -LiteralPath "$folder/$exe").VersionInfo.ProductVersion
    if ($version -cne "2.3.0+$SourceCommit") {throw 'Wrong product version'}
    [ordered]@{component=$name;productVersion=$version;seconds=[Math]::Round($watch.Elapsed.TotalSeconds,3);warningLines=@(Select-String -Path $log -Pattern 'warning \w+\d+:').Count}
}
if ((git rev-parse HEAD).Trim() -ne $SourceCommit -or (git status --porcelain -- src tests build RAWSelectionAssistant.sln)) {throw 'Checkout changed'}
$records | ConvertTo-Json -Depth 4 | Set-Content "$Root/publish.json" -Encoding utf8NoBOM
& python.exe -B "$PSScriptRoot/package83.py" $Root "$Root/package.json" > "$Root/package.log"
if ($LASTEXITCODE) {throw 'Package verification failed'}
& python.exe -B "$PSScriptRoot/../docs/architecture/rc82-home/evidence/release/verify-archive.py" $Root
if ($LASTEXITCODE) {throw 'Archive and extraction check failed'}
$manifest=Get-Content -LiteralPath "$Root/package.json" -Raw | ConvertFrom-Json -AsHashtable
$label=Split-Path (Split-Path $Root -Parent) -Leaf
$release=Join-Path $env:GUANGJING_HOME "Releases/$label"
$archiveDir=Join-Path $env:GUANGJING_HOME "Packages/$label"
if ((Test-Path -LiteralPath $release) -or (Test-Path -LiteralPath $archiveDir)) {throw 'Existing candidate preserved'}
New-Item -ItemType Directory -Path $archiveDir | Out-Null
# Atomic, same-volume promotions only. No desktop change until independent acceptance.
[IO.Directory]::Move("$Root/unpacked",$release)
[IO.File]::Move((Join-Path $Root $manifest.archive),(Join-Path $archiveDir $manifest.archive))
Copy-Item -LiteralPath "$Root/package.json","$Root/verified.json" -Destination $archiveDir
Get-Content "$Root/package.log"
