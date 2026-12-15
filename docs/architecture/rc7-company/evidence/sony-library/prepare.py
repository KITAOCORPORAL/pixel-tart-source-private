"""Rebuild only RC6's 2,500 missing-size entries from already authorized local samples."""
import argparse
import hashlib
import json
import os
import shutil
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument("rc6_result", type=Path)
parser.add_argument("seed_directory", type=Path)
parser.add_argument("new_output", type=Path)
args = parser.parse_args()
reference = json.loads(args.rc6_result.read_text(encoding="utf-8-sig"))
missing = {row["sha256"]: row for row in reference["seeds"] if not row["PixelWidth"]}
if len(missing) != 50:
    raise ValueError("Expected the RC6 release07 corpus with 50 unique missing-size seeds")
paths = {}
for source in args.seed_directory.iterdir():
    if not source.is_file():
        continue
    with source.open("rb") as handle:
        digest = hashlib.file_digest(handle, "sha256").hexdigest()
    if digest in missing:
        paths[digest] = source
if paths.keys() != missing.keys():
    raise ValueError(f"Matched {len(paths)} of 50 original RC6 byte contents")
args.new_output.mkdir()
seeds = args.new_output / "private-seeds"
photos = args.new_output / "photos"
seeds.mkdir()
photos.mkdir()
for digest, row in missing.items():
    target = seeds / (str(row["id"]) + row["extension"])
    shutil.copyfile(paths[digest], target)
    with target.open("rb") as handle:
        if hashlib.file_digest(handle, "sha256").hexdigest() != digest:
            raise ValueError("Source changed during copy")
    for i in range(50):
        os.link(target, photos / f"{row['id']:03}-{i:02}{row['extension']}")
print(f"Prepared {sum(1 for _ in photos.iterdir())} paths under {photos}")
