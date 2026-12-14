"""Read only the explicitly selected existing arrow case; emit no paths or pixels."""
import argparse
import hashlib
import json
import math
import statistics
from pathlib import Path

p = argparse.ArgumentParser(description=__doc__)
p.add_argument("case", type=Path)
p.add_argument("output", type=Path)
p.add_argument("--trace", required=True, type=Path)
a = p.parse_args()
inputs = json.loads((a.case / "arrows.json").read_text(encoding="utf-8-sig"))
events = [json.loads(s) for s in (a.case / "drawing.jsonl").read_text(encoding="utf-8-sig").splitlines()]
frequency = events[0]["data"]["frequency"]
ticks = inputs["ticks"]
assert len(ticks) == 32 and inputs["switches"] == 32
draws = [e for e in events if e["kind"] == "draw"]
rows = []
for i, start in enumerate(ticks):
    end = ticks[i + 1] if i + 1 < len(ticks) else math.inf
    window = [e for e in draws if start <= e["ticks"] < end]
    expected = "A" if i % 2 == 0 else "B"
    assert len(window) == 1, (i + 1, len(window))
    draw = window[0]
    label = Path(draw["data"]["target"]).parent.name
    assert label == expected
    rows.append(dict(key=i + 1, expected=expected, observed=label, drawCount=1,
        inputToRetainedDrawingMs=(draw["ticks"] - start) * 1000 / frequency,
        nextInputSpacingMs=(end - start) * 1000 / frequency if i < 31 else None,
        controlLookupAndInvokeMs=inputs["lookupAndInvokeMs"][i],
        width=draw["data"]["width"], height=draw["data"]["height"]))

def stats(values):
    values = sorted(values)
    return dict(n=len(values), p50=statistics.median(values),
        p95=values[math.ceil(.95 * len(values)) - 1], maximum=max(values))

launch = json.loads((a.case / "arrows-launch.json").read_text(encoding="utf-8-sig"))
assert a.trace.name == f"preview-{launch['Id']}.jsonl", "Trace process does not match launch"
trace = [json.loads(s) for s in a.trace.read_text(encoding="utf-8-sig").splitlines()]
assert all(e["frequency"] == frequency for e in trace)
stage_values = {}
for i, row in enumerate(rows):
    start = ticks[i]
    end = ticks[i + 1] if i + 1 < 32 else start + int(frequency)
    events_for_key = [e for e in trace if start <= e["ticks"] < end]
    begin = [e for e in events_for_key if e["stage"].startswith("TargetActivation:") and e["stage"].endswith(":begin")]
    assert len(begin) == 1, (i + 1, len(begin))
    activation = begin[0]
    revision = activation["stage"].split(":")[1]
    marks = {}
    for name in ("RestoreEditor", "CommitSource", "SetSource", "SourceReady"):
        marks[name] = next(e for e in trace if e["stage"] == f"{name}:{revision}")["ticks"]
    finish = next(e for e in trace if e["stage"].startswith(f"TargetActivation:{revision}:end:"))
    durations = dict(inputToActivation=(activation["ticks"] - start) * 1000 / frequency,
        activationToRestore=(marks["RestoreEditor"] - activation["ticks"]) * 1000 / frequency,
        restoreToCommit=(marks["CommitSource"] - marks["RestoreEditor"]) * 1000 / frequency,
        commitToSetSource=(marks["SetSource"] - marks["CommitSource"]) * 1000 / frequency,
        setSourceToReady=(marks["SourceReady"] - marks["SetSource"]) * 1000 / frequency,
        readyToDrawing=row["inputToRetainedDrawingMs"] - (marks["SourceReady"] - start) * 1000 / frequency,
        targetActivationTotal=float(finish["stage"].split(":")[-1]))
    for name in ("SourceIdentityAndHash", "RawNavigationCache", "InteractiveSourceCache", "RawProxyAndBitmap"):
        measured = [float(e["stage"].split(":")[-1]) for e in events_for_key
            if e["stage"].startswith(name + ":end:") and e["ticks"] <= finish["ticks"]]
        if measured:
            durations[name] = measured[0]
    row["stagesMs"] = durations
    for name, value in durations.items():
        stage_values.setdefault(name, []).append(value)
out = dict(scope="Final packaged exclusive 32-key case only; no rerun, paths, pixels or other-case trace",
    sourceCommit="d682de87f7ec42b19043eabb75cc80a892d57f9e",
    frequency=frequency, clock="QPC; retained WPF drawing observer, not monitor scanout",
    rows=rows, inputToDrawing=stats([r["inputToRetainedDrawingMs"] for r in rows]),
    spacing=stats([r["nextInputSpacingMs"] for r in rows[:-1]]),
    control=stats(inputs["lookupAndInvokeMs"]),
    previewTraceProcessMatchesLaunch=True,
    stageDurationsAvailable=True, stageStatistics={k: stats(v) for k, v in stage_values.items()},
    missingStages=["UI input handler", "disk cache", "source/proxy IO", "decode-only", "color-only",
        "BitmapSource-only", "Dispatcher-submit-only", "render-thread/display-scanout"],
    traceSHA256=hashlib.sha256(a.trace.read_bytes()).hexdigest(),
    sourceLogs={name: hashlib.sha256((a.case / name).read_bytes()).hexdigest()
        for name in ("arrows.json", "drawing.jsonl", "arrows-launch.json")})
with a.output.open("x", encoding="utf-8") as f:
    json.dump(out, f, ensure_ascii=False, indent=2)
print("PASS: 32 ordered drawing windows and matching-process stage trace; first key included")
