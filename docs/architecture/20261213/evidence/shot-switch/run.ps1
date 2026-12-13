param([Parameter(Mandatory)][string]$Product,[Parameter(Mandatory)][string]$Case,
 [string]$Commit='2f2d506b2a826087a6f5076669fa7aeb203a5108',
 [ValidateSet('reproduced','fixed')][string]$Expected='reproduced')
$ErrorActionPreference='Stop'
$Product=[IO.Path]::GetFullPath($Product);$Case=[IO.Path]::GetFullPath($Case)
$tools=$Case+'-tools'
if((Test-Path -LiteralPath $Case) -or (Test-Path -LiteralPath $tools)){throw 'Use new case and tools directories'}
$productDll=Join-Path $Product 'KitaoPhotoSelector.dll';$coreDll=Join-Path $Product 'RAWSelectionAssistant.Core.dll'
if($Commit -eq '2f2d506b2a826087a6f5076669fa7aeb203a5108' -and ((Get-FileHash -LiteralPath $productDll).Hash -ne 'E4EBC60BF80344776D6A6923417F95753BF5266A5E82A088DF0D4720B2F6EC51' -or
   (Get-FileHash -LiteralPath $coreDll).Hash -ne '0E92388F440778505F779EC28326DD8568AE13B7C4DAC7B36502BE08B0DDF9AD')){
 throw 'Published RC3 DLL hashes differ'
}
dotnet build (Join-Path $PSScriptRoot 'ShotSwitch.csproj') -c Release --artifacts-path (Join-Path $tools 'artifacts') -o (Join-Path $tools 'bin') "-p:ProductDir=$Product" -p:NuGetAudit=false --nologo -v minimal
if($LASTEXITCODE){throw 'Isolated evidence tool build failed'}
& (Join-Path $tools 'bin/ShotSwitch.exe') $Product $Case $Commit $Expected
if($LASTEXITCODE){throw 'Reproducer did not meet its recorded expectations; inspect isolated ERROR.json'}
