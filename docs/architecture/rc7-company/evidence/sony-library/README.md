# Replaying the RC6 missing-size corpus

Use authorized source files in a private local directory. Run prepare.py with the committed RC6 release07 JSON, the directory of original seeds and a fresh output directory on a volume that supports hard links. The script verifies all 50 hashes, copies the seeds and creates 50 names per private copy. Pass the resulting photos folder to the probe.

Build DimensionStudy.csproj once per version using .NET 10, Release and an absolute ProductDir pointing at the complete extracted Windows application directory. Choose distinct --artifacts-path and -o paths. The executable copies the managed assemblies and native dependencies from that same directory. Put its output directory first in the current process PATH before launching with dotnet. For each run, save the resulting coreSha256 and compare it with the package manifest.

Use the RC6 probe with arguments `import NEW_DB PHOTOS NEW_JSON`. Back up its SQLite state with the SQLite backup API after that process exits. Pass the backup to the later probe with `backfill PRIVATE_DB_COPY PHOTOS NEW_JSON`. The incoming database must have 2,500 rows and both dimensions must be missing on all of them. The program writes the actual persisted counts, the per-extension distribution, runtime and the two memory peaks. Isolation and a 2 GiB limit for each memory counter apply to both runs.
