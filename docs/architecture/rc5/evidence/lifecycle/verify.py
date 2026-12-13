"""Check lifecycle records; expected original failure remains a recorded product failure."""
import json
from pathlib import Path

root = Path(__file__).resolve().parent
def load(name):
    return json.loads((root / (name + ".json")).read_text(encoding="utf-8-sig"))

before, after, tasks, planning, regression = [load(n) for n in ["reminder-before", "reminder-after", "tasks", "planning", "regression"]]
checks = {
    "original scheduler failure reproduced": before["stopCompletedBeforeWork"] and before["disposeCompletedBeforeWork"] and before["workExceptionAfterRelease"] == "ObjectDisposedException" and not before["expectedSafetyPass"],
    "fixed scheduler drains": not after["stopCompletedBeforeWork"] and not after["disposeCompletedBeforeWork"] and after["workExceptionAfterRelease"] is None and after["expectedSafetyPass"],
    "different measured binaries": before["coreSha256"] != after["coreSha256"],
    "cancel request is not completion": tasks["cancellationWasOnlyRequest"] and tasks["cancelReturnedState"] == "Cancelling",
    "explicit task drain reaches cancelled": tasks["tokenObserved"] and tasks["finalState"] == "Cancelled",
    "interrupted record and checkpoint survive reopen": tasks["reopenedState"] == "Interrupted" and tasks["checkpointRetained"],
    "no global engine shutdown was hidden": not tasks["engineHasShutdown"],
    "planning saved bytes preserved on failure": planning["saveFailureObserved"] and planning["oldBytesPreserved"],
    "durable planning draft retries": planning["draftReopened"] and planning["retrySaved"] and planning["draftCleared"] and planning["remainingTmp"] == 0,
    "100 regression passed": regression["runs"][0]["counts"] == {"Passed": 100},
    "recovery failure retained": regression["runs"][1]["counts"] == {"Passed": 18, "Failed": 1},
    "five existing WPF cases passed": regression["runs"][2]["counts"] == {"Passed": 5},
}
result = {"scope": "Recorded evidence consistency, not ordinary desktop release acceptance.", "checks": checks, "passed": sum(checks.values()), "failed": len(checks) - sum(checks.values())}
(root / "verified.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
print(f"Evidence checks: {result['passed']} passed, {result['failed']} failed")
if result["failed"]:
    raise SystemExit(1)
