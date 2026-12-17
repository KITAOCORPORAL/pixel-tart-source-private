#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('Inspect', 'Build', 'Publish', 'BuildTests')][string]$Stage = 'Build',
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]{0,40}$')][string]$Run = (Get-Date -Format 'yyyyMMdd-HHmmss')
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or ![IO.Path]::IsPathFullyQualified([string]$env:GUANGJING_HOME)) {
    throw 'Set GUANGJING_HOME to an existing dedicated local Windows directory in this process.'
}
$homeRoot = [IO.Path]::GetFullPath($env:GUANGJING_HOME).TrimEnd('\')
if ($homeRoot -notmatch '^[A-Za-z]:\\.+') {throw 'Dedicated folder required'}
$volume = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($homeRoot))
$system = [IO.DriveInfo]::new($env:SystemDrive)
if (!$volume.IsReady -or $volume.DriveType -ne 'Fixed' -or !(Test-Path -LiteralPath $homeRoot -PathType Container)) {throw 'Storage not available'}
function Assert-StorageFolder([string]$Path) {
    $item = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $item) {
        if ($item.Exists -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw "Linked output rejected: $Path"}
        $item = $item.Parent
    }
}
Assert-StorageFolder $homeRoot
$required = @{Inspect=0;Build=8GB;Publish=10GB;BuildTests=15GB}[$Stage]
$before = @($system.AvailableFreeSpace, $volume.AvailableFreeSpace)
if ($before[0] -lt 2GB -or $before[1] -lt ($required + $(if ($volume.Name -eq $system.Name) {2GB} else {0}))) {throw 'Insufficient free space on system or project drive'}
$paths = @{
    TEMP='Temp'; TMP='Temp'; DOTNET_CLI_HOME='Cache/dotnet'; NUGET_PACKAGES='Cache/NuGet/packages'
    NUGET_HTTP_CACHE_PATH='Cache/NuGet/http'; NUGET_SCRATCH='Cache/NuGet/scratch'; NUGET_PLUGINS_CACHE_PATH='Cache/NuGet/plugins'
}
foreach ($path in @($paths.Values) + @('Artifacts','Reports','Packages','Releases','Workspaces')) {Assert-StorageFolder (Join-Path $homeRoot $path)}
if ($Stage -eq 'Inspect') {return [pscustomobject]@{SystemFree=$before[0];DataFree=$before[1];Storage=$homeRoot}}
$repoRoot = Split-Path -Parent $PSScriptRoot
$original = @{}
Push-Location -LiteralPath $repoRoot
try {
    foreach ($entry in $paths.GetEnumerator()) {
        $original[$entry.Key] = [Environment]::GetEnvironmentVariable($entry.Key)
        $folder = [IO.Directory]::CreateDirectory((Join-Path $homeRoot $entry.Value))
        [Environment]::SetEnvironmentVariable($entry.Key, $folder.FullName, 'Process')
    }
    $rev = (git rev-parse HEAD).Trim()
    if ($LASTEXITCODE -or $rev -cnotmatch '^[a-f0-9]{40}$') {throw 'Source revision missing'}
    $label = "RC83-$($rev.Substring(0,8))-$Run"
    $output = Join-Path $homeRoot "Artifacts/$label"
    $log = Join-Path $homeRoot "Reports/$label"
    foreach ($dir in @($output, $log)) {
        if (Test-Path -LiteralPath $dir) {throw 'Use a fresh run identifier'}
        New-Item -ItemType Directory -Path $dir | Out-Null
    }
    $tools = Join-Path $repoRoot 'docs/architecture/rc82-home/evidence'
    if ($Stage -eq 'Publish') {
        & "$PSScriptRoot/Publish-GuangJing.ps1" -Root "$output/release" -SourceCommit $rev
    } else {
        & dotnet build RAWSelectionAssistant.sln -c Release --artifacts-path "$output/solution" -p:ShouldUnsetParentConfigurationAndPlatform=false -p:NuGetAudit=false -m:3 --nologo *> "$log/build.log"
        if ($LASTEXITCODE) {throw "Build failed, see $log/build.log"}
        & node --test tests/SelectionMiniProgram.Tests/selection-client.test.js *> "$log/client.log"
        if ($LASTEXITCODE) {throw 'Client tests failed'}
        if ($Stage -eq 'BuildTests') {& "$tools/tests/run-release82.ps1" -Stage Build -Root "$output/tests" -SourceCommit $rev}
    }
    [ordered]@{source=$rev;stage=$Stage;before=$before;after=@($system.AvailableFreeSpace,$volume.AvailableFreeSpace);outputs=$output} | ConvertTo-Json | Set-Content -LiteralPath "$log/storage.json"
} finally {
    foreach ($key in $original.Keys) {[Environment]::SetEnvironmentVariable($key,$original[$key],'Process')}
    Pop-Location
}
