param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$AuthorizedRawRoot,[Parameter(Mandatory)][string]$RawA,[Parameter(Mandatory)][string]$RawB,[Parameter(Mandatory)][string]$ExportRoot,[Parameter(Mandatory)][string]$OrientationRoot)
$ErrorActionPreference='Stop'
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Fresh fixture root required'}
New-Item -ItemType Directory -Path $Root,(Join-Path $Root 'seeds')|Out-Null
$candidates=@((Get-Item -LiteralPath $RawA),(Get-Item -LiteralPath $RawB))
$candidates+=@('A_1.jpg','B_1.jpg','A_1.tif','B_1.tif'|ForEach-Object {Get-Item -LiteralPath (Join-Path $ExportRoot $_)})
$candidates+=@(1..8|ForEach-Object {Get-Item -LiteralPath (Join-Path $OrientationRoot "orientation-$_.jpg")})
$candidates+=@(Get-ChildItem -LiteralPath (Join-Path $AuthorizedRawRoot 'sony') -Recurse -File|Where-Object Extension -In '.ARW','.SR2','.SRF')
$extensions='.ARW','.CR2','.CR3','.CRW','.DNG','.RAF','.NEF','.NRW','.ORF','.PEF','.RW2','.RAW','.SRW','.X3F','.3FR','.MEF','.MOS','.TIF','.TIFF'
$other=@(Get-ChildItem -LiteralPath $AuthorizedRawRoot -Recurse -File|Where-Object {$_.Extension -in $extensions}|Group-Object {$_.DirectoryName.Substring($AuthorizedRawRoot.Length).TrimStart([char[]]'\/').Split([char[]]'\/')[0]} )
for($i=0;$i -lt 100;$i++){foreach($group in $other){$items=@($group.Group|Sort-Object Length);if($i -lt $items.Count){$candidates+=$items[$i]}}}
$seen=@{};$seeds=@();$private=@();$count=0
foreach($file in $candidates){$hash=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash;if($seen.ContainsKey($hash)){continue};$seen[$hash]=$true;$count++;$name=('seed-{0:D3}{1}' -f $count,$file.Extension.ToLowerInvariant());$copy=Join-Path $Root "seeds/$name";Copy-Item -LiteralPath $file.FullName -Destination $copy;if((Get-FileHash -LiteralPath $copy -Algorithm SHA256).Hash -ne $hash){throw 'Copy hash mismatch'};$seeds += [pscustomobject]@{id=$count;file=$name;extension=$file.Extension.ToLowerInvariant();bytes=$file.Length;sha256=$hash.ToLowerInvariant();syntheticOrientation=($file.DirectoryName -eq $OrientationRoot)};$private += [pscustomobject]@{id=$count;source=$file.FullName;copy=$copy;sha256=$hash};if($count -eq 100){break}}
if($seeds.Count -ne 100){throw '100 unique byte streams required'}
$cases=@();foreach($n in 100,500,1000,5000){$dir=Join-Path $Root "$n/photos";New-Item -ItemType Directory -Force $dir|Out-Null;$logical=0L;for($i=0;$i -lt $n;$i++){$seed=$seeds[$i%100];$parent=Join-Path $dir ('shot-{0:D5}' -f $i);New-Item -ItemType Directory $parent|Out-Null;$dest=Join-Path $parent ("FRAME"+$seed.extension);$target=Join-Path $Root ("seeds/"+$seed.file);New-Item -ItemType HardLink -Path $dest -Target $target|Out-Null;$logical+=$seed.bytes};$cases += [pscustomobject]@{size=$n;distinctByteContents=100;repeatedEntries=$n-100;logicalBytes=$logical;hardLinkedEntries=$n;seedCopiesSharedAcrossCases=$true}}
[pscustomobject]@{date='2026-12-14';physicalSeedBytes=($seeds|Measure-Object bytes -Sum).Sum;seeds=$seeds;cases=$cases;scope='Read-only originals copied to fresh owned seed files; only isolated copies hard-linked. Different byte contents are not necessarily different scenes; eight synthetic orientation fixtures included.'}|ConvertTo-Json -Depth 6|Set-Content (Join-Path $Root 'fixture.json')
$private|ConvertTo-Json -Depth 4|Set-Content (Join-Path $Root 'sources.private.json')
Write-Output "FIXTURE_READY seeds=$($seeds.Count)"
