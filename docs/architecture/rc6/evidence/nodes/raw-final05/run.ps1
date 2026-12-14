param([Parameter(Mandatory)][string]$ProductDir,[Parameter(Mandatory)][string]$Raw,[Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Root){throw 'Fresh isolated output required'}
New-Item -ItemType Directory -Path $Root|Out-Null
$env:TEMP=$env:TMP=(New-Item -ItemType Directory -Path "$Root/temp").FullName
$binding=Get-Content "$PSScriptRoot/binding.json" -Raw|ConvertFrom-Json
foreach($component in $binding.loadedPublishedComponents.psobject.Properties){if((Get-FileHash -LiteralPath (Join-Path $ProductDir $component.Name)).Hash.ToLowerInvariant() -ne $component.Value){throw 'Published component mismatch'}}
dotnet build "$PSScriptRoot/Probe.csproj" -c Release "-p:ProductDir=$ProductDir" --artifacts-path "$Root/build" -o "$Root/bin" -p:NuGetAudit=false --nologo *> "$Root/build.log"
if($LASTEXITCODE){throw 'Probe failed to build'}
& "$Root/bin/Probe.exe" $Raw "$Root/result" *> "$Root/run.log"
if($LASTEXITCODE){throw 'Probe failed or 2GiB guard stopped it; preserve the output'}
