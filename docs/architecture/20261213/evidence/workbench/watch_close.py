"""Run an owned non-input-desktop watch-close case and verify its persisted state.

Build using watch_close.ps1. This script never opens a browser or input desktop,
never kills a process, and creates a fresh case. Only RESULT.json is public.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import sqlite3
import subprocess
import sys
import time


def load(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def query(case):
    path = case / "runtime/Data/pixel-tart.db"
    with sqlite3.connect(path.resolve().as_uri() + "?mode=ro", uri=True, timeout=1) as db:
        db.row_factory = sqlite3.Row
        project = [dict(x) for x in db.execute("SELECT Id FROM Projects")]
        sessions = [dict(x) for x in db.execute("SELECT Id,ProjectId,State,StoppedAtUtc FROM TetherSessions")]
        assets = [dict(x) for x in db.execute("SELECT Id,ProjectId,SessionId,StabilityState,ProcessingState,PreviewState,LastErrorCode FROM TetherAssets")]
        links = [dict(x) for x in db.execute("SELECT TetherAssetId,LibraryId,AssetId,State,SourceContentHash FROM TetherAssetLibraryLinks")]
        operations = [dict(x) for x in db.execute("SELECT State,AttemptCount,SourceId,AssetId FROM CrossModuleOperations")]
        integrity = [x[0] for x in db.execute("PRAGMA integrity_check")]
        foreign = len(list(db.execute("PRAGMA foreign_key_check")))
    if not all(len(x) == 1 for x in [project, sessions, assets, links, operations]):
        raise ValueError("Exactly one committed project/session/asset/link/operation required")
    p, s, a, link, operation = [x[0] for x in [project, sessions, assets, links, operations]]
    if not (p["Id"] == s["ProjectId"] == a["ProjectId"] and s["Id"] == a["SessionId"] and
            a["Id"] == link["TetherAssetId"] == operation["SourceId"] and link["AssetId"] == operation["AssetId"] and
            link["State"] == operation["State"] == a["ProcessingState"] == a["PreviewState"] == "Ready" and
            a["StabilityState"] == "Stable" and a["LastErrorCode"] is None):
        raise ValueError("Receipt/bridge not committed and ready")
    source, watch = case / "sources/ARCH_0001.jpg", case / "watch/ARCH_0002.jpg"
    source_hash = sha(source)
    if source_hash != sha(watch) or link["SourceContentHash"].lower() != source_hash:
        raise ValueError("Source and watch content mismatch")
    container = case / "ArchiveQA.ptlibrary"
    manifest = load(container / "library.manifest.json")
    library_path = (container / manifest["database_relative_path"]).resolve()
    if not library_path.is_relative_to(container.resolve()):
        raise ValueError("Library path outside isolated case")
    with sqlite3.connect(library_path.as_uri() + "?mode=ro", uri=True, timeout=1) as db:
        items = list(db.execute("SELECT AssetId,ContentHash,SourcePath FROM AssetItems"))
        relations = list(db.execute("SELECT ProjectId,AssetId FROM ProjectAssetLinks"))
        library_integrity = [x[0] for x in db.execute("PRAGMA integrity_check")]
        library_foreign = len(list(db.execute("PRAGMA foreign_key_check")))
    if not (len(items) == len(relations) == 1 and items[0][0] == link["AssetId"] == relations[0][1] and
            relations[0][0] == p["Id"] and items[0][1].lower() == source_hash and
            Path(items[0][2]).resolve() == watch.resolve() and manifest["library_id"] == link["LibraryId"]):
        raise ValueError("Committed library asset identity mismatch")
    if integrity != ["ok"] or library_integrity != ["ok"] or foreign or library_foreign:
        raise ValueError("Database integrity or foreign keys failed")
    return {"projectId": p["Id"], "sessionId": s["Id"], "sessionState": s["State"], "stoppedAtUtc": s["StoppedAtUtc"],
            "tetherAssetId": a["Id"], "stability": a["StabilityState"], "processing": a["ProcessingState"],
            "preview": a["PreviewState"], "libraryId": link["LibraryId"], "assetId": link["AssetId"],
            "bridgeState": link["State"], "operationState": operation["State"], "attemptCount": operation["AttemptCount"],
            "sourceSha256": source_hash, "watchSha256": sha(watch), "sourceBytes": source.stat().st_size,
            "mainIntegrity": integrity, "mainForeignKeyViolations": foreign,
            "libraryIntegrity": library_integrity, "libraryForeignKeyViolations": library_foreign,
            "assetCount": len(items), "projectAssetLinkCount": len(relations)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--case", type=Path, required=True)
    parser.add_argument("--product", type=Path, required=True)
    parser.add_argument("--driver", type=Path, required=True)
    args = parser.parse_args()
    case = args.case.resolve()
    if case.exists():
        raise FileExistsError("Use a new isolated case directory")
    env = os.environ.copy()
    env["ARCH_CLOSE_WHILE_WATCHING"] = "1"
    product = args.product.resolve(strict=True)
    if sha(product) != "2d6ada0de7140bcc3d2fea79c1a3b162c44a5096154df49b22747d3a696b6335":
        raise ValueError("Expected RC3 extracted product")
    command = [sys.executable, "-B", str(Path(__file__).with_name("desktop.py")), "--", str(args.driver.resolve(strict=True)), str(case), str(product)]
    runner = subprocess.Popen(command, env=env, creationflags=subprocess.CREATE_NO_WINDOW)
    deadline = time.monotonic() + 180
    before = None
    while runner.poll() is None and time.monotonic() < deadline:
        marker = case / "before-close.private.json"
        if marker.is_file() and before is None:
            try:
                candidate = query(case)
                native = load(marker)
                if candidate["sessionState"] != "Running" or native["runningIndicatorVisible"] is not True or native["stopCommandInvoked"]:
                    raise ValueError("Not watching before close")
                before = candidate
                (case / "before-close-verified.json").write_text(json.dumps(before, indent=2), encoding="utf-8")
            except (OSError, sqlite3.Error, ValueError, KeyError):
                pass  # The source may be visible before the bridge commits.
        time.sleep(.15)
    if runner.poll() is None:
        raise TimeoutError("Owned driver retained; no forced shutdown")
    if runner.returncode or before is None:
        raise RuntimeError("Native watch-close driver did not pass; private artifacts retained")
    after = query(case)
    close_result = load(case / "close-result.json")
    memory = load(case / "memory-result.json")
    launch = load(case / "launch.private.json")
    exit_record = load(case / "exit.private.json")
    checks = {
        "runningBeforeClose": before["sessionState"] == "Running" and before["stoppedAtUtc"] is None,
        "stoppedAfterClose": after["sessionState"] == "Stopped" and bool(after["stoppedAtUtc"]),
        "sameSessionAndAsset": all(before[k] == after[k] for k in ["projectId", "sessionId", "tetherAssetId", "libraryId", "assetId"]),
        "sourceUnchanged": before["sourceSha256"] == after["sourceSha256"] == after["watchSha256"],
        "normalExitSameProcess": exit_record["Id"] == launch["Id"] and exit_record["exited"] is True and exit_record["exitCode"] == 0,
        "noStopOrKill": close_result["stopCommandInvoked"] is False and close_result["forcedKill"] is False,
        "memoryWithin2GiB": memory["samples"] > 0 and not memory["warning"] and memory["peakPrivateBytes"] < memory["limitBytes"],
    }
    result = {"status": "PASS" if all(checks.values()) else "FAIL", "scenario": "Normal shell close with WatchFolder session still Running",
              "checks": checks, "productVersion": launch["version"], "exeSha256": launch["sha256"].lower(),
              "beforeClose": before, "afterClose": after, "normalCloseMs": close_result["normalCloseMs"], "memory": memory,
              "nativeStages": [{"stage": x["stage"], "status": x["status"]} for x in load(case / "RESULTS.private.json")],
              "screenshotSha256": sha(case / "wc-running-before-close.png"),
              "limitations": ["One synthetic 640x480 JPEG and reference-library import; not native RAW decoding or backup transfer under load.",
                              "Waited for Ready receipt and persisted Running session before close; proves active monitoring shutdown, not interruption of a decoder mid-call.",
                              "Concurrent independent QA can affect timing; no isolated CPU/GPU performance claim.",
                              "No browser, input desktop, forced termination, original-user data or overwrite of prior cases."]}
    (case / "RESULT.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": result["status"], "checks": checks, "normalCloseMs": result["normalCloseMs"], "peakPrivateMiB": memory["peakPrivateBytes"] / 2**20}))
    return 0 if all(checks.values()) else 1


if __name__ == "__main__":
    raise SystemExit(main())
