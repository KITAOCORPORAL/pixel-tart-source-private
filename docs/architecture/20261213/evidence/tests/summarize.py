"""Summarize existing TRX evidence only; never execute tests or copy exception text."""
from __future__ import annotations

import argparse
import collections
import csv
import hashlib
import json
import re
from pathlib import Path
import xml.etree.ElementTree as ET


PROJECTS = (
    "PixelTart.DocumentPrototype.Tests", "PixelTart.ModularHarness.Tests",
    "PixelTart.NativeAcceptance", "RAWSelectionAssistant.DpiTests",
    "RAWSelectionAssistant.Tests", "RAWSelectionAssistant.WpfTests",
)
OUTCOMES = ("Passed", "Failed", "NotExecuted")
BASELINE_COMMIT = "53bdddd1f531220d3b9b6f882f3393492fb2c7a4"
INTERMEDIATE_COMMIT = "ab16fd74d93128566253000e1397d5d3b1994b83"
RC2_COMMIT = "206f018b5c84dab741a3e0f9eca7baa62832f2a2"
RC3_COMMIT = "2f2d506b2a826087a6f5076669fa7aeb203a5108"
FULL_RUNS = {"full-final": INTERMEDIATE_COMMIT, "full-rc2": RC2_COMMIT, "full-rc3": RC3_COMMIT}


def public(value):
    text = str(value).replace("\t", " ").replace("\r", " ").replace("\n", " ")
    text = re.sub(r"https?://[^\s\"<>]+", "<url>", text)
    text = re.sub(r"(?:[A-Za-z]:[\\/]|/home/|/Users/)[^\s\"<>]+", "<local-path>", text)
    text = re.sub(r"(?i)(?:bearer\s+|token[=: ]+|password[=: ]+|secret[=: ]+)\S+", "<credential>", text)
    if len(text) > 500:
        text = text[:350] + " <long-name-sha256:" + hashlib.sha256(text.encode()).hexdigest() + ">"
    return "'" + text if text.lstrip().startswith(("=", "+", "-", "@")) else text


def classify(outcome, message, project, run):
    """Evidence labels, not unsupported diagnoses of product root causes."""
    low = message.lower()
    if outcome == "Passed":
        return "passed", "通过"
    if outcome == "NotExecuted":
        if "explicit" in low or "authorized" in low:
            return "skipped-explicit-fixture-gate", "跳过：显式输入或运行条件门禁"
        return "skipped-not-executed", "TRX NotExecuted；未计入通过"
    if "多个 system.windows.application" in low or "more than one system.windows.application" in low:
        return "wpf-application-process-isolation", "同一 AppDomain 创建多个 Application；需要独立进程"
    if "explicit" in low and ("root" in low or "output" in low or "manifest" in low or "household" in low):
        if "manifest" in low or "household" in low:
            return "missing-authorized-input-manifest", "缺显式授权的输入清单或家用测量配置"
        return "missing-explicit-isolated-root", "缺专用隔离输出根；普通全量运行未配置该场景"
    if "directorynotfoundexception" in low and project.endswith("DpiTests"):
        return "missing-dpi-evidence-artifact", "缺 DPI 验收产物；未因此认定 DPI 已通过"
    if "客户端没有所需的特权" in message or "required privilege" in low:
        return "reparse-link-creation-privilege", "测试创建重解析点失败：当前进程缺所需特权"
    if "objectdisposedexception" in low:
        return "object-disposed-exception", "已释放对象异常；是否并发干扰需另证"
    if "ioexception" in low and ("being used by another process" in low or "正由另一进程使用" in low):
        return "file-in-use-io-exception", "文件被其他句柄占用；需核对资源释放及测试隔离"
    if "filenotfoundexception" in low or "directorynotfoundexception" in low:
        return "missing-file-or-prior-phase", "缺文件或前置阶段产物；详见对应测试入口"
    if "nullreferenceexception" in low:
        return "null-reference-exception", "空引用异常；未把缺输入与产品缺陷混为一类"
    if "operationcanceledexception" in low:
        return "operation-canceled-exception", "操作取消异常；red-store/red-planning/red-tether 含旧版等待超时复现"
    if "sequence contains more than one" in low:
        return "ambiguous-single-match", "Single 匹配歧义异常"
    if "sequence contains no" in low:
        return "missing-single-match", "集合单项查找无匹配异常"
    if "argumentnullexception" in low:
        return "argument-null-exception", "参数为空异常"
    if "stringassert" in low or "源码" in message or "text.contains" in low:
        return "source-contract-assertion", "源码字符串/结构合同断言失败；需核对现行产品规范"
    if "internal product-language" in low or "productxamlliterals" in low:
        return "product-language-contract", "产品文案或翻译合同断言失败"
    if "assert." in low or "stringassert" in low:
        return "assertion-failure", "行为、状态、像素或 UI 断言失败；未归因于环境"
    return "other-test-failure", "其他失败；保留为未解决，原始详情仅在本机 TRX"


