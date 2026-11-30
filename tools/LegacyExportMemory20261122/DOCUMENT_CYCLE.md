# Controlled RGB48 document-close regression

This diagnostic loads the actual product assemblies and two WPF views. Its only decoder reads an explicitly supplied packed RGB48 payload; it never opens a camera RAW file. The offscreen window is not activated. This does not replace ordinary EXE acceptance. A passing capacity result requires six full exports in three consecutive open/export/close/reopen/export pairs in one PID, zero pixel differences, matching ICC, no `STOP.json`, and normal exit. Keep the local manifest, input, ICC, exports, and any original paths out of Git.

Start from a verified ordinary Release build under `$app`, the workspace SDK under `$sdk`, and a **new** local directory `$work`. Use the source revision for those App/Core binaries. Generated evidence is private; only copy sanitized scalars and hashes to a shared receipt. Resolve `$task`, `$oracle`, `$oracleSha`, `$iccSha`, `$iccBytes`, `$width`, `$height` from the same authorized fixture and an independent full-Core `points` oracle. Never substitute a successful new export as the oracle. The input profile must have its own hash. For the historical company run with a missing input ICC checksum, use the previously verified `Rgb48HolderBoundary20261123` preflight and its copy of the ICC from that observation. Do not rewrite the historical launch or task.

The private task JSON contains `payload`, `pixelSha256`, `width`, `height`, `orientation` (1), `icc`, `observationIccSha256`, and `expectedPreviewSha256` (the independent Core oracle's `outputRgb24Sha256`). The renderer evaluates the original two-node PV2 `points` recipe. Keep the render enabled at 100% on every open. The controlled decoder implements the ownership capability only for a newly allocated packed array whose dimensions and hash were rechecked. This rig validates that the managed product path actually calls that capability; the old replay's `DecodeAsync` and the production fallback for other decoders remain distinct.

From the repository root (PowerShell):

```powershell
$tools = Resolve-Path tools/LegacyExportMemory20261122
$env:DOTNET_ROOT = Split-Path $sdk
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$env:Path = "$($env:DOTNET_ROOT);$env:Path"
& $sdk build "$tools/Host.csproj" -c Release -p:Platform=x64 -p:UseSharedCompilation=false -nodeReuse:false "-p:ProductAppDirectory=$app" -o "$work/host"
if ($LASTEXITCODE) { throw 'Host build failed' }
python "$tools/prepare_stage.py" --product-app $app --host-build "$work/host" --resources src/RAWSelectionAssistant/App.xaml --output "$work/stage"
if ($LASTEXITCODE) { throw 'Stage failed' }
python "$tools/guard.py" "$work/stage" $task "$work/run" processed-document-three-pairs points
$capacityExit = $LASTEXITCODE
python "$tools/compare_document_rows.py" --run "$work/run" --oracle $oracle --oracle-sha256 $oracleSha --icc-sha256 $iccSha --icc-bytes $iccBytes --width $width --height $height --output "$work/row-comparison.json"
if ($capacityExit -or $LASTEXITCODE) { throw 'Partial or failed: preserve the observed phase, samples and any completed outputs' }
```

The guard samples Private Bytes and OS lifetime peak working set every 50 ms, stops at the first breach of either 2 GiB threshold, and caps the run at 600 s. It never forces GC. The WPF command must clear the target, input, result, and session path before the next decode; the runner awaits actual work and thumbnail completions. The recipe's full original and processed views remain enabled. Every completed output is compared by row against the independent oracle even after a stop. A partial result cannot admit three pairs, and the OS peak is a lifetime counter, not an instantaneous per-round value.
