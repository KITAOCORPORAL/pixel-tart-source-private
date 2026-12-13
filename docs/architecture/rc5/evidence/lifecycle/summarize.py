"""Summarize existing lifecycle runs without copying machine paths or raw TRX logs."""
import hashlib
import json
import sys
from pathlib import Path
from xml.etree import ElementTree as ET

runtime = Path(sys.argv[1])
core = runtime / "test-build/bin/RAWSelectionAssistant.Tests/release/RAWSelectionAssistant.Tests.dll"
wpf = Path(sys.argv[2])
ns = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
records = []
for folder, assembly in [("regression01", core), ("recovery01", core), ("wpf01", wpf)]:
    trx = runtime / folder / "run.trx"
    tree = ET.parse(trx)
    results = tree.findall(".//t:UnitTestResult", ns)
    counts = {}
    for row in results:
        counts[row.get("outcome")] = counts.get(row.get("outcome"), 0) + 1
    records.append({"run": folder, "assemblySha256": hashlib.sha256(assembly.read_bytes()).hexdigest(), "trxSha256": hashlib.sha256(trx.read_bytes()).hexdigest(), "counts": counts, "tests": [{"name": r.get("testName"), "outcome": r.get("outcome")} for r in results]})
out = {"scope": "regression01 built from shared checkout including scheduler change; WPF uses existing independent release assembly, no final ordinary package claim.", "runs": records, "knownFailure": "SourceAndDestinationReparsePointsAreRejectedWithoutFollowingThem: CreateSymbolicLink failed because the current account lacks the required Windows privilege; preserved as Failed, no privilege escalation or weakened assertion.", "officialReference": {"url": "https://learn.microsoft.com/en-us/dotnet/api/system.threading.timer.disposeasync", "downloadSha256": hashlib.sha256((runtime / "timer-disposeasync.html").read_bytes()).hexdigest()}}
Path(__file__).with_name("regression.json").write_text(json.dumps(out, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
print([r["counts"] for r in records])
