param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$Release=(Resolve-Path -LiteralPath $Release).Path;$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Use a new isolated generated-byte output root'}
$product=(Resolve-Path -LiteralPath (Join-Path $Release 'unpacked/GuangJing-x64')).Path
$manifest=Get-Content (Join-Path $Release 'package.json') -Raw|ConvertFrom-Json
if($manifest.sourceCommit -cnotmatch '^[a-f0-9]{40}$' -or !$manifest.verifiedEveryFile){throw 'Verified release required'}
$names=@('RAWSelectionAssistant.Core.dll','Microsoft.Data.Sqlite.dll','SQLitePCLRaw.core.dll','SQLitePCLRaw.batteries_v2.dll','SQLitePCLRaw.provider.e_sqlite3.dll','e_sqlite3.dll')
foreach($n in $names){if((Get-FileHash (Join-Path $product $n)).Hash.ToLowerInvariant() -ne $manifest.files.('GuangJing-x64/'+$n).sha256){throw 'Published component mismatch'}}
New-Item -ItemType Directory -Path $Root,(Join-Path $Root 'temp')|Out-Null
$env:TEMP=$env:TMP=Join-Path $Root 'temp'
$original=(Resolve-Path (Join-Path $PSScriptRoot '../../../rc6/evidence/recovery')).Path
& dotnet build (Join-Path $original 'Interruption.csproj') -c Release "-p:ProductDir=$product" --artifacts-path (Join-Path $Root 'build') -o (Join-Path $Root 'driver') -p:NuGetAudit=false --nologo *> (Join-Path $Root 'build.log')
if($LASTEXITCODE){throw 'Helper build failed'}
$components=[ordered]@{}
foreach($n in $names){$h=(Get-FileHash (Join-Path $Root ('driver/'+$n))).Hash.ToLowerInvariant();if($h -ne $manifest.files.('GuangJing-x64/'+$n).sha256){throw 'Loaded component mismatch'};$components[$n]=$h}
$driver=Join-Path $Root 'driver/Interruption.exe';$rows=@();$boundaries=[ordered]@{before=71;copying=72;staged=73;verified=76;published=74;journaled=75;recorded=77}
foreach($stage in $boundaries.Keys){$case=Join-Path $Root $stage;& $driver prepare $stage $case *> (Join-Path $Root ($stage+'-prepare.log'));$prep=$LASTEXITCODE;if($prep -ne $boundaries[$stage]){throw "Expected self-exit boundary not reached: $stage"};& $driver recover $stage $case *> (Join-Path $Root ($stage+'-recover.log'));if($LASTEXITCODE){throw "Recovery failed: $stage"};$result=Get-Content (Join-Path $case 'RESULT.json') -Raw|ConvertFrom-Json;if($result.safety -ne 'PASS' -or $result.coreSha256.ToLowerInvariant() -ne $components['RAWSelectionAssistant.Core.dll']){throw 'Wrong recovery result'};$rows+=@{stage=$stage;prepareExit=$prep;result=$result}}
$case=Join-Path $Root 'recovery-crash';& $driver prepare published $case *> (Join-Path $Root 'recovery-crash-prepare.log');if($LASTEXITCODE -ne 74){throw 'Publication boundary not reached'};& $driver recover-crash published $case *> (Join-Path $Root 'recovery-crash-again.log');if($LASTEXITCODE -ne 77){throw 'Recovery interruption boundary not reached'};& $driver recover published $case *> (Join-Path $Root 'recovery-crash-final.log');if($LASTEXITCODE){throw 'Second recovery failed'};$rows+=@{stage='recovery-crash';result=(Get-Content (Join-Path $case 'RESULT.json') -Raw|ConvertFrom-Json)}
[ordered]@{sourceCommit=$manifest.sourceCommit;scope='Ordinary second RC8 published Core, eight generated-byte helper self-exit cases; no app or external process termination, no physical power loss';coreSHA256=$components['RAWSelectionAssistant.Core.dll'];components=$components;originalHelperSHA256=(Get-FileHash (Join-Path $original 'Interruption.cs')).Hash.ToLowerInvariant();cases=$rows}|ConvertTo-Json -Depth 10|Set-Content (Join-Path $Root 'summary.json') -Encoding utf8NoBOM
