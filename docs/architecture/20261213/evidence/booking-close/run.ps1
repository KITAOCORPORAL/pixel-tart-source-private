param([Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$Tests,[Parameter(Mandatory)][string]$Case)
$ErrorActionPreference='Stop';$Case=[IO.Path]::GetFullPath($Case);$tools=$Case+'-tools'
if((Test-Path -LiteralPath $Case) -or (Test-Path -LiteralPath $tools)){throw 'Use new isolated case and tools roots'}
dotnet build "$PSScriptRoot/BookingClose.csproj" -c Release "-p:ProductDir=$Product" --artifacts-path "$tools/artifacts" -o "$tools/bin" -p:NuGetAudit=false --nologo -v minimal
if($LASTEXITCODE){throw 'Isolated tool build failed'}
python -B "$PSScriptRoot/../workbench/desktop.py" -- "$tools/bin/BookingClose.exe" $Product $Tests $Case
if($LASTEXITCODE){throw 'Supplement failed; retain case ERROR.json'}
