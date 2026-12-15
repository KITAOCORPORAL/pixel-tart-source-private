param([Parameter(Mandatory)][string]$SourceRun,[Parameter(Mandatory)][string]$Selection,[Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
$Destination=[IO.Path]::GetFullPath($Destination)
if(Test-Path -LiteralPath $Destination){throw 'New run directory required'}
$source=Get-Content -LiteralPath (Join-Path $SourceRun 'handoff.json') -Raw|ConvertFrom-Json
$picks=Get-Content -LiteralPath $Selection -Raw|ConvertFrom-Json
if($source.ProjectId -ne $picks.projectId -or $picks.selectionVersion -ne 1 -or $picks.selected.Count -ne 20){throw 'Project or confirmation changed'}
$photos=foreach($pick in $picks.selected){
 $match=@($source.arrivals|Where-Object {$_.Source -eq $pick.sourcePath -and $_.Hash -eq $pick.sourceHash})
 if($match.Count -ne 1 -or $match[0].Asset -eq [guid]::Empty -or (Get-FileHash -LiteralPath $pick.sourcePath -Algorithm SHA256).Hash -ne $pick.sourceHash){throw 'Ambiguous, missing or replaced source'}
 [ordered]@{id=$match[0].Asset;sha=$pick.sourceHash;source=$pick.sourcePath}
}
$lib=Join-Path $SourceRun 'PSYLOS1.ptlibrary'
if((Get-ChildItem -LiteralPath $lib -Force -Recurse -Attributes ReparsePoint) -or (Get-Item -LiteralPath $lib).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)){throw 'Only isolated reference libraries'}
New-Item -ItemType Directory -Path $Destination |Out-Null
Copy-Item -LiteralPath $lib -Destination (Join-Path $Destination 'PSYLOS1.ptlibrary') -Recurse
New-Item -ItemType Directory -Path "$Destination/runtime/Data"|Out-Null
Copy-Item -LiteralPath "$SourceRun/runtime/Data/pixel-tart.db" -Destination "$Destination/runtime/Data/pixel-tart.db"
[ordered]@{project=$source.ProjectId;library=$source.LibraryId;photos=$photos} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath "$Destination/input.private.json" -Encoding utf8
