"""Check actual encoded JPEGs, their sidecars and the saved collar path."""
import hashlib
import json
from pathlib import Path
import sys

import numpy as np
from PIL import Image, __version__ as pillow_version


def require(condition, message):
    if not condition:
        raise ValueError(message)


def sha(data):
    return hashlib.sha256(data).hexdigest()


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def verify(root):
    seed = read(root / "seed.json")
    spec = read(root / "SHAPES.json")
    shape = next(c for c in spec["cases"] if c["name"] == "collar")
    painted = read(root / "painted-state.json")
    require(painted["SourceHash"] == seed["sourceSha256"] == sha((root / "B/FRAME.jpg").read_bytes()) == spec["sourceSha256"], "source identity")
    require([painted[k] for k in ("Project", "Target", "Version")] == [seed[k] for k in ("projectId", "targetId", "versionId")], "project, target, version")
    require(painted["Exposure"] == spec["exposureEv"] and painted["Opacity"] == 1, "saved layer settings")
    require(read(root / "undo-state.json") == read(root / "before-paint.json"), "persisted undo")
    require(read(root / "redo-state.json") == read(root / "reopen-state.json") == painted, "persisted redo and reopen")
    document = read(root / "brush.ptstudio.json")
    target, = document["targets"]
    version, = (v for v in target["editVersions"] if v["id"] == painted["Version"])
    node, = version["stack"]["nodes"]
    require(node["id"] == seed["nodeId"] and target["id"] == document["activeTargetId"] == painted["Target"] and document["workflowProjectId"] == painted["Project"], "final workfile identity")
    stroke, = node["localMask"]["strokes"]
    require(stroke["points"] == [{"x": p["X"], "y": p["Y"]} for p in painted["Mask"]["Strokes"][0]["Points"]], "final saved points")
    raster = {}
    outputs = {}
    for tag in ("zero", "global", "painted", "reopen"):
        folder = root / ("control-" + tag)
        path, = folder.glob("*.jpg")
        sidecar = read(path.with_name(path.name + ".kitao-export.json"))
        digest = sha(path.read_bytes())
        require(sidecar["OutputHash"].lower() == digest and sidecar["SourceHash"].lower() == painted["SourceHash"] and sidecar["EditVersionId"] == painted["Version"] and sidecar["CompletionState"] == "Completed", f"{tag} export identity")
        with Image.open(path) as image:
            require(image.format == "JPEG" and image.size == (spec["width"], spec["height"]), f"{tag} format or size")
            raster[tag] = np.asarray(image.convert("RGB"), dtype=np.int16)
        outputs[tag] = {"jpegSha256": digest, "decodedRgb8Sha256": sha(raster[tag].astype(np.uint8).tobytes()), "adjustmentFingerprint": sidecar["RecipeSnapshot"]["AdjustmentFingerprint"]}
    require(outputs["painted"] == outputs["reopen"] and np.array_equal(raster["painted"], raster["reopen"]), "reopen changed exported pixels or recipe")
    require(len({x["adjustmentFingerprint"] for x in outputs.values()}) == 3, "controls used wrong recipes")
    # Model the saved polyline's support. JPEG blocks can straddle the mathematical edge.
    # At least 16 full source pixels past the radius excludes a complete 4:2:0 MCU.
    yy, xx = np.indices((spec["height"], spec["width"]), dtype=float)
    xy = [(p["x"] * spec["width"] - .5, p["y"] * spec["height"] - .5) for p in stroke["points"]]
    distance = np.full(xx.shape, np.inf)
    for (ax, ay), (bx, by) in zip(xy, xy[1:]):
        dx, dy = bx - ax, by - ay
        t = np.clip(((xx-ax)*dx + (yy-ay)*dy) / (dx*dx + dy*dy), 0, 1)
        distance = np.minimum(distance, np.hypot(xx-ax-t*dx, yy-ay-t*dy))
    radius = min(spec["width"], spec["height"]) * stroke["radius"]
    outside = distance > radius + 16
    residual = np.abs(raster["painted"] - raster["zero"])
    require(outside.any() and residual[outside].max() == 0, "visible exposure outside saved path and JPEG edge margin")
    # This fixture has a uniform gray patch under the stroke. With V1 normal
    # compositing, mixing the two decoded controls predicts the collar image up
    # to RGB8 rounding and independent JPEG quantization. This is a pixel check;
    # the exact floating-point coverage contract is exercised by the mask replay.
    feather_width = radius * stroke["feather"]
    coverage = np.clip((radius - distance) / feather_width, 0, 1) * stroke["flow"] * stroke["density"]
    predicted = raster["zero"] + coverage[..., None] * (raster["global"] - raster["zero"])
    model_error = np.abs(predicted - raster["painted"])
    require(model_error.max() <= 2.0, "visible collar differs from the saved path and exposure controls")
    probes = {}
    for point in shape["probes"]:
        x, y = point["xy"]
        samples = {key: value[y, x].tolist() for key, value in raster.items() if key != "reopen"}
        floor, local, full = (np.array(samples[k]) for k in ("zero", "painted", "global"))
        require(np.all(full > floor), "uninformative probe")
        if point["role"] == "outside":
            require(np.array_equal(local, floor), "visible change outside collar")
        else:
            require(np.all(local > floor) and np.all(local < full), "missing or global exposure on collar")
        probes[point["role"]] = {"xy": [x, y], **samples}
    strengths = {k: np.array(p["painted"]) - np.array(p["zero"]) for k, p in probes.items()}
    require(all(np.all(strengths["feather"] < strengths[k]) for k in ("corner", "incoming segment", "outgoing segment")), "feather must change less than center on this uniform gray input")
    guards = {tag: read(root / (tag + "-exit.json")) for tag in ("controls", "paint", "reopen")}
    for tag, guard in guards.items():
        require(guard["Id"] == read(root / (tag + "-launch.json"))["Id"] and guard["ExitCode"] == 0 and not guard["stop"] and guard["samples"] > 0 and max(guard["peakPrivateBytes"], guard["osPeakWorkingSetBytes"]) < 2**31, f"{tag} guard or exit")
    require(len({g["Id"] for g in guards.values()}) == 3, "expected three separate ordinary processes")
    launch = read(root / "paint-launch.json")
    result = {
        "status": "PASS",
        "case": "collar",
        "scope": "Ordinary Windows x64 Release; ExposureBrushCandidateBuild only. Private Windows desktop directed input; synthetic source. No physical input.",
        "sourceBuild": launch["version"],
        "exeSha256": launch["exeHash"],
        "dllSha256": launch["dllHash"],
        "coreSha256": "2b7bc6d53061b75379e2ca775176f5d1db098e3799a5af721e356f8fc2f8cff8",
        "pillow": pillow_version,
        "imageSize": [spec["width"], spec["height"]],
        "fixture": seed,
        "input": read(root / "pointer.json"),
        "persistedPaintedState": painted,
        "undoRestoresPreStrokeState": True,
        "redoAndOrdinaryReopenRestoreAllPointsAndSettings": True,
        "outputs": outputs,
        "pixelProbes": probes,
        "pixelsBeyondRadiusPlus16": int(outside.sum()),
        "maxChannelDifferenceFromZeroBeyondMargin": int(residual[outside].max()),
        "wholeFrameRgb8ErrorAgainstTwoControlMix": {
            "max": float(model_error.max()),
            "mean": float(model_error.mean()),
            "tolerance": 2.0,
        },
        "reopenRgbMaxAbsDiff": 0,
        "guardTargetMs": 50,
        "guardBytesEach": 2**31,
        "ordinaryProcesses": guards,
    }
    (root / "EXE_RESULTS.json").write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print("PASS", root / "EXE_RESULTS.json")


if __name__ == "__main__":
    verify(Path(sys.argv[1]))
