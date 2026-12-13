"""Validate recorded evidence consistency, not product/UI acceptance or a speed gate."""
import argparse
import json
from pathlib import Path

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parent)
root = parser.parse_args().root.resolve()
checks = []


def load(name):
    return json.loads((root / (name + ".json")).read_text(encoding="utf-8-sig"))


def check(name, condition):
    checks.append({"check": name, "pass": bool(condition)})


for path in sorted(p for p in root.glob("*.json") if p.name != "verified.json"):
    json.loads(path.read_text(encoding="utf-8-sig"))
    check("parse " + path.name, True)

old, new = load("export-base02"), load("export-candidate01")
for data in [old, new]:
    label = data["label"]
    check(label + " true distinct RAW count", data["distinctAuthorizedOriginals"] == 2)
    check(label + " native decoder", data["native"]["IsAvailable"])
    check(label + " decode count", data["decodeCalls"] == 13)
    check(label + " export under 2GiB", data["privatePeakBytes"] < data["limitBytes"])
    cancel = data["cancellation"]
    check(label + " TIFF cancel and cleanup", cancel["cancelled"] and not cancel["committedOutputAfterCancel"] and cancel["remainingTmpFiles"] == 0)
    check(label + " TIFF retry equals repeated/batch bytes", cancel["retryRepeatAndBatchBytesEqual"])
    check(label + " TIFF frozen master reused", cancel["frozenMasterDecodeCalls"] == 1 and cancel["exportCalls"] == 3)
for left, right in zip(old["formats"], new["formats"], strict=True):
    check(left["format"] + " six outputs", len(left["outputs"]) == len(right["outputs"]) == 6)
    for a, b in zip(left["outputs"], right["outputs"], strict=True):
        identity = left["format"] + " " + a["label"] + str(a["copy"])
        check(identity + " byte/pixel equality", a["fileSha256"] == b["fileSha256"] and a["pixelSha256"] == b["pixelSha256"])
        check(identity + " native dimensions/bit depth preserved", (a["width"], a["height"], a["bits"]) == (b["width"], b["height"], b["bits"]))

old, new = load("proxy-base01"), load("proxy-candidate01")
for data in [old, new]:
    label = data["label"]
    check(label + " proxy input count", len(data["rows"]) == 8 and data["rawDecodeCalls"] == 2)
    check(label + " TIFF no RAW decode", all(x["rawDecodeCalls"] == 0 for x in data["rows"] if x["kind"] == ".tif"))
    check(label + " RAW decoded once", all(x["rawDecodeCalls"] == 1 for x in data["rows"] if x["kind"] == ".arw"))
    check(label + " proxy dimensions", all(max(x["output"]["width"], x["output"]["height"]) == 2560 and x["output"]["bits"] == 24 for x in data["rows"]))
    cancel = data["cancellation"]
    check(label + " proxy cancelled and cleaned", cancel["cancelled"] and cancel["committedOutputAfterCancel"] == cancel["remainingTmpFiles"] == 0)
    check(label + " proxy retry equals original B TIFF proxy", cancel["retryOutput"]["fileSha256"] == data["rows"][3]["output"]["fileSha256"])
for a, b in zip(old["rows"], new["rows"], strict=True):
    check("proxy " + a["input"] + " byte/pixel equality", a["output"]["fileSha256"] == b["output"]["fileSha256"] and a["output"]["pixelSha256"] == b["output"]["pixelSha256"])

