"""Alternate four ordinary cold process opens on copies of the original unedited B project."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import statistics
import subprocess
import sys
import time
from datetime import datetime, timezone

import psutil

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from summarize import lines, read, summarize

SOURCE = {"A": "73c79fd9fbd73dff89548b611aaedc3c5a7e3412ec190c23881ea8434ff2214c",
          "B": "142d6b48607724aea500ac64929e9df1ac7de0178065f0e09d6030155ff60eb8"}
NAMES = {"kitaophotoselector.exe", "driver.exe", "exposuredriver.exe", "dotnet.exe", "csc.exe", "msbuild.exe", "vstest.console.exe", "testhost.exe"}
VERSIONS = {"old": "934d02058fc32ed0edd6f584549b2efd46f248c9", "new": "d28795e43b5620f98b95d77b57d23663c23defb9"}


def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def save(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def prepare(case, seed):
    case.mkdir()
    for subdir in ["runtime", "sources"]:
        shutil.copytree(seed / subdir, case / subdir)
    for subdir in ["runtime-local", "runtime-temp"]:
        (case / subdir).mkdir()
    project = read(seed / "stars-B.json")
    for target in project["targets"]:
        old = Path(target["path"])
        label = old.parent.name
        assert target["stack"] is None and old.name == "FRAME.ARW"
        new = case / "sources" / label / old.name
        assert digest(new) == SOURCE[label]
        if label == "B":
            assert target["id"] == project["activeTargetId"]
        target["path"] = str(new)
    save(case / "project.ptstudio.json", project)


def snapshot():
    started = time.monotonic()
    rows = {}
    for p in psutil.process_iter(["pid", "name", "create_time", "cpu_times"], ad_value=None):
        info = p.info
        if (info["name"] or "").lower() not in NAMES or info["cpu_times"] is None:
            continue
        cpu = info["cpu_times"]
        key = (info["pid"], info["create_time"], info["name"])
        rows[key] = cpu.user + cpu.system
    return started, rows


def run(case, seed, product, driver, observer, label):
    prepare(case, seed)
    launcher = HERE.parents[2] / "company-confirmed-edit-20261208/replay/desktop.py"
    t0 = datetime.now(timezone.utc).isoformat()
    psutil.cpu_percent()
    prev_time, prev = snapshot()
    totals = {}
    samples = []
    p = subprocess.Popen([sys.executable, "-B", launcher, "--cwd", driver.parent, "--", driver, case, product, observer, "1"])
    while True:
        time.sleep(1)
        now, current = snapshot()
        for key in current.keys() & prev.keys():
            totals[key] = totals.get(key, 0.) + max(0., current[key] - prev[key])
        samples.append({"utc": datetime.now(timezone.utc).isoformat(), "hostBusyPercent": psutil.cpu_percent(),
                        "intervalSeconds": round(now - prev_time, 3), "processCpuSeconds": [
                            {"pid": key[0], "name": key[2], "cpu": round(current[key] - prev[key], 4)}
                            for key in current.keys() & prev.keys() if current[key] != prev[key]]})
        prev_time, prev = now, current
        if p.poll() is not None:
            break
    save(case / "cpu.json", samples)
    launch = read(case / "launch.json")
    assert launch["version"].endswith(VERSIONS[label]), launch
    result = summarize(case)
    assert result["guard"]["stop"] or p.returncode == 0
    events = lines(case / "drawing.jsonl")
    start = next(e for e in events if e["kind"] == "drag-start")
    before = [e for e in events if e["kind"] == "draw" and e["ticks"] < start["ticks"]][-1]["data"]
    assert abs(before["value"] - .125) < .001
    own = {launch["Id"]}
    for key in totals:
        if key[2].lower() == "exposuredriver.exe":
            own.add(key[0])
    result["inputStartEv"] = before["value"]
    result["startingDrawRgb"] = before["rgb"]
    result["startedUtc"] = t0
    result["endedUtc"] = samples[-1]["utc"]
    result["driverExit"] = p.returncode
    result["hostBusyMedianPercent"] = statistics.median(s["hostBusyPercent"] for s in samples)
    result["hostBusyMaxPercent"] = max(s["hostBusyPercent"] for s in samples)
    result["competingCpuSeconds"] = [dict(pid=key[0], name=key[2], cpuSeconds=round(cpu, 3)) for key,cpu in totals.items()
                                     if key[0] not in own and (cpu > 0 or key[2].lower() in ("kitaophotoselector.exe", "driver.exe"))]
    result["overlappingProduct"] = any(r["name"].lower() == "kitaophotoselector.exe" for r in result["competingCpuSeconds"])
    save(case / "quiet-result.json", result)
    print(case.name, result["guard"]["stop"], len(result["gestures"]), flush=True)
    return result


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    for name in ("output", "seed", "old", "new", "driver", "observer"):
        ap.add_argument("--" + name, required=True, type=Path)
    opts = ap.parse_args()
    out = opts.output.resolve()
    out.mkdir()
    products = {label: getattr(opts, label).resolve() for label in VERSIONS}
    result = {"seedProjectSha256": digest(opts.seed / "stars-B.json"), "sourceSha256": SOURCE,
              "driverSha256": digest(opts.driver), "observerSha256": digest(opts.observer), "runs": []}
    for number, label in enumerate(["old", "new", "old", "new"], 1):
        result["runs"].append(run(out / f"{number:02}-{label}", opts.seed, products[label], opts.driver, opts.observer, label))
        save(out / "results.json", result)
    result["medians"] = {}
    for label, version in VERSIONS.items():
        group = [r for r in result["runs"] if r["product"].endswith(version)]
        gestures = [g for r in group for g in r["gestures"]]
        result["medians"][label] = {"completeGestures": len(gestures), "guardStops": sum(r["guard"]["stop"] for r in group),
                                    **{k: round(statistics.median(g[k] for g in gestures), 2) if gestures else None for k in
                                       ["firstValueToChangedDrawMs", "firstPostedMoveToChangedDrawMs", "releaseToRefinedDrawMs"]}}
    save(out / "results.json", result)
    print(json.dumps(result["medians"], indent=2))


if __name__ == "__main__":
    main()
