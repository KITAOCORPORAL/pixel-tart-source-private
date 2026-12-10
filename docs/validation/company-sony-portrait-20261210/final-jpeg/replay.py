"""Compare a frozen ordinary EXE assembly and current source encoding the same two TIFFs."""
import argparse
import hashlib
import json
from pathlib import Path
import statistics
import subprocess
import time

from PIL import Image
import psutil


def sha(data):
    return hashlib.sha256(data).hexdigest()


def file_hash(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def encode(sdk, dll, path, mode, target):
    process = subprocess.Popen([sdk, dll, path, mode, target])
    observer = psutil.Process(process.pid)
    private = resident = 0
    try:
        while process.poll() is None:
            info = observer.memory_info()
            private = max(private, info.peak_pagefile)
            resident = max(resident, info.peak_wset)
            time.sleep(.005)
    except psutil.NoSuchProcess:
        pass
    if process.wait() or not private:
        raise RuntimeError(f"Encoding failed: {target}")
    return dict(private=private, working_set=resident)


def fingerprint(path):
    with Image.open(path) as image:
        assert image.mode == "RGB" and image.format == "JPEG"
        return dict(size=image.size, jpeg=file_hash(path), rgb=sha(image.tobytes()),
                    icc=sha(image.info["icc_profile"]), orientation=image.getexif().get(274))


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--sdk", type=Path, required=True)
    ap.add_argument("--product", type=Path, required=True)
    ap.add_argument("--output", type=Path, required=True)
    ap.add_argument("--stopped-tiff", type=Path, required=True)
    ap.add_argument("sources", nargs=2, type=Path)
    args = ap.parse_args()
    root = args.output.resolve()
    root.mkdir(parents=True, exist_ok=False)
    product = args.product.resolve()
    results = dict(baseline_assembly_sha256=file_hash(product / "KitaoPhotoSelector.dll"), images=[])
    subprocess.run([args.sdk, "build", Path(__file__).with_name("Replay.csproj"), "-c", "Release",
                    "--artifacts-path", root / "build", "-o", root / "exe", f"-p:ProductDir={product}",
                    "-p:NuGetAudit=false", "--nologo"], check=True)
    stop_hash = file_hash(args.stopped_tiff)
    for i, source in enumerate(args.sources):
        receipt = json.loads(Path(str(source) + ".kitao-export.json").read_text(encoding="utf-8-sig"))
        input_hash = file_hash(source)
        assert input_hash == receipt["OutputHash"].lower()
        with Image.open(source) as image:
            input_orientation = image.getexif().get(274, 1)
            expected_size = image.size if input_orientation < 5 else image.size[::-1]
            input_icc = sha(image.info["icc_profile"])
            assert image.tag_v2.get(258) == (16, 16, 16)
        rows = {"baseline": [], "fixed": []}
        reference = None
        for run in range(3):
            for mode in rows:
                output = root / f"{i}-{mode}-{run}.jpg"
                rows[mode].append(encode(args.sdk, root / "exe/Replay.dll", source, mode, output))
                result = fingerprint(output)
                assert result["size"] == expected_size and result["orientation"] == 1 and result["icc"] == input_icc
                if reference is None:
                    reference = result
                assert result == reference, (reference, result)
        saved = statistics.median(r["private"] for r in rows["baseline"]) - statistics.median(r["private"] for r in rows["fixed"])
        assert saved >= expected_size[0] * expected_size[1] * 5, "Full-frame cache regression"
        results["images"].append(dict(input=input_hash, raw=receipt["SourceHash"], version=receipt["EditVersionId"],
                                      matches_stopped_file=input_hash == stop_hash, input_orientation=input_orientation,
                                      output=reference, peak_bytes=rows, median_private_savings=saved))
    assert sum(r["matches_stopped_file"] for r in results["images"]) == 1
    assert len({r["output"]["rgb"] for r in results["images"]}) == 2
    dll = root / "exe/Replay.dll"
    subprocess.run([args.sdk, dll, "--fixtures", root], check=True)
    small = sorted(root.glob("small-*.tif"))
    assert len(small) == 10
    results["small_regressions"] = []
    for path in small:
        with Image.open(path) as image:
            orientation = image.getexif()[274]
            expected_size = (63, 41) if orientation < 5 else (41, 63)
        fingerprints = []
        for mode in ["baseline", "fixed"]:
            output = root / f"{path.stem}-{mode}.jpg"
            subprocess.run([args.sdk, dll, path, mode, output], check=True)
            fingerprints.append(fingerprint(output))
        assert fingerprints[0] == fingerprints[1]
        assert fingerprints[0]["orientation"] == 1 and fingerprints[0]["size"] == expected_size
        results["small_regressions"].append(path.name)
    (root / "results.json").write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(results, indent=2))


if __name__ == "__main__":
    main()
