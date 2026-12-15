param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference = 'Stop'
$rootPath = [IO.Path]::GetFullPath($Root)
$null = New-Item -ItemType Directory -Path $rootPath
$repo = (git rev-parse --show-toplevel).Trim()
$src = Join-Path $repo 'docs/architecture/rc6/evidence/interaction'
$oldWindow = Join-Path $repo 'docs/validation/company-confirmed-edit-20261208/replay/WindowDriver.cs'
Copy-Item -LiteralPath "$src/Driver.cs","$src/Driver.csproj","$src/Observer.cs","$src/Observer.csproj" -Destination $rootPath
Copy-Item -LiteralPath $oldWindow -Destination $rootPath
# Product initialization is outside the input-to-drawing clock. The company machine
# can take longer than the old menu lookup window to first expose the photo workspace.
$driver = [IO.File]::ReadAllText("$rootPath/Driver.cs")
$find = '        Mark("show normal tool panel");'
if (!$driver.Contains($find)) { throw 'Unexpected inherited driver version' }
$init = '        Wait(e => Name(e,"PhotoExport"), "loaded photo workspace", 150);'
[IO.File]::WriteAllText("$rootPath/Driver.cs", $driver.Replace($find, $init+[Environment]::NewLine+$find))
$project = [IO.File]::ReadAllText("$rootPath/Driver.csproj").Replace('../../../../validation/company-confirmed-edit-20261208/replay/WindowDriver.cs','WindowDriver.cs')
[IO.File]::WriteAllText("$rootPath/Driver.csproj", $project)
foreach ($piece in 'Driver','Observer') {
    & dotnet build "$rootPath/$piece.csproj" -c Release --artifacts-path "$rootPath/build-$piece" -o "$rootPath/$piece" -p:NuGetAudit=false --nologo *> "$rootPath/$piece.log"
    if ($LASTEXITCODE) { Get-Content "$rootPath/$piece.log" -Tail 10; throw "$piece build failed" }
}
