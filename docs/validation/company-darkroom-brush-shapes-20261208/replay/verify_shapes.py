"""Verify native V1 coverage against pixel-space geometry, then join WPF evidence."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile

import numpy as np


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def independent_weights(shape, fixture):
    """Distance from each pixel center to the union of each stroke's line segments."""
    width, height, brush = fixture["width"], fixture["height"], fixture["brush"]
    y, x = np.ogrid[:height, :width]
    result = np.zeros((height, width))
    radius = min(width, height) * brush["radius"]
    transition = radius * brush["feather"]
    for stroke in shape["strokes"]:
        points = np.array(stroke["points"], dtype=float)
        distances = np.full((height, width), np.inf)
        for start, end in zip(points, points[1:]):
            dx, dy = end - start
            t = np.clip(((x - start[0]) * dx + (y - start[1]) * dy) / (dx * dx + dy * dy), 0, 1)
            distances = np.minimum(distances, np.hypot(x - (start[0] + t * dx), y - (start[1] + t * dy)))
        alpha = brush["flow"] * np.clip((radius - distances) / transition, 0, 1)
        if stroke["erase"]:
            result *= 1 - alpha
        else:
            result += np.maximum(0, brush["density"] - result) * alpha
    return result


def product_fixture(case, fixture):
    brush = {key.capitalize(): value for key, value in fixture["brush"].items()}
    width, height = fixture["width"], fixture["height"]
    strokes = []
    for stroke in case["strokes"]:
        points = [{"X": (x + .5) / width, "Y": (y + .5) / height} for x, y in stroke["points"]]
        strokes.append(dict(brush, Points=points, Erase=stroke["erase"]))
    return {"size": [width, height], "mask": {"Strokes": strokes, "Inverted": False, "Version": 1}}


def load_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--dotnet", required=True, type=Path)
    parser.add_argument("--frozen-core", required=True, type=Path)
    parser.add_argument("--wpf-results", required=True, type=Path)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    root = Path(__file__).resolve().parent
    field = root.parent.parent / "company-darkroom-brush-field-20261207"
    prior = load_json(field / "REFERENCE_2D.json")
    core = args.frozen_core.resolve(strict=True)
    require(digest(core) == prior["product"]["actualCoreSHA256"], "Unexpected product Core DLL")
    fixture_path = root / "SHAPES.json"
    fixture = load_json(fixture_path)
    expected_cases = {"collar", "self-crossing", "overlap", "local-erase"}
    names = [shape["name"] for shape in fixture["cases"]]
    require(len(names) == len(expected_cases) and set(names) == expected_cases, "Expected each of the four shapes exactly once")
    require(digest(root / fixture["source"]) == fixture["sourceSha256"], "Unexpected source JPEG")
    results = []
    build_identities = {}
    with tempfile.TemporaryDirectory(prefix="brush-shape-map-") as temp:
        work = Path(temp)
        for name in ("ProductMap.cs", "ProductMap.csproj"):
            source = field / "replay" / name
            require(digest(source) == prior["repro"]["scriptsSHA256"][name], f"Changed archived replayer {name}")
            shutil.copyfile(source, work / name)
        subprocess.run([args.dotnet, "build", work / "ProductMap.csproj", "-c", "Release", f"-p:ProductCoreDll={core}", "-o", work / "bin"], check=True)
        reader = work / "bin" / "ProductMap.dll"
        native = work / "native.f32"

        def render(path):
            result = subprocess.run([args.dotnet, reader, path, native], check=True, text=True, capture_output=True)
            require(result.stdout.strip().lower() == digest(core), "Native replayer loaded a different DLL")

        render(field / "STRAIGHT_STROKE_INPUT.json")
        require(digest(native) == prior["mapSHA256"]["product-V1"], "Archived straight control changed")
        for shape in fixture["cases"]:
            name = shape["name"]
            input_path = work / (name + ".json")
            input_path.write_text(json.dumps(product_fixture(shape, fixture)), encoding="utf-8")
            render(input_path)
            weights = np.fromfile(native, dtype="<f4").reshape(fixture["height"], fixture["width"])
            expected = independent_weights(shape, fixture)
            maximum = float(np.max(np.abs(weights - expected)))
            require(maximum <= 5e-8, f"{name} full map differs by {maximum}")
            checked = []
            builds = ["diagnostic"] if any(stroke["erase"] for stroke in shape["strokes"]) else ["candidate", "diagnostic"]
            for build in builds:
                observed = load_json(args.wpf_results / f"{build}-{name}.json")
                require(observed["build"] == build and observed["name"] == name and observed["sourceSha256"] == fixture["sourceSha256"], "Mismatched WPF fixture")
                require(observed["undoRedoFramePairs"] == len(shape["strokes"]) and observed["reopenedPhotoAndVariantMatched"] and observed["reopenedRecipeMatched"], "WPF history/reopen incomplete")
                require(observed["fullCoverageFloat32LeSha256"] == digest(native), "WPF and frozen Core maps differ")
                identity = {key: observed[key] for key in ("buildVersion", "appDllSha256", "coreDllSha256")}
                require(build_identities.setdefault(build, identity) == identity, "Mixed WPF binaries within build")
                checked.append(observed)
            for other in checked[1:]:
                require(other["fullFrameRgb24Sha256"] == checked[0]["fullFrameRgb24Sha256"] and other["samples"] == checked[0]["samples"], "Builds disagree on pixels")
            results.append({"case": name, "wpfBuildsPassed": builds, "undoRedoFramePairsPerBuild": len(shape["strokes"]), "reopenChecks": ["photo", "active variant", "source SHA256", "all stroke fields", "full RGB24 frame", "full float32 coverage"],
                            "comparedPixels": int(weights.size), "maxAbsoluteErrorVsPixelSpaceGeometry": maximum, "fullCoverageFloat32LeSha256": digest(native), "fullFrameRgb24Sha256": checked[0]["fullFrameRgb24Sha256"], "samples": checked[0]["samples"]})
    receipt = {"sourceSha256": fixture["sourceSha256"], "fixtureSha256": digest(fixture_path), "frozenCoreSha256": digest(core), "straightControlReproducedSha256": prior["mapSHA256"]["product-V1"],
               "wpfBuilds": build_identities, "runtimeScope": "Offscreen WPF product command and session tests. ExposureBrushCandidateBuild only authors positive JPEG exposure strokes. WholeAppDiagnosticBuild authors V1 local erase. Coverage is frozen Core output; RGB24 is the separately rendered WPF exposure frame.", "cases": results}
    with args.output.open("x", encoding="utf-8") as file:
        json.dump(receipt, file, indent=2, allow_nan=False)
        file.write("\n")


if __name__ == "__main__":
    main()
