"""Compare a baseline and working-tree TIFF proxy using fresh windowless x64 processes."""
import argparse
import hashlib
import json
from pathlib import Path
import statistics
import subprocess
import time

from PIL import Image
import psutil

HERE = Path(__file__).resolve().parent
RENDERER = "src/RAWSelectionAssistant/Services/OnlineSelection/WpfSelectionProxyRenderer.cs"


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def render(sdk, dll, source, output):
    process = subprocess.Popen([sdk, dll, source, output])
    observer = psutil.Process(process.pid)
    peak = 0
    try:
        while process.poll() is None:
            peak = max(peak, observer.memory_info().peak_pagefile)
            time.sleep(0.005)
    except psutil.NoSuchProcess:
        pass
    if process.wait() or not peak:
        raise RuntimeError(f"Render failed for {output}")
    return peak


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--sdk", required=True, type=Path)
    parser.add_argument("--product", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("sources", nargs=2, type=Path)
    args = parser.parse_args()
    root = args.output.resolve()
    root.mkdir(parents=True, exist_ok=False)
    repo = Path(subprocess.check_output(["git", "rev-parse", "--show-toplevel"], cwd=HERE, text=True).strip())
    baseline = root / "Baseline.cs"
    revision = "bc9c7bc3366b83ada0edb3120f897ec4776c0353"
    baseline.write_bytes(subprocess.check_output(["git", "show", f"{revision}:{RENDERER}"], cwd=repo))
    dlls = {}
    for variant, renderer in [("baseline", baseline), ("fixed", repo / RENDERER)]:
        output = root / variant
        subprocess.run([args.sdk, "build", HERE / "ProxyReplay.csproj", "-c", "Release",
                        "--artifacts-path", root / f"build-{variant}", "-o", output,
                        f"-p:ProductDir={args.product.resolve()}", f"-p:RendererPath={renderer}",
                        "-p:NuGetAudit=false", "--nologo"], check=True)
        dlls[variant] = output / "ProxyReplay.dll"
    bad = root / "invalid.tiff"
    bad.write_bytes(b"not a TIFF")
    subprocess.run([args.sdk, dlls["fixed"], "--bad-tiff", bad], check=True)
    rows = []
    for i, source in enumerate(args.sources):
        source = source.resolve()
        receipt = json.loads(Path(str(source) + ".kitao-export.json").read_text(encoding="utf-8-sig"))
        source_hash = digest(source)
        assert source_hash == receipt["OutputHash"].lower()
        with Image.open(source) as image:
            dimensions = image.size
            assert image.tag_v2.get(258) == (16, 16, 16) and image.info.get("icc_profile")
        peaks = {variant: [] for variant in dlls}
        fingerprints = set()
        for run in range(3):
            for variant, dll in dlls.items():
                jpeg = root / f"{i}-{variant}-{run}.jpg"
                peaks[variant].append(render(args.sdk, dll, source, jpeg))
                with Image.open(jpeg) as image:
                    assert max(image.size) == 2560 and image.mode == "RGB"
                    fingerprints.add((image.size, digest(jpeg), hashlib.sha256(image.tobytes()).hexdigest()))
        assert len(fingerprints) == 1, "Proxy pixels, orientation or JPEG bytes changed"
        assert digest(source) == source_hash, "Prepared source changed"
        proxy_size, jpeg_hash, rgb_hash = fingerprints.pop()
        savings = statistics.median(peaks["baseline"]) - statistics.median(peaks["fixed"])
        assert savings >= dimensions[0] * dimensions[1] * 5, "Full TIFF cache regression"
        rows.append(dict(source_sha256=source_hash, edit_version=receipt["EditVersionId"],
                         raw_sha256=receipt["SourceHash"], source_size=dimensions, jpeg_size=proxy_size,
                         jpeg_sha256=jpeg_hash, rgb_sha256=rgb_hash, peak_private_bytes=peaks,
                         median_savings_bytes=savings))
    assert rows[0]["rgb_sha256"] != rows[1]["rgb_sha256"], "Expected distinct inputs"
    (root / "results.json").write_text(json.dumps(rows, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(rows, indent=2))


if __name__ == "__main__":
    main()
