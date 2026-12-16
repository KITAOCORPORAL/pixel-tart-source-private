param([Parameter(Mandatory)][string]$Release,[Parameter(Mandatory)][string]$Output)
$ErrorActionPreference='Stop'
if(Test-Path -LiteralPath $Output){throw 'Fresh capture directory required'}
$Release=(Resolve-Path -LiteralPath $Release).Path
$p=Get-Content (Join-Path $Release 'package.json') -Raw|ConvertFrom-Json
$product=Join-Path $Release 'unpacked/GuangJing-x64'
foreach($part in $p.binarySha256.PSObject.Properties){if((Get-FileHash (Join-Path $product $part.Name)).Hash.ToLowerInvariant() -ne $part.Value){throw 'Binary mismatch'}}
New-Item -ItemType Directory $Output|Out-Null
$tools=(Resolve-Path (Join-Path $PSScriptRoot '../../../20261213/evidence/workbench')).Path
& dotnet build (Join-Path $PSScriptRoot 'capture/Capture.csproj') -c Release --artifacts-path (Join-Path $Output 'host-build') -o (Join-Path $Output 'bin') -p:NuGetAudit=false --nologo *> (Join-Path $Output 'host.log')
if($LASTEXITCODE){throw 'Capture host build failed'}
& dotnet build (Join-Path $tools 'observer/WindowCapture.csproj') -c Release --artifacts-path (Join-Path $Output 'observer-build') -o (Join-Path $Output 'observer') -p:NuGetAudit=false --nologo *> (Join-Path $Output 'observer.log')
if($LASTEXITCODE){throw 'Read-only capture observer build failed'}
$py=@(Get-Command python.exe -CommandType Application)[0].Source
& $py -B (Join-Path $tools 'desktop.py') -- (Join-Path $Output 'bin/Capture.exe') (Join-Path $Output 'run') (Join-Path $product 'KitaoPhotoSelector.exe') (Join-Path $Output 'observer/WindowCapture.dll') *> (Join-Path $Output 'launcher.log')
if($LASTEXITCODE){throw 'Isolated capture or normal exit failed'}
$receipt=Get-Content (Join-Path $Output 'run/result.json') -Raw|ConvertFrom-Json
if($receipt.source -ne ('2.3.0+'+$p.sourceCommit) -or $receipt.exitCode -ne 0){throw 'Capture identity mismatch'}
$receipt|Add-Member -NotePropertyName captureSha256 -NotePropertyValue ((Get-FileHash (Join-Path $Output 'run/workbench.png')).Hash.ToLowerInvariant())
$receipt|Add-Member -NotePropertyName visuallyReviewed -NotePropertyValue $false
$receipt|ConvertTo-Json -Depth 5|Set-Content (Join-Path $Output 'capture.json') -Encoding utf8NoBOM
