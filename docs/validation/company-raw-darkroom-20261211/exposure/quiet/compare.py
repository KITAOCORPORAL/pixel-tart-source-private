"""Bind the comparison to the same start, move messages, source and measured CPU intervals."""
import argparse
import json
from datetime import datetime
from pathlib import Path



def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("root", type=Path)
    ap.add_argument("output", type=Path)
    args = ap.parse_args()
    result = load(args.root / "results.json")
    assert len(result["runs"]) == 4
    common = None
    for run in result["runs"]:
        case = args.root / run["case"]
        posts = [json.loads(row) for row in (case / "input.jsonl").read_text(encoding="utf-8-sig").splitlines()]
        code = [[p["message"], p["buttons"], p["x"]-posts[0]["x"], p["y"]-posts[0]["y"]] for p in posts]
        assert len(code) == 18 and all(p["gesture"] == 0 for p in posts)
        signature = (code, run["inputStartEv"], run["startingDrawRgb"])
        if common is None:
            common = signature
        assert common == signature, "Different physical displacement, start recipe, or starting pixels"
        run["gestureOriginXY"] = [posts[0]["x"], posts[0]["y"]]
        run["postedDisplacementPixels"] = posts[-1]["x"] - posts[0]["x"]
        log = (case / "ui.log").read_text(encoding="utf-8-sig").splitlines()
        first = datetime.fromisoformat(next(l.split(" ", 1)[0] for l in log if "gesture 0" in l))
        last = datetime.fromisoformat(next(l.split(" ", 1)[0] for l in log if "save final exposure recipe" in l))
        samples = load(case / "cpu.json")
        intersect = [s for s in samples if datetime.fromisoformat(s["utc"]) >= first and
                     datetime.fromisoformat(s["utc"]).timestamp() - s["intervalSeconds"] <= last.timestamp()]
        assert intersect
        run["gestureHostBusyPercent"] = [s["hostBusyPercent"] for s in intersect]
        run["gestureCpuIntervalsUtc"] = [s["utc"] for s in intersect]
        own = {load(case / "launch.json")["Id"]}
        run["gestureOtherProductOrBuildCpuSeconds"] = [r for s in intersect for r in s["processCpuSeconds"]
                                                      if r["pid"] not in own and r["name"].lower() != "exposuredriver.exe"]
        assert len(run["gestures"]) == 1
    gestures = [r["gestures"][0] for r in result["runs"]]
    values = [g["finalExposureEv"] for g in gestures]
    assert max(values) - min(values) < 1e-12
    assert len({tuple(g["finalPreviewRgbProbes"]) for g in gestures}) == 1
    result["postedMouseOffsets"] = common[0]
    result["sampling"] = "1 s host CPU and process CPU deltas; counters for product, driver and build/test processes."
    args.output.write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    for r in result["runs"]:
        g = r["gestures"][0]
        print(r["case"], r["hostBusyMedianPercent"], r["gestureHostBusyPercent"], r["gestureOtherProductOrBuildCpuSeconds"],
              g["firstValueToChangedDrawMs"], g["releaseToRefinedDrawMs"], g["changedDrawsBeforeRelease"], r["guard"]["stop"])
    print(result["medians"])


if __name__ == "__main__":
    main()