data = load("sustained01")
check("sustained complete ten cycles", len(data["rows"]) == 10 and sum(x["requests"] for x in data["rows"]) == 50000)
check("sustained last100 cache hits", all(x["memoryReferenceHits"] == x["warmRequests"] == 100 for x in data["rows"]))
check("sustained cache within budget", all(x["cacheBytes"] <= x["budgetBytes"] for x in data["rows"]))
check("sustained under 2GiB", data["privatePeakBytes"] < data["limitBytes"])
if root.name in ("packaged-perf", "second-perf", "third-perf", "fourth-perf", "final-perf"):
    evidence = Path(__file__).resolve().parent.parent
    rel = evidence / {"packaged-perf": "first-build", "second-perf": "second-build", "third-perf": "third-build", "fourth-perf": "fourth-build", "final-perf": "."}[root.name]
    baseline = json.loads((evidence / "../../20261213/evidence/workbench-entry/RC4.json").read_bytes())["binarySha256"]
    final = json.loads((rel / "package.json").read_bytes())["binarySha256"]
    for tag, bins, thumb in [("base", baseline, "thumbnails01"), ("candidate", final, "thumbnails-final01")]:
        lib = load("library-" + tag + "01")
        exports = load("export-" + tag + ("02" if tag == "base" else "01"))
        proxy = load("proxy-" + tag + "01")
        check(tag + " Core matches packaged version", all(q["coreSha256"] == bins["RAWSelectionAssistant.Core.dll"] for q in (lib, exports, proxy)))
        check(tag + " desktop matches packaged version", exports["desktopEncoderSha256"] == proxy["desktopRendererSha256"] == bins["KitaoPhotoSelector.dll"])
        check(tag + " scales and cancellation", [x["size"] for x in lib["rows"]] == [100, 500, 1000, 5000] and all(x["size"] == x["cachedPhotoCount"] and x["cancelObserved"] for x in lib["rows"]))
        thumbnails = load(thumb)
        check(tag + " thumbnails integrity", [x["size"] for x in thumbnails["rows"]] == [100, 500, 1000, 5000] and all(x["productAssemblySha256"] == bins["PixelTart.Modules.AssetLibrary.dll"] and x["memoryReferenceHits"] == x["warmRequests"] == 100 and x["cancelObserved"] and x["cacheBytes"] <= x["memoryBudgetBytes"] for x in thumbnails["rows"]))
        check(tag + " library and thumbnail memory", all(x["privatePeakBytes"] < x["limitBytes"] for x in (lib, thumbnails)))
        if root.name in ("third-perf", "fourth-perf", "final-perf"):
            idx = load("index-baseline" if tag == "base" else "index-candidate")
            check(tag + " index study Core matches", idx["coreSha256"] == bins["RAWSelectionAssistant.Core.dll"])
            check(tag + " empty index and three rescans at each size", [(q["size"], q["pass"]) for q in idx["rows"]] == [(n, i) for n in (100, 500, 1000, 5000) for i in range(1, 5)])
            check(tag + " metadata reads and persisted count", all(q["size"] == q["metadataCalls"] == q["reopened"] and min(q["otherMs"], q["replaceMs"], q["metadataMs"]) > 0 for q in idx["rows"]))
            sync = load("sync-" + tag)
            check(tag + " adjustment merge image versions", sync["desktopSha256"] == bins["KitaoPhotoSelector.dll"] and sync["coreSha256"] == bins["RAWSelectionAssistant.Core.dll"])
            check(tag + " all adjustment copies checked", [q["size"] for q in sync["rows"]] == [100, 500, 1000, 5000] and all(q["verifiedItems"] == q["size"] * 9 and len(q["samplesMs"]) == 9 for q in sync["rows"]))
            check(tag + " adjustment memory guard", 0 < sync["privatePeakBytes"] < sync["limitBytes"])
    check("sustained thumbnail assembly matches", data["productAssemblySha256"] == final["PixelTart.Modules.AssetLibrary.dll"])
    check("same synthetic input", load("library-base01")["originalHash"] == load("library-candidate01")["originalHash"])
result = {"scope": "Recorded evidence consistency only; no UI/performance threshold acceptance.", "checks": checks, "passed": sum(x["pass"] for x in checks), "failed": sum(not x["pass"] for x in checks)}
(root / "verified.json").write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
print(f"Evidence checks: {result['passed']} passed, {result['failed']} failed")
if result["failed"]:
    raise SystemExit(1)
