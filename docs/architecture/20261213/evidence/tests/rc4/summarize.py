"""Read existing TRX evidence; write a new RC4 comparison without executing tests."""
from __future__ import annotations

import argparse
import collections
import hashlib
import importlib.util
import json
import re
import sys
from pathlib import Path
import xml.etree.ElementTree as ET

sys.dont_write_bytecode = True
HELPER = Path(__file__).resolve().parent.parent / "summarize.py"
spec = importlib.util.spec_from_file_location("guangjing_existing_trx", HELPER)
legacy = importlib.util.module_from_spec(spec)
assert spec and spec.loader
spec.loader.exec_module(legacy)
RC3_COMMIT = legacy.RC3_COMMIT


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def compare(left_rows, right_rows, supplements):
    left, right = legacy.grouped(left_rows), legacy.grouped(right_rows)
    extra = legacy.grouped(supplements)
    result, duplicate_names = [], []
    for identity in sorted(set(left) | set(right)):
        multiplicity = max(len(left[identity]), len(right[identity]))
        if multiplicity > 1:
            duplicate_names.append(dict(zip(("project", "class", "method", "row_name"), map(legacy.public, identity))) |
                                   {"reference_count": len(left[identity]), "candidate_count": len(right[identity])})
        for occurrence, (old, new) in enumerate(legacy.pair_multiset(left[identity], right[identity]), 1):
            before = old["outcome"] if old else "Absent"
            after = new["outcome"] if new else "Absent"
            result.append(dict(zip(("project", "class", "method", "row_name"), identity)) |
                          {"occurrence": occurrence, "multiplicity": multiplicity,
                           "reference": before, "candidate": after, "transition": before + "->" + after,
                           "candidate_category": new["category"] if new else "absent",
                           "candidate_reason": new["reason"] if new else "未在候选全量记录出现",
                           "supplement": " | ".join(x["run"] + ":" + x["outcome"] for x in extra[identity])})
    return result, duplicate_names


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--artifacts", required=True, type=Path)
    parser.add_argument("--candidate-run", default="full-rc4", choices=("full-rc4", "full-rc3"))
    parser.add_argument("--candidate-commit", required=True)
    parser.add_argument("--output", type=Path, help="Must not already exist. Required except with --precheck.")
    parser.add_argument("--precheck", action="store_true", help="Read existing files and list missing; never write reports.")
    parser.add_argument("--selfcheck-against", type=Path, help="Only with full-rc3; compare to the existing RC3 summary.")
    parser.add_argument("--red-shot-commit", help="Optional verified old binary source for red-shot; not inferred from TRX.")
    args = parser.parse_args()
    for value in (args.candidate_commit, args.red_shot_commit):
        if value is not None and not re.fullmatch(r"[0-9a-f]{40}", value):
            parser.error("Commit identifiers must be full lowercase Git SHA values")
    if args.candidate_run == "full-rc3" and args.candidate_commit != RC3_COMMIT:
        parser.error("RC3 self-check must use the recorded RC3 source")
    if args.selfcheck_against and args.candidate_run != "full-rc3":
        parser.error("Self-check cannot label a full-rc4 run as RC3")
    if not args.precheck and args.output is None:
        parser.error("--output is required")
    if not args.precheck and args.output.exists():
        raise FileExistsError("Report output already exists; choose a fresh directory")
    root = args.artifacts.resolve()
    runs, sources, missing = {}, [], []
    used = set()

    def add(path, group, project, required=False):
        if not path.is_file():
            if required:
                missing.append(path.relative_to(root).as_posix())
            return
        relative = path.relative_to(root).as_posix()
        if relative in used:
            # RC3 self-check candidate deliberately aliases the RC3 reference.
            raise ValueError("An input TRX was added twice")
        rows = legacy.read_run(path, root, group, project)
        # A partial or contradictory result must not become a completed full-run total.
        counter = ET.parse(path).getroot().find(".//{*}ResultSummary/{*}Counters")
        if counter is None:
            raise ValueError("Missing TRX summary counters")
        observed = legacy.counts(rows)
        for field, expected in (("total", observed["total"]), ("passed", observed["Passed"]),
                                ("failed", observed["Failed"]), ("executed", observed["Passed"] + observed["Failed"])):
            if int(counter.get(field, "-1")) != expected:
                raise ValueError("TRX per-outcome counters disagree with results")
        # MSTest writes notExecuted=0 even when total-executed and result nodes
        # contain skips. The result nodes and total/executed arithmetic are authoritative.
        if int(counter.get("notExecuted", "0")) not in (0, observed["NotExecuted"]):
            raise ValueError("Unexpected explicit notExecuted counter")
        if any(int(counter.get(field, "0")) for field in ("error", "timeout", "aborted", "inProgress", "pending")):
            raise ValueError("Incomplete or unaccounted TRX execution counters")
        runs.setdefault(group, []).extend(rows)
        sources.append({"path": relative, "group": group, "sha256": sha(path), **legacy.counts(rows),
                        "trx_notExecuted_counter": int(counter.get("notExecuted", "0")),
                        "skip_count_basis": "UnitTestResult NotExecuted; total minus executed checked"})
        used.add(relative)

    for project in legacy.PROJECTS:
        base = "full-base-wpf-resume" if project.endswith("WpfTests") else "full-base"
        add(root / base / project / "run.trx", "baseline", project, True)
        add(root / "full-rc3" / project / "run.trx", "rc3", project, True)
        if args.candidate_run != "full-rc3":
            add(root / args.candidate_run / project / "run.trx", "candidate", project, True)
    if args.candidate_run == "full-rc3" and "rc3" in runs:
        runs["candidate"] = runs["rc3"]

    # Keep every existing supplementary run separate; no passing rerun replaces a full failure.
    patterns = (
        "core-repeat/*/run.trx", "rc2-core-repeat/*/run.trx", "rc3-core-repeat/*/run.trx", "rc4-core-repeat/*/run.trx",
        "package-base/*/run.trx", "library-check/*/run.trx", "green-*/*/run.trx", "red-*/*/run.trx",
        "schedule-recheck*/*/run.trx", "mask-recheck*/*/run.trx",
        "extra/*/pass*/run.trx", "extra-rc2/*/pass*/run.trx", "extra-rc3/*/pass*/run.trx", "extra-rc4/*/pass*/run.trx",
    )
    for pattern in patterns:
        for path in sorted(root.glob(pattern)):
            if path.relative_to(root).as_posix() in used:
                continue
            parts = path.relative_to(root).parts
            group = "/".join(parts[:3]) if parts[0].startswith("extra") else parts[0]
            project = "RAWSelectionAssistant.WpfTests" if parts[0].startswith("extra") else path.parent.name
            add(path, group, project)

    if args.precheck:
        print(json.dumps({"mode": "read-only-precheck", "candidate_run": args.candidate_run,
                          "candidate_commit": args.candidate_commit, "complete": not missing,
                          "required_missing": missing, "parsed_trx": len(sources),
                          "available_runs": {name: legacy.counts(rows) for name, rows in runs.items()}}, ensure_ascii=False))
        return
    if missing:
        raise FileNotFoundError("Required full-run TRX missing: " + ", ".join(missing))
    baseline, rc3, candidate = runs["baseline"], runs["rc3"], runs["candidate"]
    supplements = [row for name, rows in runs.items() if name not in {"baseline", "rc3", "candidate"} for row in rows]
    base_rows, base_duplicates = compare(baseline, candidate, supplements)
    rc3_rows, rc3_duplicates = compare(rc3, candidate, supplements)
    base_transition = legacy.transition_report(baseline, candidate)
    rc3_transition = legacy.transition_report(rc3, candidate)
    selfcheck = None
    if args.selfcheck_against:
        known = json.loads(args.selfcheck_against.read_text(encoding="utf-8-sig"))
        assert known["candidate_source_commit"] == RC3_COMMIT
        assert known["baseline"] == legacy.counts(baseline)
        assert known["candidate"] == legacy.counts(candidate)
        assert known["transitions"] == base_transition["transitions"]
        assert {k: v for k, v in rc3_transition["transitions"].items() if k.split("->")[0] != k.split("->")[1]} == {}
        selfcheck = {"status": "PASS", "source": "../summary.json", "sha256": sha(args.selfcheck_against),
                     "checks": ["recorded RC3 source", "baseline totals", "RC3 totals", "baseline transitions", "RC3 self identity"]}

    def supplement_origin(name):
        if name == "green-shot":
            return "提交 fa749e6e 前的镜头修复初稿，49项，仅阶段验证"
        if name in {"green-shot-final", "red-count"}:
            return "fa749e6e49d1571614121e44e917e9f4d3ddaa9f"
        if name == "red-shot":
            return args.red_shot_commit or "旧版来源待专项构建回执，不从TRX推断"
        if name.startswith("extra-rc4/") or name in {"rc4-core-repeat", "green-count", "mask-recheck7", "mask-recheck8", "mask-recheck9"}:
            return "RC4 candidate source supplied by caller: " + args.candidate_commit if args.candidate_run == "full-rc4" else "RC4补验来源另核"
        return legacy.supplement_source(name)

    nonpass = [row for name, rows in runs.items() if not (args.candidate_run == "full-rc3" and name == "candidate")
               for row in rows if row["outcome"] != "Passed"]
    summary = {
        "mode": "rc3-selfcheck" if args.candidate_run == "full-rc3" else "rc4-evidence-summary",
        "candidate_run": args.candidate_run, "candidate_source_commit": args.candidate_commit,
        "baseline_source_commit": legacy.BASELINE_COMMIT, "rc3_source_commit": RC3_COMMIT,
        "baseline": legacy.counts(baseline), "rc3": legacy.counts(rc3), "candidate": legacy.counts(candidate),
        "per_project": {project: {name: legacy.counts([r for r in rows if r["project"] == project])
                                  for name, rows in (("baseline", baseline), ("rc3", rc3), ("candidate", candidate))}
                        for project in legacy.PROJECTS},
        "baseline_to_candidate": base_transition, "rc3_to_candidate": rc3_transition,
        "duplicate_row_names": {"baseline_comparison": base_duplicates, "rc3_comparison": rc3_duplicates},
        "failure_categories": {name: dict(collections.Counter(r["category"] for r in rows if r["outcome"] == "Failed"))
                               for name, rows in (("baseline", baseline), ("rc3", rc3), ("candidate", candidate))},
        "supplement_runs": {name: legacy.counts(rows) for name, rows in runs.items() if name not in {"baseline", "rc3", "candidate"}},
        "supplement_source_stages": {name: supplement_origin(name) for name in runs if name not in {"baseline", "rc3", "candidate"}},
        "shot_supplements": {name: {"available": name in runs, "counts": legacy.counts(runs.get(name, [])),
                                    "source": supplement_origin(name)} for name in ("red-shot", "green-shot", "green-shot-final", "red-count", "green-count")},
        "evidence_files": sources,
        "parser": {"path": "../summarize.py", "sha256": sha(HELPER)},
        "selfcheck": selfcheck,
        "limitations": ["本脚本仅读取已存在TRX，不执行测试；源码由构建回执/显式参数核对，不从TRX推断。",
                        "六工程缺任一文件、空运行、未知outcome、TRX总数不符即拒绝正式报告。",
                        "全量FAIL与独立PASS并列；不跨版本覆盖，也不合并全部运行宣称全仓通过。",
                        "同名数据行按outcome多重集合配对，保留出现次数，不猜具体参数身份。",
                        "失败分类只依最小错误结构，不证明根因；异常原文/路径/密钥不导出。"],
    }
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    (output / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    comparison_fields = ["project", "class", "method", "row_name", "occurrence", "multiplicity", "reference", "candidate", "transition", "candidate_category", "candidate_reason", "supplement"]
    legacy.write_tsv(output / "vs-baseline.tsv", comparison_fields, base_rows)
    legacy.write_tsv(output / "vs-rc3.tsv", comparison_fields, rc3_rows)
    raw_fields = ["run", "project", "class", "method", "row_name", "outcome", "category", "reason", "source"]
    legacy.write_tsv(output / "candidate.tsv", raw_fields, candidate)
    legacy.write_tsv(output / "failures.tsv", raw_fields, nonpass)
    legacy.write_tsv(output / "candidate-failures.tsv", raw_fields, [r for r in candidate if r["outcome"] != "Passed"])
    legacy.write_tsv(output / "supplements.tsv", raw_fields, supplements)
    print(json.dumps({"mode": summary["mode"], "baseline": summary["baseline"], "rc3": summary["rc3"],
                      "candidate": summary["candidate"], "baseline_transitions": base_transition["transitions"],
                      "rc3_transitions": rc3_transition["transitions"], "selfcheck": selfcheck}, ensure_ascii=False))


if __name__ == "__main__":
    main()
