# Read the isolated fifth replay on its original Windows account. No writes or path output.
# The production store is tied to that account. Do not copy the sealed receipt to another host.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Replay, [Parameter(Mandatory)][string]$Release)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
function Require-Match([bool]$Pass, [string]$Reason) {if (!$Pass) {throw $Reason}}
function Get-CheckedFile([string]$Path) {
    $full=[IO.Path]::GetFullPath($Path)
    Require-Match ($full.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -and [IO.File]::Exists($full)) 'Input outside this replay or missing'
    for ($p=$full; $p.Length -ge $root.Length; $p=[IO.Path]::GetDirectoryName($p)) {
        Require-Match (!([IO.File]::GetAttributes($p) -band [IO.FileAttributes]::ReparsePoint)) 'Unexpected file or directory link'
    }
    return $full
}
function Read-Receipt([string]$Path) {Get-Content -LiteralPath (Get-CheckedFile $Path) -Raw | ConvertFrom-Json}
function Get-RecordHash([string]$Path) {(Get-FileHash -LiteralPath (Get-CheckedFile $Path) -Algorithm SHA256).Hash.ToLowerInvariant()}
$root=[IO.Path]::GetFullPath($Replay).TrimEnd([IO.Path]::DirectorySeparatorChar)
$prefix=$root+[IO.Path]::DirectorySeparatorChar
$studio=Join-Path $root 'studio'
$runtime=Join-Path $studio 'runtime/Data'
$run=Read-Receipt "$root/summary.json"
$project=$run.capture.projectId
$library=$run.capture.libraryId
$manifest=Get-Content -LiteralPath "$PSScriptRoot/../release/package05.json" -Raw|ConvertFrom-Json
Require-Match ($run.sourceCommit -ceq $manifest.sourceCommit -and $run.sourceCommit -ceq '6b5c42c532e333beef0a3a280a065aa8d8a6ef47') 'Wrong release'
$assembly=[IO.Path]::GetFullPath("$Release/unpacked/GuangJing-x64/RAWSelectionAssistant.Core.dll")
$hash=(Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash.ToLowerInvariant()
Require-Match ($hash -eq $manifest.binarySha256.'RAWSelectionAssistant.Core.dll') 'Unexpected published assembly'
$loaded=[Reflection.Assembly]::LoadFrom($assembly)
Require-Match ($loaded.Location -eq $assembly) 'Wrong loaded assembly'
$handoff=Read-Receipt "$root/capture/handoff.json"
$selection=Read-Receipt "$root/customer/selected-handoff.private.json"
$active=Read-Receipt "$studio/input.private.json"
Require-Match ($handoff.ProjectId -eq $project -and $handoff.LibraryId -eq $library -and $active.project -eq $project -and $active.library -eq $library -and $selection.projectId -eq $project -and $selection.albumId -eq $run.client.albumId -and $selection.selectionVersion -eq 1) 'Project, library or confirmation changed'
Require-Match ($selection.selected.Count -eq 20 -and $active.photos.Count -eq 20 -and $handoff.arrivals.Count -eq 104) 'Unexpected replay size'
$matches=@{}
$pickIds=[Collections.Generic.HashSet[guid]]::new()
foreach($pick in $selection.selected) {
    $photo=@($active.photos|Where-Object {$_.source -eq $pick.sourcePath -and $_.sha -eq $pick.sourceHash})
    $arrivals=@($handoff.arrivals|Where-Object {$_.Source -eq $pick.sourcePath -and $_.Hash -eq $pick.sourceHash})
    Require-Match ($photo.Count -eq 1 -and $arrivals.Count -eq 1 -and $arrivals[0].Asset -eq $photo[0].id -and $arrivals[0].Look -in $run.capture.lookIds -and $arrivals[0].Shot -in $run.capture.shotIds) 'Ambiguous arrival or selection'
    Require-Match ($pickIds.Add([guid]$pick.selectionAssetId) -and [guid]$pick.selectionAssetId -ne [guid]::Empty -and [guid]$photo[0].id -ne [guid]::Empty -and (Get-RecordHash $pick.sourcePath) -eq $pick.sourceHash) 'Selection or original identity changed'
    $matches.Add($photo[0].id,$pick.sourceHash)
}
$exportIds=[Collections.Generic.HashSet[guid]]::new()
$exports=@{}
$versions=@{}
foreach($ext in @('.jpg','.tif')) {
    $folder=if ($ext -eq '.jpg') {'jpeg'} else {'tiff'}
    $outputs=@(Get-ChildItem -LiteralPath "$studio/$folder" -File -Filter "*$ext")
    Require-Match ($outputs.Count -eq 20) 'Expected twenty exports per format'
    $seen=[Collections.Generic.HashSet[guid]]::new()
    foreach($image in $outputs) {
        $export=Read-Receipt ($image.FullName+'.kitao-export.json')
        Require-Match ($export.ExportProjectId -eq $project -and $export.LibraryId -eq $library -and $matches.ContainsKey($export.AssetId) -and $matches[$export.AssetId] -eq $export.SourceHash) 'Missing source identity'
        Require-Match ($export.CompletionState -eq 'Completed' -and [guid]$export.EditVersionId -ne [guid]::Empty -and $export.RecipeSnapshot.Format -eq $ext -and $export.OutputPath -eq $image.FullName -and (Get-RecordHash $image.FullName) -eq $export.OutputHash) 'Export, version or recipe mismatch'
        Require-Match ($seen.Add([guid]$export.AssetId) -and $exportIds.Add([guid]$export.ExportId) -and [guid]$export.ExportId -ne [guid]::Empty) 'Duplicate asset or export'
        if($ext -eq '.jpg') {
            $exports.Add($image.FullName,$export)
            $versions.Add($export.AssetId,$export.EditVersionId)
        } else {Require-Match ($versions[$export.AssetId] -eq $export.EditVersionId) 'Different edit versions for JPEG and TIFF'}
    }
}
$receipts=@(Get-ChildItem -LiteralPath "$studio/delivery" -Filter 'delivery.json' -Recurse -File)
Require-Match ($receipts.Count -eq 1) 'Expected one delivery'
$delivery=Read-Receipt $receipts[0].FullName
$history="$runtime/DeliveryBatches/$(([guid]$delivery.Id).ToString('N')).json"
$historyHash=Get-RecordHash $history
Require-Match ($historyHash -eq (Get-RecordHash $receipts[0].FullName) -and $delivery.ProjectId -eq $project -and $delivery.Count -eq 20 -and $delivery.MailStatus -eq 'DraftOnly') 'History and delivery differ'
$task=[guid]$delivery.CompressionTaskId
$storeDir=Join-Path $runtime 'BatchCompressionOutputs'
$protectedReceipt=Get-CheckedFile "$storeDir/$($task.ToString('N')).bin"
$sealedHash=Get-RecordHash $protectedReceipt
$store=[RAWSelectionAssistant.Core.Services.BatchCompression.BatchCompressionOutputStore]::new($storeDir)
$batch=$store.LoadAsync($task,[Threading.CancellationToken]::None).GetAwaiter().GetResult()
Require-Match ($null -ne $batch -and $batch.TaskId -eq $task -and $batch.ProjectId -eq $project -and $batch.Files.Count -eq 20) 'Protected compression receipt mismatch'
$zip=Get-CheckedFile $delivery.ZipPath
Require-Match ((Get-RecordHash $zip) -eq $run.studio.ZipSha256 -and $delivery.ZipSha256 -eq $run.studio.ZipSha256) 'ZIP mismatch'
$compressed=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$archive=[IO.Compression.ZipFile]::OpenRead($zip)
try {
    Require-Match ($archive.Entries.Count -eq 20) 'Wrong archive size'
    $index=0
    foreach ($item in ($batch.Files|Sort-Object Sequence)) {
        $path=Get-CheckedFile $item.OutputPath
        Require-Match ($item.Sequence -eq $index -and $exports.ContainsKey($item.SourcePath) -and $compressed.Add($path) -and [IO.Path]::GetDirectoryName($path) -eq (Join-Path $studio 'compressed')) 'Invalid source or output sequence'
        $exports.Remove($item.SourcePath)
        $entry=$archive.Entries[$index]
        Require-Match ($entry.FullName -ceq ('{0:0000}.jpg' -f ($index+1)) -and $entry.Length -eq $item.Bytes -and (Get-RecordHash $path) -eq $item.Sha256) 'Wrong ZIP member or compressed file'
        $stream=$entry.Open()
        try {Require-Match ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) -eq $item.Sha256) 'ZIP order or member digest mismatch'} finally {$stream.Dispose()}
        $index++
    }
} finally {$archive.Dispose()}
Require-Match ($exports.Count -eq 0 -and $historyHash -eq (Get-RecordHash $history) -and $sealedHash -eq (Get-RecordHash $protectedReceipt)) 'Unmatched source or modified receipt'
[ordered]@{
    status='PASS';sourceCommit=$run.sourceCommit;packagedCoreSha256=$hash;project=$project;selectionVersion=$selection.selectionVersion
    uniqueSelections=$pickIds.Count;originalsChecked=$matches.Count;matchingEditVersions=$versions.Count;distinctExports=$exportIds.Count
    compressedFiles=$compressed.Count;orderedZipEntries=$index;zipSha256=$delivery.ZipSha256;historyBytesEqual=$true;localReceiptsUnchanged=$true
    scope='Isolated replay only. Current-user production output receipt joins by full path to a verified export. Original export byte hashes checked now, not persisted as compression input hashes. No frozen customer render or moved-path claim.'
} | ConvertTo-Json
