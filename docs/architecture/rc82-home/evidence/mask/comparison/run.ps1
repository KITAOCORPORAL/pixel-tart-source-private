param([Parameter(Mandatory)][string]$Previous,[Parameter(Mandatory)][string]$Candidate,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
$Output=[IO.Path]::GetFullPath($Output)
if(Test-Path -LiteralPath $Output){throw 'Use a fresh output directory'}
$guard=Join-Path $PSScriptRoot '../../tests/guard82.py'
$rows=foreach($folder in @($Previous,$Candidate)) {
    $folder=(Resolve-Path -LiteralPath $folder).Path
    $manifest=Get-Content "$folder/package.json" -Raw|ConvertFrom-Json
    $verified=Get-Content "$folder/verified.json" -Raw|ConvertFrom-Json
    if($verified.sourceCommit -ne $manifest.sourceCommit -or $verified.archiveSha256 -ne $manifest.sha256 -or $verified.extraOrMissingFiles -ne 0){throw 'Unverified release'}
    $tag=$manifest.sourceCommit.Substring(0,8)
    $root=Join-Path $Output $tag
    New-Item -ItemType Directory "$root/temp"|Out-Null
    $product=Join-Path $folder 'unpacked/GuangJing-x64'
    $core=$manifest.binarySha256.'RAWSelectionAssistant.Core.dll'
    $oldTemp=$env:TEMP; $oldTmp=$env:TMP
    try {
        $env:TEMP=$env:TMP="$root/temp"
        & dotnet build "$PSScriptRoot/Compare.csproj" -c Release "-p:ProductDir=$product" --artifacts-path "$root/build" -o "$root/bin" -p:NuGetAudit=false --nologo *> "$root/build.log"
        if($LASTEXITCODE){throw 'Mask comparison build'}
        if((Get-FileHash "$root/bin/RAWSelectionAssistant.Core.dll").Hash -ne $core){throw 'Wrong test binary'}
        & python.exe -B $guard --receipt "$root/guard.json" -- "$root/bin/Compare.exe" "$root/result.json" *> "$root/console.log"
        if($LASTEXITCODE){throw "Mask comparison failed $tag"}
        $measurement=Get-Content "$root/result.json" -Raw|ConvertFrom-Json
        if($measurement.coreSha256 -ne $core -or $measurement.rows.Count -ne 10 -or $measurement.times.Count -ne 9){throw 'Unbound or incomplete data'}
        [ordered]@{sourceCommit=$manifest.sourceCommit; sha256=$manifest.sha256; measurement=$measurement; guard=(Get-Content "$root/guard.json" -Raw|ConvertFrom-Json)}
    } finally { $env:TEMP=$oldTemp; $env:TMP=$oldTmp }
}
if($rows[0].sourceCommit -eq $rows[1].sourceCommit){throw 'Same release'}
foreach($i in 0..9){
    $a=$rows[0].measurement.rows[$i]; $b=$rows[1].measurement.rows[$i]
    if(!$a.alphaSha -or !$a.sampleSha -or $a.name -ne $b.name -or $a.alphaSha -ne $b.alphaSha -or $a.sampleSha -ne $b.sampleSha){throw "Different V1 coverage $i"}
}
[ordered]@{packages=$rows; matched=10; driverSha=(Get-FileHash "$PSScriptRoot/Program.cs").Hash} | ConvertTo-Json -Depth 9 | Set-Content "$Output/comparison.json" -Encoding utf8NoBOM
$rows | ForEach-Object {$_.sourceCommit; $_.measurement.medianMs; $_.measurement.queue}
