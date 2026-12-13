"""Validate recorded evidence consistency, not product/UI acceptance or a speed gate."""
import json
from pathlib import Path

root = Path(__file__).resolve().parent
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
result = {"scope": "Recorded evidence consistency only; no UI/performance threshold acceptance.", "checks": checks, "passed": sum(x["pass"] for x in checks), "failed": sum(not x["pass"] for x in checks)}
(root / "verified.json").write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
print(f"Evidence checks: {result['passed']} passed, {result['failed']} failed")
if result["failed"]:
    raise SystemExit(1)
