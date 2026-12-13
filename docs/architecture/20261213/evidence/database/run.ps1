param([Parameter(Mandatory)][string]$Artifacts,[Parameter(Mandatory)][string]$RunRoot)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $RunRoot){ throw 'Use an unused output root' }
$product=Join-Path $Artifacts 'rc4/unpacked/GuangJing-x64'
$manifest=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../rc4-file-sha256.json') | ConvertFrom-Json -AsHashtable
foreach($name in 'Microsoft.Data.Sqlite.dll','e_sqlite3.dll','SQLitePCLRaw.core.dll','SQLitePCLRaw.provider.e_sqlite3.dll','SQLitePCLRaw.batteries_v2.dll'){
 if((Get-FileHash -LiteralPath (Join-Path $product $name)).Hash -ne $manifest["GuangJing-x64/$name"]){throw 'SQLite assembly mismatch'}
}
$repo=Join-Path $PSScriptRoot '../../../../../src/RAWSelectionAssistant.Core/Services/Database/IdentityBridgeRepository.cs'
dotnet build (Join-Path $PSScriptRoot 'PlanStudy.csproj') -c Release "-p:ProductDir=$product" --artifacts-path (Join-Path $RunRoot 'artifacts') -o (Join-Path $RunRoot 'bin') -p:NuGetAudit=false --nologo -v quiet
if($LASTEXITCODE){throw 'Build failed'}
& (Join-Path $RunRoot 'bin/PlanStudy.exe') (Join-Path $Artifacts 'shot-workbench-rc4-02') $repo (Join-Path $RunRoot 'RESULT.json')
if($LASTEXITCODE){throw 'Study failed'}
