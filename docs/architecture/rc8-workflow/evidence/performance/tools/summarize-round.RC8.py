"""Summarize one existing arrow round, preserving empty windows and incomplete stages."""
import argparse
import hashlib
import json
import math
import statistics
from pathlib import Path

p = argparse.ArgumentParser(description=__doc__)
p.add_argument("case", type=Path)
p.add_argument("output", type=Path)
p.add_argument("--manifest", required=True, type=Path)
p.add_argument("--trace-directory", required=True, type=Path)
p.add_argument("--report", required=True, type=Path)
a = p.parse_args()

def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def stats(values):
    values = sorted(v for v in values if v is not None)
    return dict(n=len(values), p50=statistics.median(values) if values else None,
        p95=values[math.ceil(.95 * len(values)) - 1] if values else None,
        maximum=max(values) if values else None)

inputs = load(a.case / "arrows.json")
launch = load(a.case / "arrows-launch.json")
manifest = load(a.manifest)
report = load(a.report)
source = launch["version"].split("+", 1)[1]
assert source == manifest["sourceCommit"], "Manifest/launch source differs"
expected_exe = manifest["binarySha256"]["KitaoPhotoSelector.exe"]
assert launch["sha256"].lower() == expected_exe.lower(), "Manifest/launch executable differs"
assert report["sourceCommit"] == source, "Report/launch source differs"
assert report["manifestSha256"].lower() == digest(a.manifest), "Report/manifest hash differs"
events = [json.loads(s) for s in (a.case / "drawing.jsonl").read_text(encoding="utf-8-sig").splitlines()]
frequency = events[0]["data"]["frequency"]
assert events[0]["data"]["pid"] == launch["Id"], "Observer/launch process differs"
ticks = inputs["ticks"]
assert len(ticks) == inputs["switches"] == 32
draws = [e for e in events if e["kind"] == "draw"]
trace_path = a.trace_directory / f"preview-{launch['Id']}.jsonl"
trace = [json.loads(s) for s in trace_path.read_text(encoding="utf-8-sig").splitlines()] if trace_path.exists() else []
assert all(e["frequency"] == frequency for e in trace), "Clock differs"
rows = []
stage_values = {}
for i, start in enumerate(ticks):
    end = ticks[i + 1] if i + 1 < 32 else math.inf
    observed = [e for e in draws if start <= e["ticks"] < end]
    expected = "A" if i % 2 == 0 else "B"
    frame_rows = [dict(target=Path(e["data"]["target"]).parent.name,
        delayMs=(e["ticks"] - start) * 1000 / frequency,
        width=e["data"]["width"], height=e["data"]["height"]) for e in observed]
    matching = [e for e in observed if Path(e["data"]["target"]).parent.name == expected]
    first = matching[0] if matching else None
    row = dict(key=i + 1, expected=expected, observed=frame_rows,
        correctFrameDelayMs=(first["ticks"] - start) * 1000 / frequency if first else None,
        windowHasDrawing=bool(observed), correctTargetObserved=bool(first),
        nextInputSpacingMs=(end - start) * 1000 / frequency if i < 31 else None,
        controlLookupAndInvokeMs=inputs["lookupAndInvokeMs"][i], activations=[])
    begins = [e for e in trace if start <= e["ticks"] < end and
        e["stage"].startswith("TargetActivation:") and e["stage"].endswith(":begin")]
    for begin in begins:
        revision = begin["stage"].split(":")[1]
        marks = {name: next((e["ticks"] for e in trace if e["stage"] == f"{name}:{revision}"), None)
            for name in ("RestoreEditor", "CommitSource", "SetSource", "SourceReady")}
        finish = next((e for e in trace if e["stage"].startswith(f"TargetActivation:{revision}:end:")), None)
        durations = {"inputToActivation": (begin["ticks"] - start) * 1000 / frequency}
        for name, left, right in (("activationToRestore", begin["ticks"], marks["RestoreEditor"]),
            ("restoreToCommit", marks["RestoreEditor"], marks["CommitSource"]),
            ("commitToSetSource", marks["CommitSource"], marks["SetSource"]),
            ("setSourceToReady", marks["SetSource"], marks["SourceReady"])):
            if left is not None and right is not None and right >= left:
                durations[name] = (right - left) * 1000 / frequency
        if finish:
            durations["targetActivationTotal"] = float(finish["stage"].split(":")[-1])
            for name in ("SourceIdentityAndHash", "RawNavigationCache", "InteractiveSourceCache", "RawProxyAndBitmap"):
                # Nested measurement lacks revision; include only when this activation
                # is the sole active activation covering the measurement end.
                ends = [e for e in trace if begin["ticks"] <= e["ticks"] <= finish["ticks"]
                    and e["stage"].startswith(name + ":end:")]
                if len(ends) == 1:
                    measurement_end = ends[0]["ticks"]
                    owners = []
                    for candidate in trace:
                        if not (candidate["stage"].startswith("TargetActivation:") and candidate["stage"].endswith(":begin")):
                            continue
                        other_revision = candidate["stage"].split(":")[1]
                        other_finish = next((e["ticks"] for e in trace if e["stage"].startswith(f"TargetActivation:{other_revision}:end:")), math.inf)
                        if candidate["ticks"] <= measurement_end <= other_finish:
                            owners.append(other_revision)
                    if owners == [revision]:
                        durations[name] = float(ends[0]["stage"].split(":")[-1])
        if len(begins) == 1 and marks["SourceReady"] is not None and first and first["ticks"] >= marks["SourceReady"]:
            durations["readyToDrawing"] = (first["ticks"] - marks["SourceReady"]) * 1000 / frequency
        row["activations"].append(dict(revision=int(revision), sourceReadyPresent=marks["SourceReady"] is not None,
            endPresent=finish is not None, stagesMs=durations))
        for name, value in durations.items():
            stage_values.setdefault(name, []).append(value)
    rows.append(row)

