"""Summarize directed slider replay against actual WPF events and retained drawing samples."""

import argparse
import json
from pathlib import Path
from statistics import median


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def lines(path):
    return [json.loads(line) for line in path.read_text(encoding="utf-8-sig").splitlines()]


def summarize(case):
    events = lines(case / "drawing.jsonl")
    inputs = lines(case / "input.jsonl")
    starts = [event for event in events if event["kind"] == "drag-start"]
    frequency = events[0]["data"]["frequency"]
    gestures = []
    for index, start in enumerate(starts):
        end = starts[index + 1]["ticks"] if index + 1 < len(starts) else float("inf")
        gesture = [item for item in events if start["ticks"] < item["ticks"] < end]
        releases = [item for item in gesture if item["kind"] == "mouse-up"]
        completed = [item for item in gesture if item["kind"] == "drag-end" and not item["data"]["Canceled"]]
        if len(releases) != 1 or len(completed) != 1:
            continue
        release = releases[0]
        changing = [item for item in gesture if item["kind"] == "value" and item["ticks"] < release["ticks"]]
        if len(changing) < 3:
            continue
        first_value = changing[0]
        first_sent_move = next(item for item in inputs
                               if item["gesture"] == index and item["message"] == 512 and item["buttons"] == 1)
        earlier = [item for item in events if item["kind"] == "draw" and item["ticks"] < start["ticks"]]
        previous = earlier[-1]["data"]
        draws = [item for item in gesture if item["kind"] == "draw" and item["ticks"] >= first_value["ticks"]]
        finals = [item for item in draws if item["ticks"] > release["ticks"] and item["data"]["height"] == 1600]
        if not finals:
            continue
        changed = [item for item in draws if item["data"]["rgb"] != previous["rgb"]]
        final = finals[-1]
        assert changed and final == draws[-1], (case, index, "missing change or stale draw after final")
        assert release["data"]["value"] == final["data"]["value"], (case, index, "late recipe change")
        assert all(item["data"]["target"].endswith(r"sources\B\FRAME.ARW") for item in draws), (case, index, "wrong RAW")
        assert all(item["data"]["imageRect"] == final["data"]["imageRect"] for item in draws), (case, index, "view shifted")

        def ms(start_ticks, end_ticks):
            return round((end_ticks - start_ticks) * 1000 / frequency, 2)

        gestures.append({
            "gesture": index + 1,
            "valueChanges": len(changing),
            "durationMs": ms(start["ticks"], release["ticks"]),
            "firstPostedMoveToChangedDrawMs": ms(first_sent_move["ticks"], changed[0]["ticks"]),
            "firstValueToChangedDrawMs": ms(first_value["ticks"], changed[0]["ticks"]),
            "releaseToRefinedDrawMs": ms(release["ticks"], final["ticks"]),
            "changedDrawsBeforeRelease": sum(item["ticks"] < release["ticks"] for item in changed),
            "finalExposureEv": final["data"]["value"],
            "finalPreviewRgbProbes": final["data"]["rgb"],
        })
    saved = case / "saved.json"
    guard = read(case / "exposure-exit.json")
    stop = case / "exposure-STOP.json"
    private_peak = max(lines(case / "exposure-samples.jsonl"), key=lambda sample: sample["privateBytes"])
    if saved.is_file():
        assert gestures and abs(read(saved)["exposure"] - gestures[-1]["finalExposureEv"]) < 1e-8
    def other_processes(stamp):
        path = case / f"competing-processes-{stamp}.json"
        if not path.is_file():
            return {}
        return {p["Id"]: p for p in read(path) if p["ProcessName"] in ("KitaoPhotoSelector", "Driver")}

    competing_at_start = other_processes("start")
    competing_at_end = other_processes("end")
    concurrent = []
    for pid, proc in competing_at_start.items():
        after = competing_at_end.get(pid)
        concurrent.append({"pid": pid, "name": proc["ProcessName"],
                           "cpuSecondsIncrease": round(after["CPU"] - proc["CPU"], 2) if after is not None else None})
    return {
        "case": case.name,
        "product": read(case / "launch.json")["version"],
        "gestures": gestures,
        "frameCardTasksObservedRunning": sum(item["kind"] == "frame-cards" and not item["data"]["completed"] for item in events)
            if any(item["kind"] == "frame-cards" for item in events) else None,
        "savedExposureEv": read(saved)["exposure"] if saved.is_file() else None,
        "guard": guard,
        "privatePeakPhase": private_peak["phase"],
        "guardStop": read(stop) if stop.is_file() else None,
        "concurrentProductOrReplayProcesses": concurrent,
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("--group", nargs="+", action="append", metavar=("NAME", "CASE"), required=True)
    options = parser.parse_args()
    results = {}
    for group, *cases in options.group:
        runs = [summarize(options.root / case) for case in cases]
        gestures = [gesture for run in runs for gesture in run["gestures"]]
        results[group] = {
            "medianFirstValueToDrawMs": round(median(g["firstValueToChangedDrawMs"] for g in gestures), 2),
            "medianReleaseToRefinedDrawMs": round(median(g["releaseToRefinedDrawMs"] for g in gestures), 2),
            "runs": runs,
        }
    print(json.dumps(results, ensure_ascii=False, indent=2))


if __name__ == "__main__":
    main()
