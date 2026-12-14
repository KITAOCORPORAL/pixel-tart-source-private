"""Read one explicitly identified package's existing 6+3+3+3 drag logs; never launch UI."""
import argparse
import hashlib
import json
import math
import statistics
from pathlib import Path


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def rows(path):
    return [json.loads(line) for line in path.read_text(encoding="utf-8-sig").splitlines()]


def stats(values):
    if not values:
        return None
    ordered = sorted(values)
    return {"n": len(values), "p50": statistics.median(values),
            "p95": ordered[math.ceil(.95 * len(values)) - 1], "maximum": max(values)}


def summarize(tool, root, expected_source):
    original = root if tool == "exposure" else root / "drag-evidence"
    drawing = rows(original / "drawing.jsonl")
    inputs = rows(original / "input.jsonl")
    launch = read(original / ("exposure-launch.json" if tool == "exposure" else "launch.json"))
    assert launch["version"] == "2.3.0+" + expected_source, "Different package"
    observed = drawing[0]
    assert observed["kind"] == "observer" and observed["data"]["pid"] == launch["Id"], "Observer PID mismatch"
    frequency = observed["data"]["frequency"]
    assert frequency > 0
    starts = [event for event in drawing if event["kind"] == "drag-start"]
    expected_count = 6 if tool == "exposure" else 3
    assert len(starts) == expected_count and len(inputs) == expected_count * 18, "Missing input/drag events"
    gestures = []
    for i, start in enumerate(starts):
        until = starts[i + 1]["ticks"] if i + 1 < len(starts) else math.inf
        group = [event for event in drawing if start["ticks"] < event["ticks"] < until]
        releases = [event for event in group if event["kind"] == "mouse-up"]
        ends = [event for event in group if event["kind"] == "drag-end"]
        assert len(releases) == len(ends) == 1 and not ends[0]["data"]["Canceled"]
        release = releases[0]
        first_move = next(event for event in inputs if event["gesture"] == i and event["message"] == 512 and event["buttons"] == 1)
        baseline = [event for event in drawing if event["kind"] == "draw" and event["ticks"] < start["ticks"]][-1]
        prior_move = [event for event in drawing if event["kind"] == "draw" and event["ticks"] < first_move["ticks"]][-1]
        value_changes = [event for event in group if event["kind"] == "value" and event["ticks"] < release["ticks"]]
        assert len(value_changes) >= 3, "Incomplete directed drag"
        images = [event for event in group if event["kind"] == "draw"]
        held = [event for event in images if first_move["ticks"] <= event["ticks"] < release["ticks"]]
        legacy = [event for event in held if event["data"]["rgb"] != baseline["data"]["rgb"]]
        last_rgb = prior_move["data"]["rgb"]
        consecutive = []
        for image in held:
            if image["data"]["rgb"] != last_rgb:
                consecutive.append(image)
            last_rgb = image["data"]["rgb"]
        from_first_change = [event for event in images if event["ticks"] >= value_changes[0]["ticks"]]
        changed = [event for event in from_first_change if event["data"]["rgb"] != baseline["data"]["rgb"]]
        assert changed, "No sampled pixel change"
        final = from_first_change[-1]
        held_ms = (release["ticks"] - first_move["ticks"]) * 1000 / frequency
        assert held_ms > 0
        intervals = [(b["ticks"] - a["ticks"]) * 1000 / frequency for a, b in zip(consecutive, consecutive[1:])]
        after_release = [event for event in images if event["ticks"] >= release["ticks"]]
        matching = next((event for event in after_release if event["data"]["value"] == release["data"]["value"]
                         and [event["data"]["width"], event["data"]["height"]] == [1600, 1067]
                         and event["data"]["rgb"] == final["data"]["rgb"]), None)
        reverts = None if matching is None else sum(event["ticks"] > matching["ticks"] and
                    (event["data"]["value"] != release["data"]["value"] or event["data"]["rgb"] != final["data"]["rgb"])
                    for event in after_release)
        gestures.append({"gesture": i + 1, "heldMs": held_ms,
            "dragStartToMouseUpMs": (release["ticks"] - start["ticks"]) * 1000 / frequency,
            "firstChangeMs": (changed[0]["ticks"] - first_move["ticks"]) * 1000 / frequency,
            "releaseToFinalMs": (final["ticks"] - release["ticks"]) * 1000 / frequency,
            "observedDrawObjectsWhileHeld": len(held), "legacyBaselineDifferentCount": len(legacy),
            "consecutiveSampleChangeCount": len(consecutive), "observableChangesPerHeldSecond": len(consecutive) * 1000 / held_ms,
            "changeOffsetsFromFirstMoveMs": [(event["ticks"] - first_move["ticks"]) * 1000 / frequency for event in consecutive],
            "consecutiveChangeIntervalsMs": intervals, "intervalStatisticsMs": stats(intervals),
            "wrongTargetDraws": sum(Path(event["data"]["target"]).parent.name != "B" for event in from_first_change),
            "finalMatchesReleaseValue": final["data"]["value"] == release["data"]["value"],
            "finalSize": [final["data"]["width"], final["data"]["height"]],
            "firstMatchingFinalObserved": matching is not None, "observedRevertsAfterFirstMatchingFinal": reverts,
            "staleGenerationFrameCount": None, "droppedOrUnobservedFrameCount": None})
    saved = read(original / "saved.json")
    guard = read(original / "exposure-exit.json")
    assert guard["Id"] == launch["Id"]
    reopen_files = [root / "verify1-checked.json", root / "verify2-checked.json"] if tool == "exposure" else [root / "reopened.json"]
    result = {"tool": tool, "version": launch["version"], "observedProcessId": launch["Id"], "qpcFrequency": frequency,
        "gestures": gestures, "firstChangeMs": stats([g["firstChangeMs"] for g in gestures]),
        "releaseToFinalMs": stats([g["releaseToFinalMs"] for g in gestures]),
        "savedExposure": saved["exposure"], "sliderFinalValue": saved["finalValue"],
        "absoluteSavedDifference": abs(saved["exposure"] - saved["finalValue"]),
        "reopens": [read(file) for file in reopen_files], "guard": guard,
        "resources": read(root.with_suffix(".resources.json")),
        "sourceLogsSha256": {name: digest(original / name) for name in ("drawing.jsonl", "input.jsonl", "saved.json")}}
    result["observedSafetyChecks"] = all(g["wrongTargetDraws"] == 0 and g["finalMatchesReleaseValue"]
        and g["finalSize"] == [1600, 1067] and g["observedRevertsAfterFirstMatchingFinal"] == 0 for g in gestures)
    result["twoGiBGuardRespected"] = guard["ExitCode"] == 0 and not guard["stop"] and max(guard["peakPrivateBytes"], guard["osPeakWorkingSetBytes"]) < 2**31
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("release", type=Path)
    parser.add_argument("tools", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--source", required=True)
    args = parser.parse_args()
    manifest = args.release / "package.json"
    package = read(manifest)
    assert package["sourceCommit"] == args.source
    reports = [summarize("exposure", args.release / "stress-exposure-final01", args.source)]
    reports += [summarize(tool, args.tools / tool, args.source) for tool in ("temperature", "highlights", "shadows")]
    arrows = []
    for filename in ("report-arrows-final01.json", "report-arrows-final02.json"):
        if (args.release / filename).exists():
            report = read(args.release / filename)
            assert report["sourceCommit"] == args.source
            arrows.append({"name": filename, "sha256": digest(args.release / filename), "report": report})
    output = {"sourceCommit": args.source, "manifestSha256": digest(manifest),
        "clock": "posted native input to ContextIdle retained WPF Drawing; not DWM/display scanout",
        "rateDefinition": "consecutive 15-channel probe changes / first posted held-button move to observed mouse-up seconds, including first-response waiting; not render FPS",
        "legacyDefinition": "held drawing RGB differs from pre-drag baseline; does not imply adjacent images differ",
        "freshnessLimit": "no drawing render generation/recipe hash, so stale/dropped totals stay null; wrong-target and sampled post-final reversion are narrower checks",
        "arrows": arrows, "exposureOriginalVerifier": read(args.release / "report-exposure-final01.json"), "results": reports}
    with args.output.open("x", encoding="utf-8") as file:
        json.dump(output, file, ensure_ascii=False, indent=2)
    for result in reports:
        print(result["tool"], result["firstChangeMs"], result["releaseToFinalMs"], result["observedSafetyChecks"])


if __name__ == "__main__":
    main()