out = dict(scope="One existing final-release arrow round; no paths or pixels, no rerun or cross-round substitution",
    sourceCommit=source, launchMatchesManifest=True, observerMatchesLaunch=True,
    traceMatchesLaunch=bool(trace), packageManifestSHA256=digest(a.manifest),
    executableSHA256=expected_exe, frequency=frequency, rows=rows,
    windowsWithCorrectFrame=sum(r["correctTargetObserved"] for r in rows),
    emptyWindows=[r["key"] for r in rows if not r["windowHasDrawing"]],
    wrongTargetObservations=sum(f["target"] != r["expected"] for r in rows for f in r["observed"]),
    inputToCorrectDrawing=stats([r["correctFrameDelayMs"] for r in rows]),
    inputSpacing=stats([r["nextInputSpacingMs"] for r in rows]),
    stageStatistics={k: stats(v) for k, v in stage_values.items()},
    unmeasured=["UI input handler", "disk-cache-only", "decode-only", "color-only", "BitmapSource-only",
        "Dispatcher-submit-only", "render-thread/display-scanout", "why an unobserved frame was missed"],
    reportSHA256=digest(a.report), traceSHA256=digest(trace_path) if trace else None,
    sourceLogs={name: digest(a.case / name) for name in ("arrows.json", "drawing.jsonl", "arrows-launch.json")})
if report.get("status")=="PASS":
    reported=report["receipt"]["switch"]
    assert reported["displayCount"]==out["windowsWithCorrectFrame"]
    assert reported["inputToDrawingMs"]==[r["correctFrameDelayMs"] for r in rows if r["correctFrameDelayMs"] is not None]
else:
    assert report["observedCount"]==sum(len(r["observed"]) for r in rows)
    out["originalStatus"]=report["status"]
    out["originalReason"]=report["reason"]
    out["strictPass"]=False
with a.output.open("x", encoding="utf-8") as f:
    json.dump(out, f, ensure_ascii=False, indent=2)
print(f"Recorded {out['windowsWithCorrectFrame']}/32 correct-frame windows; empty keys={out['emptyWindows']}")
