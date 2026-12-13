param([Parameter(Mandatory)][string]$Repo,[Parameter(Mandatory)][string]$ProductDir,[Parameter(Mandatory)][string]$RunRoot)
$ErrorActionPreference='Stop'
$target=[IO.Path]::GetFullPath($RunRoot)
if(Test-Path -LiteralPath $target){throw 'RunRoot exists; preserve original results and choose a new directory'}
$dll=Join-Path $ProductDir 'RAWSelectionAssistant.Core.dll'
if((Get-FileHash -LiteralPath $dll).Hash -ne 'E8E4A7317C9DA4140E0005D3F5CD8518296C2F95E6186E964B8347528FC54EC7'){throw 'This study binds the verified 8b11c26f product Core'}
New-Item -ItemType Directory -Path $target | Out-Null
foreach($name in 'Program.cs','RowStudy.csproj','run.py','run_stable.py'){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $target $name)}
$before=git -C $Repo show '8b11c26f^:src/RAWSelectionAssistant.Core/Services/Projects/HighPrecisionExportRows.cs'
if($LASTEXITCODE){throw 'Pinned original source unavailable'}
[IO.File]::WriteAllText((Join-Path $target 'RowsBefore.cs'),($before -join "`n").Replace('HighPrecisionExportRows','RowsBefore'))
dotnet build (Join-Path $target 'RowStudy.csproj') -c Release -o (Join-Path $target 'bin') "-p:ProductDir=$ProductDir" --nologo -v minimal
if($LASTEXITCODE){throw 'RowStudy build failed'}
Write-Output "Built only. After arranging CPU contention: python -B `"$(Join-Path $target 'run_stable.py')`""