def read_run(path, root, group, project=None):
    tree = ET.parse(path).getroot()
    definitions = {}
    for node in tree.findall(".//{*}UnitTest"):
        method = node.find("{*}TestMethod")
        if method is not None:
            definitions[node.get("id")] = method.attrib
    rows = []
    for node in tree.findall(".//{*}UnitTestResult"):
        definition = definitions.get(node.get("testId"))
        if definition is None:
            raise ValueError(f"Missing TestMethod in {path.name}")
        actual_project = project or definition["className"].rsplit(".", 1)[0]
        if actual_project not in PROJECTS:
            raise ValueError("Unexpected test project")
        outcome = node.get("outcome", "Unknown")
        if outcome not in OUTCOMES:
            raise ValueError(f"Unaccounted outcome {outcome}")
        message = node.findtext(".//{*}Message", "")
        category, reason = classify(outcome, message, actual_project, group)
        rows.append({
            "project": actual_project, "class": definition["className"],
            "method": definition["name"], "row_name": node.get("testName", ""),
            "outcome": outcome, "category": category, "reason": reason,
            "run": group, "source": path.relative_to(root).as_posix(),
        })
    if not rows:
        raise ValueError("Empty run cannot be treated as pass")
    counters = tree.find(".//{*}ResultSummary/{*}Counters")
    if counters is not None and int(counters.get("total", "-1")) != len(rows):
        raise ValueError("TRX counters disagree with UnitTestResult row count")
    return rows


def key(row):
    return tuple(row[field] for field in ("project", "class", "method", "row_name"))


def counts(rows):
    counter = collections.Counter(row["outcome"] for row in rows)
    return {"total": len(rows), **{outcome: counter[outcome] for outcome in OUTCOMES}}


def write_tsv(path, fields, rows):
    with path.open("w", encoding="utf-8", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=fields, delimiter="\t", lineterminator="\n")
        writer.writeheader()
        for row in rows:
            writer.writerow({field: public(row.get(field, "")) for field in fields})


def pair_multiset(left, right):
    """Keep repeated data rows; do not identify two equal display names by order."""
    left, right = list(left), list(right)
    pairs = []
    for outcome in OUTCOMES:
        while any(row["outcome"] == outcome for row in left) and any(row["outcome"] == outcome for row in right):
            old = next(row for row in left if row["outcome"] == outcome)
            new = next(row for row in right if row["outcome"] == outcome)
            left.remove(old); right.remove(new); pairs.append((old, new))
    while left or right:
        pairs.append((left.pop(0) if left else None, right.pop(0) if right else None))
    return pairs


def grouped(rows):
    result = collections.defaultdict(list)
    for row in rows:
        result[key(row)].append(row)
    return result


def transition_report(left_rows, right_rows):
    left, right = grouped(left_rows), grouped(right_rows)
    transitions = collections.Counter()
    changes = []
    for identity in sorted(set(left) | set(right)):
        for old, new in pair_multiset(left[identity], right[identity]):
            before = old["outcome"] if old else "Absent"
            after = new["outcome"] if new else "Absent"
            transitions[before + "->" + after] += 1
            if before != after:
                changes.append(dict(zip(("project", "class", "method", "row_name"), map(public, identity))) |
                               {"before": before, "after": after})
    return {"transitions": dict(sorted(transitions.items())), "changes": changes}


def extra_report(rows, candidate):
    passed = {key(row) for row in rows if row["outcome"] == "Passed"}
    failed = {key(row) for row in candidate if row["outcome"] == "Failed"}
    recovered = sorted(passed & failed)
    return {
        "total": counts(rows),
        "per_class": {name: counts([row for row in rows if row["class"].rsplit(".", 1)[-1] == name])
                      for name in sorted({row["class"].rsplit(".", 1)[-1] for row in rows})},
        "failure_categories": dict(collections.Counter(row["category"] for row in rows if row["outcome"] == "Failed")),
        "full_failed_but_extra_passed": {"distinct_keys": len(recovered),
                                          "tests": [dict(zip(("project", "class", "method", "row_name"), map(public, identity)))
                                                    for identity in recovered]},
    }


