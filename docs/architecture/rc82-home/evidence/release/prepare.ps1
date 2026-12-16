param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$Root=[IO.Path]::GetFullPath($Root)
if(Test-Path -LiteralPath $Root){throw 'Fresh preparation directory required'}
$drive=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($Root))
if($drive.AvailableFreeSpace -lt 3GB){throw 'Need at least 3GiB on the output drive'}
New-Item -ItemType Directory -Path $Root | Out-Null
foreach($name in @('package82.py','verify-archive.py','verify-entry.py')){
 & python.exe -B -c 'import ast,pathlib,sys; ast.parse(pathlib.Path(sys.argv[1]).read_text(encoding="utf-8-sig"))' (Join-Path $PSScriptRoot $name)
 if($LASTEXITCODE){throw 'Python syntax failed'}
}
$errors=@();$tokens=$null
foreach($name in @('publish.ps1','install-workbench.ps1')){
 [void][Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot $name),[ref]$tokens,[ref]$errors)
 if($errors.Count){throw 'PowerShell syntax failed'}
}
& dotnet build (Join-Path $PSScriptRoot 'EntrySmoke8.csproj') -c Release --artifacts-path (Join-Path $Root 'build') -o (Join-Path $Root 'bin') -p:NuGetAudit=false --nologo *> (Join-Path $Root 'build.log')
if($LASTEXITCODE){throw 'Native smoke tool failed to build'}
[ordered]@{status='PASS';publishSyntax=$true;packageSyntax=$true;smokeToolCompiled=$true;freeBytes=$drive.AvailableFreeSpace;shortcutName='光镜 RC8.2 家庭工作流版.lnk';runtime='GuangJingRC82HomeWorkbench';productPublished=$false;sourceBound=$false}|ConvertTo-Json|Set-Content (Join-Path $Root 'preparation.json') -Encoding utf8NoBOM
