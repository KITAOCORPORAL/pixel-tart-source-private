"""Alternate baseline and candidate three times, fresh isolated data each run.
No cache flushing or prewarming; startup means external native visible control
observation, followed by a separately timed screenshot and normal exit.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import statistics
import sqlite3
import subprocess
import sys


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ["root", "baseline", "candidate", "driver"]:
        parser.add_argument("--" + key, required=True, type=Path)
    parser.add_argument("--candidate-commit", default="2f2d506b2a826087a6f5076669fa7aeb203a5108")
    parser.add_argument("--candidate-manifest", type=Path)
    parser.add_argument("--load-note", default="Actual host load not controlled; other QA may run concurrently.")
    args = parser.parse_args()
    root = args.root.resolve()
    if root.exists():
        raise FileExistsError("New paired root required")
    binaries = {"baseline": args.baseline.resolve(strict=True), "candidate": args.candidate.resolve(strict=True)}
    expected = {"baseline": "6eac8560faaa9c290d83fe39f1c0e4b21ca9194b27084b2b42f7941d90d98f87",
                "candidate": "2d6ada0de7140bcc3d2fea79c1a3b162c44a5096154df49b22747d3a696b6335"}
    manifest_hash = None
    if args.candidate_manifest:
        manifest = load(args.candidate_manifest)
        if manifest["sourceCommit"] != args.candidate_commit:
            raise ValueError("Manifest source commit mismatch")
        for name in ["KitaoPhotoSelector.exe", "KitaoPhotoSelector.dll", "RAWSelectionAssistant.Core.dll", "PixelTart.Modules.AssetLibrary.dll"]:
            if sha(binaries["candidate"].parent / name) != manifest["binarySha256"][name]:
                raise ValueError("Candidate assembly differs from verified package manifest")
        expected["candidate"] = manifest["binarySha256"]["KitaoPhotoSelector.exe"]
        manifest_hash = sha(args.candidate_manifest)
    elif args.candidate_commit != "2f2d506b2a826087a6f5076669fa7aeb203a5108":
        raise ValueError("A new candidate source requires a verified package manifest")
    for key, path in binaries.items():
        if sha(path) != expected[key]:
            raise ValueError("Unexpected fixed executable")
    root.mkdir()
    desktop = Path(__file__).parent.parent / "workbench/desktop.py"
    env = os.environ.copy()
    env.pop("ARCH_CLOSE_WHILE_WATCHING", None)
    runs = []
    for pair in range(1, 4):
        for label in ["baseline", "candidate"]:
            case = root / (str(pair) + "-" + label)
            command = [sys.executable, "-B", str(desktop), "--", str(args.driver.resolve(strict=True)), str(case), str(binaries[label])]
            process = subprocess.Popen(command, env=env, creationflags=subprocess.CREATE_NO_WINDOW)
            try:
                code = process.wait(timeout=100)
            except subprocess.TimeoutExpired:
                raise TimeoutError("Owned startup process retained, no forced termination") from None
            if code:
                raise RuntimeError("Native startup case did not pass; existing evidence retained")
            row, memory = load(case / "RESULT.json"), load(case / "memory-result.json")
            if not (row["status"] == "PASS" and row["exitCode"] == 0 and not memory["warning"] and
                    memory["samples"] > 0 and memory["peakPrivateBytes"] < memory["limitBytes"] and row["exeSha256"] == expected[label]):
                raise ValueError("Invalid startup or resource observation")
            expected_commit = args.candidate_commit if label == "candidate" else "53bdddd1f531220d3b9b6f882f3393492fb2c7a4"
            if not row["productVersion"].endswith("+" + expected_commit):
                raise ValueError("Actual product version source mismatch")
            row.update(pair=pair, label=label, memory=memory, screenshotSha256=sha(case / "workbench-visible.png"))
            with sqlite3.connect((case / "runtime/Data/pixel-tart.db").resolve().as_uri() + "?mode=ro", uri=True) as db:
                row["mainIntegrity"] = [x[0] for x in db.execute("PRAGMA integrity_check")]
                row["foreignKeyViolations"] = len(list(db.execute("PRAGMA foreign_key_check")))
                row["projectCount"] = db.execute("SELECT COUNT(*) FROM Projects").fetchone()[0]
            if row["mainIntegrity"] != ["ok"] or row["foreignKeyViolations"] or row["projectCount"]:
                raise ValueError("Isolated empty startup database verification failed")
            runs.append(row)
            print(pair, label, round(row["processStartToWorkbenchObservedMs"], 2), "ms", flush=True)
    summary = {}
    for label in binaries:
        times = [x["processStartToWorkbenchObservedMs"] for x in runs if x["label"] == label]
        summary[label] = {"count": len(times), "medianMs": statistics.median(times), "minMs": min(times), "maxMs": max(times),
                          "samplesMs": times, "allNormalExit": True}
    pairs = [{"pair": pair, "candidateMinusBaselineMs": runs[2 * pair - 1]["processStartToWorkbenchObservedMs"] - runs[2 * pair - 2]["processStartToWorkbenchObservedMs"]} for pair in range(1, 4)]
    report = {"status": "PASS", "runs": runs, "summary": summary, "pairedDeltas": pairs,
              "candidateSourceCommit": args.candidate_commit, "candidateManifestSha256": manifest_hash,
              "hostLoadNote": args.load_note,
              "pairedDeltaMedianMs": statistics.median(x["candidateMinusBaselineMs"] for x in pairs),
              "order": "baseline1,candidate1,baseline2,candidate2,baseline3,candidate3",
              "metric": "Process OS StartTime UTC to external UIAutomation observation of visible/enabled WorkbenchRoot and normal Close button; 120 ms polling, no render-fence claim.",
              "limits": ["Fresh product data root per launch, but OS file cache/JIT environment not reset; not a cold/warm-cache controlled experiment.",
                         "Screenshot requested only after readiness marker; capture wait is reported separately.",
                         "Same driver/observer and 2 GiB allocation limit, no forced termination or cache flushing.",
                         "Three paired observations under actual concurrent host load do not prove causal speedup/regression or whole-product performance."]}
    (root / "RESULT.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"summary": summary, "pairedDeltaMedianMs": report["pairedDeltaMedianMs"]}))


if __name__ == "__main__":
    main()
