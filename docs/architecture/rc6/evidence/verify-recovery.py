"""Check committed recovery evidence; does not execute or reclassify product tests."""
import json
from pathlib import Path

root = Path(__file__).resolve().parent / "recovery"
tests = json.loads((root / "test-results.json").read_text(encoding="utf-8-sig"))
assert len(tests["tests"]) == tests["counters"]["total"] == 45
assert sum(row["outcome"] == "Passed" for row in tests["tests"]) == 45
required = {"before", "copying", "staged", "verified", "published", "journaled", "recorded", "recovery-crash"}
for name in ("hard-exit-results.json", "release-hard-exit-results.json", "packaged-hard-exit-results.json", "packaged02-hard-exit-results.json", "packaged03-hard-exit-results.json", "packaged04-hard-exit-results.json", "packaged05-hard-exit-results.json", "packaged06-hard-exit-results.json", "packaged07-hard-exit-results.json"):
    data = json.loads((root / name).read_text(encoding="utf-8-sig"))
    assert len(data["cases"]) == 8 and {row["stage"] for row in data["cases"]} == required
    hashes = set()
    for row in data["cases"]:
        result = row["result"]
        assert result["safety"] == "PASS" and all(result["checks"].values())
        assert result["success"] and result["recoveryStatus"] == "Completed"
        assert result["visibleAfter"] == result["completedLedgerEntries"] == 3
        assert result["retryCount"] == (2 if row["stage"] == "recovery-crash" else 1)
        hashes.add(result["coreSha256"])
    assert len(hashes) == 1
    if "coreSHA256" in data:
        assert hashes == {data["coreSHA256"]}
latest = json.loads((root / "pre05-handle-tests.json").read_text(encoding="utf-8-sig"))
assert len(latest["finalTests"]) == 52 and all(row["outcome"] == "Passed" for row in latest["finalTests"])
print("PASS: original 45 and locked-handle 52 regression rows, 9 independent eight-case runs")
