param([Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$ProductDir,[Parameter(Mandatory)][string]$SyntheticJpeg)
$ErrorActionPreference='Stop';$runRoot=[IO.Path]::GetFullPath($Root);$tools=$runRoot+'-tools';if((Test-Path -LiteralPath $runRoot)-or(Test-Path -LiteralPath $tools)){throw 'Only a fresh service root/tools root is allowed'}
$product=(Resolve-Path -LiteralPath $ProductDir).Path;$source=(Resolve-Path -LiteralPath $SyntheticJpeg).Path
if(-not(Test-Path -LiteralPath (Join-Path $product 'e_sqlite3.dll'))){throw 'Use the actual published flattened dependency directory'}
New-Item -ItemType Directory -Path $tools,"$tools/temp"|Out-Null;$env:TEMP=$env:TMP="$tools/temp";$env:DOTNET_CLI_HOME="$tools/dotnet-home"
dotnet build "$PSScriptRoot/CopyServiceProbe.csproj" -c Release "-p:ProductDir=$product" --artifacts-path "$tools/build" -o "$tools/bin" -p:NuGetAudit=false -v quiet *> "$tools/build.log"
if($LASTEXITCODE){throw 'Copy-service probe build failed; retain log'}
& "$tools/bin/CopyServiceProbe.exe" $runRoot $source
if($LASTEXITCODE){throw 'Real cancellation/retry contract failed; retain original RESULT.json'}
