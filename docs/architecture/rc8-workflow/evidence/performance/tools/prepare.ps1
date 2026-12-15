param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
if(Test-Path -LiteralPath $Root){throw 'Use a fresh external tool directory'}
New-Item -ItemType Directory -Path $Root|Out-Null
$old=[IO.File]::ReadAllText("$repo/docs/validation/company-confirmed-edit-20261208/replay/WindowDriver.cs")
$start=$old.IndexOf('    static void Folder(string path)');$end=$old.IndexOf('    static void Guard(',$start)
if($start -lt 0 -or $end -lt 0){throw 'Folder driver boundary changed'}
$method=[IO.File]::ReadAllText("$PSScriptRoot/FolderMethod.cs.txt")
[IO.File]::WriteAllText("$Root/WindowDriver.RC8.cs",$old.Substring(0,$start)+$method+$old.Substring($end))
Copy-Item -LiteralPath "$PSScriptRoot/Stress.RC8.csproj","$PSScriptRoot/run-final.ps1","$PSScriptRoot/run-final-two-rounds.ps1","$PSScriptRoot/run-preview.RC8.ps1","$PSScriptRoot/summarize-round.RC8.py" -Destination $Root
$project=[IO.File]::ReadAllText("$Root/Stress.RC8.csproj").Replace('$(RepoRoot)',$repo).Replace('$(PreparedFolderDriver)',"$Root/WindowDriver.RC8.cs")
[IO.File]::WriteAllText("$Root/Stress.RC8.csproj",$project)
& "$repo/docs/architecture/rc7-company/evidence/interaction/build-replay.ps1" -Root "$Root/native"
if($LASTEXITCODE){throw 'Native driver compilation failed'}