def supplement_source(group):
    """Version labels from the recorded run plan; never infer a binary SHA from TRX."""
    if group == "rc3-core-repeat" or group == "library-check" or group.startswith("extra-rc3/") or group in {"mask-recheck4", "mask-recheck5", "mask-recheck6"}:
        return "RC3 " + RC3_COMMIT
    if group == "rc2-core-repeat" or group.startswith("extra-rc2/") or group in {"mask-recheck1", "mask-recheck2", "mask-recheck3"}:
        return "RC2 " + RC2_COMMIT
    if group == "core-repeat" or group.startswith("extra/"):
        return "ab16fd74 " + INTERMEDIATE_COMMIT
    return "见该专项构建来源；不由TRX推断提交"


def mask_timing_report(root):
    """Export only bounded known numeric fields; do not copy arbitrary local JSON."""
    samples = []
    for run in (4, 5, 6):
        for name in ("COMPLEX_OVERLAY.json", "SCHEDULER.json"):
            path = root / "mask-samples" / ("run" + str(run)) / name
            if not path.is_file():
                continue
            data = json.loads(path.read_text(encoding="utf-8-sig"))
            sample = {"run": run, "kind": name.removesuffix(".json"),
                      "source": path.relative_to(root).as_posix(),
                      "sha256": hashlib.sha256(path.read_bytes()).hexdigest()}
            for field in ("sourceWidth", "sourceHeight", "strokes", "points", "firstFrameMs", "duringFrames", "total", "last", "maxConcurrency"):
                if field in data:
                    value = data[field]
                    if not isinstance(value, (int, float)) or isinstance(value, bool) or not (0 <= value < 1e12):
                        raise ValueError("Invalid bounded mask timing field")
                    sample[field] = value
            if "firstFrameMs" not in sample:
                raise ValueError("Missing mask first-frame timing")
            sample["firstFrameBudgetMs"] = 1000
            sample["firstFrameWithinBudget"] = sample["firstFrameMs"] < 1000
            samples.append(sample)
    return {"source_commit": RC3_COMMIT, "samples": samples,
            "scope": "RC3独立测试的实际已编译蒙版采样器与180ms调度工作器；连续输入测试，不是物理笔或桌面交互测量。",
            "limitation": "独立耗时与普通全量首帧预算失败并列；不覆盖全量FAIL，不证明所有资源竞争下低于1000ms。"}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--artifacts", required=True, type=Path)
    parser.add_argument("--output", type=Path, default=Path(__file__).resolve().parent)
    parser.add_argument("--candidate-run", default="full-rc3", choices=tuple(FULL_RUNS))
    parser.add_argument("--candidate-commit", help="源码来源由构建证据提供；默认匹配本轮 full-final/full-rc2/full-rc3 固定提交")
    parser.add_argument("--precheck", action="store_true", help="只解析已存在的TRX并报告缺项，不写任何结果文件；允许完整运行尚未结束")
    args = parser.parse_args()
    root = args.artifacts.resolve()
    output = args.output.resolve()
    candidate_commit = args.candidate_commit or FULL_RUNS[args.candidate_run]
    if not re.fullmatch(r"[0-9a-f]{40}", candidate_commit):
        parser.error("--candidate-commit must be a full lowercase Git commit SHA")
    sources = []
    runs = {}
    missing = []
    full_phases = {"baseline": BASELINE_COMMIT}
    selected_index = list(FULL_RUNS).index(args.candidate_run)
    phase_by_run = {}
    for index, (name, commit) in enumerate(FULL_RUNS.items()):
        if index > selected_index:
            break
        phase = "candidate" if name == args.candidate_run else ("intermediate" if name == "full-final" else "rc2")
        phase_by_run[name] = phase
        full_phases[phase] = candidate_commit if phase == "candidate" else commit

    def add(path, group, project=None):
        if not path.is_file():
            if args.precheck:
                missing.append(path.relative_to(root).as_posix())
                return
            raise FileNotFoundError(f"Required evidence missing: {path.name}")
        rows = read_run(path, root, group, project)
        runs.setdefault(group, []).extend(rows)
        sources.append({"path": path.relative_to(root).as_posix(), "group": group,
                        "sha256": hashlib.sha256(path.read_bytes()).hexdigest(), **counts(rows)})

    for project in PROJECTS:
        base = "full-base-wpf-resume" if project.endswith("WpfTests") else "full-base"
        add(root / base / project / "run.trx", "baseline", project)
        for run_name, phase in phase_by_run.items():
            add(root / run_name / project / "run.trx", phase, project)
    for folder in ("core-repeat", "rc2-core-repeat", "rc3-core-repeat", "package-base", "library-check", "green-*", "red-*", "schedule-recheck*", "mask-recheck*"):
        for path in sorted(root.glob(folder + "/*/run.trx")):
            add(path, path.relative_to(root).parts[0], path.parent.name)
    for extra_root in ("extra", "extra-rc2", "extra-rc3"):
        for path in sorted(root.glob(extra_root + "/*/pass*/run.trx")):
            add(path, "/".join(path.relative_to(root).parts[:3]), "RAWSelectionAssistant.WpfTests")
    if args.precheck:
        print(json.dumps({"mode": "read-only-precheck", "candidate_run": args.candidate_run,
                          "candidate_commit": candidate_commit, "complete": not missing,
                          "required_missing": missing, "parsed_trx": len(sources),
                          "runs": {name: counts(rows) for name, rows in runs.items()}}, ensure_ascii=False))
        return
    baseline = runs["baseline"]
    candidate = runs["candidate"]
    intermediate = runs.get("intermediate", [])
    middle = grouped(intermediate)
    rc2 = runs.get("rc2", [])
    rc2_grouped = grouped(rc2)
    before = collections.defaultdict(list)
    after = collections.defaultdict(list)
    independent = collections.defaultdict(list)
    for row in baseline:
        before[key(row)].append(row)
    for row in candidate:
        after[key(row)].append(row)
    for group, rows in runs.items():
        if group not in full_phases:
            for row in rows:
                independent[key(row)].append(row)
    comparison = []
    transitions = collections.Counter()
    duplicates = []
    for identity in sorted(set(before) | set(after)):
        left, right = list(before[identity]), list(after[identity])
        multiplicity = max(len(left), len(right))
        if multiplicity > 1:
            duplicates.append(dict(zip(("project", "class", "method", "row_name"), map(public, identity))) |
                              {"baseline_count": len(left), "candidate_count": len(right),
                               "limitation": "同名数据行无稳定逐项ID；按 outcome 多重集合保留相同结果后匹配剩余，不推断具体参数身份"})
        pairs = pair_multiset(left, right)
        for occurrence, (old, new) in enumerate(pairs, 1):
            old_outcome = old["outcome"] if old else "Absent"
            new_outcome = new["outcome"] if new else "Absent"
            transition = old_outcome + "->" + new_outcome
            transitions[transition] += 1
            more = independent[identity]
            result = dict(zip(("project", "class", "method", "row_name"), identity))
            result.update({"occurrence": occurrence, "multiplicity": multiplicity,
                           "baseline": old_outcome, "candidate": new_outcome, "transition": transition,
                           "intermediate_outcomes": " | ".join(row["outcome"] for row in middle[identity]) or "Absent",
                           "rc2_outcomes": " | ".join(row["outcome"] for row in rc2_grouped[identity]) or "Absent",
                           "candidate_category": new["category"] if new else "absent",
                           "candidate_reason": new["reason"] if new else "未在新版全量清单出现",
                           "supplement": " | ".join(row["run"] + ":" + row["outcome"] for row in more)})
            comparison.append(result)
    raw_rows = [row for rows in runs.values() for row in rows]
    failures = [row for row in raw_rows if row["outcome"] != "Passed"]
    extra_rows = [row for group, rows in runs.items() if group.startswith("extra/") for row in rows]
    rc2_extra_rows = [row for group, rows in runs.items() if group.startswith("extra-rc2/") for row in rows]
    rc3_extra_rows = [row for group, rows in runs.items() if group.startswith("extra-rc3/") for row in rows]
    legacy_extra = extra_report(extra_rows, intermediate if intermediate else candidate)
    rc2_extra = extra_report(rc2_extra_rows, rc2 if rc2 else (candidate if args.candidate_run == "full-rc2" else []))
    rc3_extra = extra_report(rc3_extra_rows, candidate if args.candidate_run == "full-rc3" else [])
    candidate_extra = {"full-final": legacy_extra, "full-rc2": rc2_extra, "full-rc3": rc3_extra}[args.candidate_run]
    failure_classes = {phase: dict(collections.Counter(row["category"] for row in runs[phase] if row["outcome"] == "Failed"))
                       for phase in full_phases}
    phase_names = list(full_phases)
    summary = {
        "baseline_source_commit": BASELINE_COMMIT,
        "intermediate_source_commit": INTERMEDIATE_COMMIT if intermediate else None,
        "candidate_source_commit": candidate_commit,
        "candidate_run": args.candidate_run,
        "full_stage_commits": full_phases,
        "full_stage_totals": {phase: counts(runs[phase]) for phase in full_phases},
        "stage_transitions": {left + "->" + right: transition_report(runs[left], runs[right])
                              for left, right in zip(phase_names, phase_names[1:])},
        "baseline_to_intermediate": transition_report(baseline, intermediate) if intermediate else None,
        "scope": "现存TRX逐行汇总；并非新执行测试。基线WPF采用保存二进制续跑，full-final为ab16fd74阶段、full-rc2为206f018b阶段、默认full-rc3为主候选；独立补验按运行根保留，不跨版本替换。",
        "privacy": "不输出异常原文、堆栈、机器名、账户或绝对路径；TSV单元格防公式，源TRX仅留本机。",
        "baseline": counts(baseline), "intermediate": counts(intermediate), "rc2": counts(rc2), "candidate": counts(candidate),
        "per_project": {project: {phase: counts([row for row in runs[phase] if row["project"] == project])
                                  for phase in full_phases} for project in PROJECTS},
        "intermediate_to_candidate": transition_report(intermediate, candidate) if intermediate else None,
        "transitions": dict(sorted(transitions.items())),
        "changes": [{field: public(row[field]) for field in ("project", "class", "method", "row_name", "baseline", "candidate", "transition", "supplement")}
                    for row in comparison if row["baseline"] != row["candidate"]],
        "duplicate_row_names": duplicates,
        "failure_categories": failure_classes,
        "supplement_runs": {group: counts(rows) for group, rows in runs.items() if group not in full_phases},
        "supplement_source_stages": {group: supplement_source(group) for group in runs if group not in full_phases},
        "extra_runs": {"extra_ab16fd74": legacy_extra, "extra_rc2": rc2_extra, "extra_rc3": rc3_extra},
        "extra_total": candidate_extra["total"],
        "extra_per_class": candidate_extra["per_class"],
        "full_failed_but_extra_passed": candidate_extra["full_failed_but_extra_passed"],
        "independent_failures": candidate_extra["failure_categories"],
        "evidence_files": sources,
        "mask_timing_evidence": mask_timing_report(root),
        "limitations": [
            "独立通过与全量失败并列，不能改写全量结果；不得把不同运行简单相加宣称全仓通过。",
            "每套extra只与对应全量版本比较；默认RC3恢复数仅使用extra-rc3，不用旧版通过冒充新版复测。",
            "extra/isolated.ps1显式排除需实际授权样本的大图/自然图测试，未覆盖不等于通过。",
            "NotExecuted保留为跳过；未执行门禁不代表功能缺失，也不代表验收通过。",
            "运行二进制来源依赖上层构建/交接证据；TRX内容哈希验证记录完整性，不独立证明源码归属。",
            "失败分类只依据错误的最小结构特征，不替代产品根因定位。",
        ],
    }
    output.mkdir(parents=True, exist_ok=True)
    (output / "summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    (output / "mask-timings.json").write_text(json.dumps(summary["mask_timing_evidence"], ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    write_tsv(output / "all.tsv", ["project", "class", "method", "row_name", "occurrence", "multiplicity", "baseline", "intermediate_outcomes", "rc2_outcomes", "candidate", "transition", "candidate_category", "candidate_reason", "supplement"], comparison)
    write_tsv(output / "failures.tsv", ["run", "project", "class", "method", "row_name", "outcome", "category", "reason", "source"], failures)
    print(json.dumps({"baseline": summary["baseline"], "candidate": summary["candidate"],
                      "transitions": summary["transitions"], "extra": summary["extra_total"],
                      "full_failed_but_extra_passed": candidate_extra["full_failed_but_extra_passed"]["distinct_keys"],
                      "comparison_rows": len(comparison), "nonpass_rows_all_runs": len(failures)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
