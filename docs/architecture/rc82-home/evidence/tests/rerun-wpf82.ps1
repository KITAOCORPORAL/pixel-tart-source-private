param([Parameter(Mandatory)][string]$SourceCommit,[Parameter(Mandatory)][string]$Root,[Parameter(Mandatory)][string]$BuildRoot,[Parameter(Mandatory)][string]$PsutilDirectory,[string]$RawA330,[string]$RawA550,[string]$Filter='')
$ErrorActionPreference='Stop'
$repo=(git rev-parse --show-toplevel).Trim()
if((git rev-parse HEAD).Trim() -ne $SourceCommit){throw 'Frozen source differs'}
$Root=[IO.Path]::GetFullPath($Root);$BuildRoot=(Resolve-Path -LiteralPath $BuildRoot).Path
if(Test-Path -LiteralPath $Root){throw 'Fresh independent rerun root required'}
$receipt=Get-Content (Join-Path $BuildRoot 'candidate.json') -Raw|ConvertFrom-Json
if($receipt.sourceCommit -ne $SourceCommit){throw 'Original build source differs'}
foreach($image in $receipt.binaryImages){if((Get-FileHash (Join-Path $BuildRoot $image.path)).Hash.ToLowerInvariant() -ne $image.sha256){throw 'Original build changed'}}
$env:PYTHONPATH=$PsutilDirectory
$build=Join-Path $BuildRoot 'build'
# Reuse the exact original environment groups and guarded Run-Test, without executing
# the runner top level, filtering tests or reconstructing a lighter test configuration.
$tokens=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'run-release82.ps1'),[ref]$tokens,[ref]$errors)
if($errors.Count){throw 'Runner parse failed'}
foreach($name in @('Test-ProductChanges','Set-Isolation','Set-Outputs','Set-Rc82Inputs','Run-Test')){
 $function=$ast.Find({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq $name},$true)
 if(!$function){throw 'Original runner function missing'}
 $text=$function.Extent.Text
 if($name -eq 'Run-Test'){
  $text=$text.Replace("'--blame-hang',", "'--logger','console;verbosity=detailed','--blame-hang',")
  $text=$text.Replace("-B (Join-Path `$PSScriptRoot 'guard82.py') --receipt", "-B (Join-Path `$PSScriptRoot 'observe82.py') --trace (Join-Path `$directory 'process-samples.jsonl') -- `$python -B (Join-Path `$PSScriptRoot 'guard82.py') --receipt")
 }
 . ([scriptblock]::Create($text))
}
$assignment=$ast.Find({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left.Extent.Text -eq '$roots'},$true)
if(!$assignment){throw 'Original environment groups missing'}
. ([scriptblock]::Create($assignment.Extent.Text))
if(Test-ProductChanges){throw 'Tracked product or tests changed'}
$directory=Join-Path $Root 'full/RAWSelectionAssistant.WpfTests'
Set-Isolation $directory;Set-Outputs (Join-Path $directory 'outputs')
$receipt.binaryImages|ForEach-Object {$_.path=[IO.Path]::GetRelativePath($Root,(Join-Path $BuildRoot $_.path))}
$receipt|Add-Member -NotePropertyName rerunScope -NotePropertyValue 'Independent complete WPF process; original full suite retained' -Force
$receipt|ConvertTo-Json -Depth 6|Set-Content (Join-Path $Root 'candidate.json') -Encoding utf8NoBOM
Run-Test 'RAWSelectionAssistant.WpfTests' $directory $Filter
