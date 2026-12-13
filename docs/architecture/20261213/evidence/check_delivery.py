"""Offline consistency gate for committed RC3 delivery evidence, never launches software.

Run: python -B docs/architecture/20261213/evidence/check_delivery.py [--zip PACKAGE]
Missing optional screenshots/ZIP are explicitly UNVERIFIED. Use --require-screenshots
and --require-zip to make either omission an error. JSON stdout is safe to archive.
Only the selected evidence root and optional explicitly named ZIP are read.
"""
from __future__ import annotations

import argparse
import collections
import csv
import hashlib
import json
import math
from pathlib import Path, PurePosixPath
import re
import sys
import zipfile


COMMIT = "2f2d506b2a826087a6f5076669fa7aeb203a5108"
VERSION = "2.3.0+" + COMMIT
OUTPUTS = {"approved-control", "current-main", "first", "second", "a-control", "reopen-main"}
REQUIRED_SCREENS = {"01-workbench.png", "07b-develop.png", "07d-library.png"}


def sha(path):
    with path.open("rb") as handle:
        return hashlib.file_digest(handle, "sha256").hexdigest()


def valid_sha(value):
    return isinstance(value, str) and re.fullmatch("[0-9a-f]{64}", value) is not None


def safe_relative(name):
    return isinstance(name, str) and "\\" not in name and not PurePosixPath(name).is_absolute() and all(
        part not in ("", ".", "..") and ":" not in part for part in name.split("/"))


def result_counts(passed, failed=0, skipped=0):
    return {"total": passed + failed + skipped, "Passed": passed, "Failed": failed, "NotExecuted": skipped}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--evidence", type=Path, default=Path(__file__).resolve().parent)
    parser.add_argument("--zip", dest="zip_path", type=Path)
    parser.add_argument("--require-screenshots", action="store_true")
    parser.add_argument("--artifacts", type=Path, help="Local root containing the original private workbench/rc3/07d-library.png")
    parser.add_argument("--require-zip", action="store_true")
    args = parser.parse_args()
    root = args.evidence.resolve()
    checks = []

    def check(name, condition, note=None):
        entry = {"check": name, "status": "PASS" if condition else "FAIL"}
        if note:
            entry["note"] = note
        checks.append(entry)

    def optional(name, required):
        checks.append({"check": name, "status": "FAIL" if required else "UNVERIFIED",
                       "note": "Optional artifact absent; no hash validation claimed."})

    def load(name):
        if not safe_relative(name):
            raise ValueError("Invalid fixed evidence name")
        path = root / name
        if path.is_symlink() or not path.is_file() or not path.resolve().is_relative_to(root):
            raise ValueError("Missing or unsafe required evidence: " + name)
        return json.loads(path.read_text(encoding="utf-8-sig"))

    try:
        package = load("rc3-package.json")
        shortcut = load("rc3-shortcut.json")
        workbench = load("workbench/verified.json")
        measure = load("rc3-MEASUREMENT.json")
        delivery = load("rc3-DELIVERY.json")
        baseline = load("before01-DELIVERY.json")
        tests = load("tests/summary.json")
        retry = load("retry/RESULT.json")
        watch_close = load("workbench/watch-close-result.json")
        stress = load("stress/RESULT.json")
        check("package_source_count_and_integrity_receipt", package["productSource"] == COMMIT and
              package["filesChecked"] == 853 and package["extractedFileHashesEqual"] is True and
              valid_sha(package["sha256"]) and package["bytes"] > 0 and package["uncompressedBytes"] > 0)
        executables = package["executables"]
        check("two_packaged_executable_hashes", set(executables) == {
            "GuangJing-x64/KitaoPhotoSelector.exe", "service/PixelTart.SelectionApi.Server.exe"} and
            all(valid_sha(value) for value in executables.values()))
        check("shortcut_real_product_and_reuse", shortcut["productVersion"] == VERSION and
              shortcut["reuseConfirmed"] is True and shortcut["observedPhotoPage"] is True and shortcut["filmstripRows"] == 2)
        check("shortcut_selection_does_not_confuse_manual_A_with_customer_B", shortcut["manualChecked"] == "A" and
              shortcut["customerBadgeOnA"] is False and shortcut["customerBadgeOnB"] is True and shortcut["activeFilmstripRow"] == "B")
        check("shortcut_exit_receipt", shortcut["appExitCode"] == 0 and shortcut["activeRetired"] is True and
              shortcut["serviceExitCode"] == 1,
              "Service exit code 1 is the recorded launcher shutdown; this gate does not reinterpret it as graceful code 0.")
        cases = [case for case in workbench["cases"] if case["case"] == "rc3"]
        check("exactly_one_rc3_workbench_case", len(cases) == 1)
        if len(cases) != 1:
            raise ValueError("RC3 workbench case cardinality")
        case = cases[0]
        check("workbench_product_matches_package", case["product"]["version"] == VERSION and
              case["product"]["exeSha256"] == executables["GuangJing-x64/KitaoPhotoSelector.exe"])
        check("workbench_checks_nonempty_unique_and_pass", bool(case["checks"]) and
              len({item["check"] for item in case["checks"]}) == len(case["checks"]) and
              all(item["status"] == "PASS" for item in case["checks"]) and
              case["checkCounts"] == dict(collections.Counter(item["status"] for item in case["checks"])) and
              case["verificationStatus"] == "PASS")
        check("workbench_stages_nonempty_unique_and_pass", bool(case["stages"]) and
              len({item["stage"] for item in case["stages"]}) == len(case["stages"]) and
              all(item["status"] == "PASS" for item in case["stages"]) and
              case["stageCounts"] == dict(collections.Counter(item["status"] for item in case["stages"])))
        check("workbench_databases_integrity", all(database["integrity"] == ["ok"] and database["foreignKeyViolations"] == 0
              for database in (case["mainDatabase"], case["library"]["database"])))
        library, ui = case["library"], case["ui"]
        check("workbench_tether_library_and_visible_identity", case["tether"]["ProcessingState"] == "Ready" and
              case["tether"]["PreviewState"] == "Ready" and case["tether"]["LastErrorCode"] is None and
              library["present"] is True and library["assetCount"] == 1 and library["projectLinkCount"] == 1 and
              library["bridgeState"] == library["operationState"] == "Ready" and
              ui["libraryAssetDisplay"] == "PASS" and ui["visibleObserver"]["assetId"] == library["assetId"] and
              ui["visibleObserver"]["count"] == ui["visibleObserver"]["allAssetsCount"] == 1)
        check("workbench_project_workfile_and_source_copies", case["savedStudio"]["present"] is True and
              case["savedStudio"]["workflowProjectId"] == case["projectId"] and
              case["savedStudio"]["targetCount"] == 1 and bool(case["planning"]["shotIds"]) and
              bool(case["planning"]["copies"]) and all(copy["status"] == "PASS" and copy["matchesSource"] is True
                                                       for copy in case["planning"]["copies"]))
        check("workbench_normal_close", case["exit"]["initialExited"] is True and case["exit"]["initialExitCode"] == 0)
        check("limitations_are_not_upgraded_to_full_acceptance", case["productAcceptanceStatus"] == "PARTIAL" and
              case["boundaries"]["endToEndSingleContinuousWorkflow"] is False and
              case["boundaries"]["shotAssignmentValidated"] is False and
              case["boundaries"]["customerBrowserValidated"] is False and delivery["customerBrowserDisplayed"] is False and
              delivery["realPhone"] is False)
        check("measurement_product_and_project_binding", measure["mapped"]["version"] == VERSION and
              measure["mapped"]["images"]["KitaoPhotoSelector.exe"] == executables["GuangJing-x64/KitaoPhotoSelector.exe"] and
              measure["projectId"] == delivery["workflowProjectId"] and measure["albumId"] == delivery["albumId"])
        check("measurement_nonempty_nonnegative_timings", bool(measure["metricsMs"]) and
              all(isinstance(value, (int, float)) and math.isfinite(value) and value >= 0 for value in measure["metricsMs"].values()))
        check("frozen_customer_version_differs_from_current_main", delivery["confirmedRevision"] == 5 and
              delivery["selectionVersion"] == 1 and delivery["approvedVersionId"] != delivery["currentMainVersionId"] and
              delivery["approvedEV"] == 1.25 and delivery["mainEV"] == -1.5 and
              delivery["photos"]["B"]["selected"] is True and delivery["photos"]["A"]["selected"] is False)
        check("all_six_outputs_present_in_both_runs", set(delivery["outputs"]) == OUTPUTS and set(baseline["outputs"]) == OUTPUTS)
        for label in ("A", "B"):
            photo = delivery["photos"][label]
            preview = photo["customerPreview"]
            content = measure["content"][label]
            check("source_and_http_identity_" + label, photo["sourceSHA256"] == baseline["photos"][label]["sourceSHA256"] == content["rawSHA256"] and
                  preview["imageId"] == photo["onlineImageId"] and preview["label"] == label and
                  preview["decodedRGB"] == preview["httpSrgb"] == content["decodedRGB"] and preview["encodedSHA256"] == content["jpegSHA256"])
        for name in sorted(OUTPUTS):
            current, old = delivery["outputs"][name], baseline["outputs"][name]
            check("baseline_file_and_rgb16_parity_" + name, valid_sha(current["outputSHA256"]) and
                  current["outputSHA256"] == old["outputSHA256"] and current["pixels"] == old["pixels"] and
                  current["pixels"]["bitDepth"] == 16 and current["pixels"]["format"] == "TIFF")
            expected = "A" if name == "a-control" else "B"
            version = delivery["currentMainVersionId"] if name in {"current-main", "reopen-main"} else delivery["photos"][expected]["publishedVersionId"]
            check("source_target_version_" + name, current["sourceSHA256"] == delivery["photos"][expected]["sourceSHA256"] and
                  current["targetId"] == delivery["photos"][expected]["targetId"] and current["versionId"] == version)
        check("customer_exports_remain_distinct_from_dark_main", delivery["outputs"]["first"]["pixels"] == delivery["outputs"]["approved-control"]["pixels"] and
              delivery["outputs"]["second"]["pixels"] == delivery["outputs"]["approved-control"]["pixels"] and
              delivery["outputs"]["first"]["pixels"]["nativeRGB"] != delivery["outputs"]["current-main"]["pixels"]["nativeRGB"])
        check("three_processes_normal_exit_under_2GiB", set(delivery["guards"]) == {"fresh", "grade", "reopen"} and
              all(item["productVersion"] == VERSION and item["normalExit"] is True and item["samples"] > 0 and
                  0 < item["peakPrivateBytes"] < 2 * 1024**3 for item in delivery["guards"].values()))
        check("test_summary_exact_rc3_counts_and_source", tests["candidate_source_commit"] == COMMIT and
              tests["candidate_run"] == "full-rc3" and tests["candidate"] == {"total": 4021, "Passed": 3762, "Failed": 168, "NotExecuted": 91} and
              tests["baseline"] == {"total": 4012, "Passed": 3754, "Failed": 167, "NotExecuted": 91})
        check("test_project_counts_match_total", len(tests["per_project"]) == 6 and all(
            sum(project["candidate"][field] for project in tests["per_project"].values()) == tests["candidate"][field]
            for field in ("total", "Passed", "Failed", "NotExecuted")))
        check("two_new_failures_not_hidden", tests["transitions"]["Passed->Failed"] == 2 and
              tests["transitions"]["Absent->Passed"] == 9 and
              {row["method"] for row in tests["changes"] if row["baseline"] == "Passed" and row["candidate"] == "Failed"} == {
                  "ContinuousComplexMaskWorkerPublishesBeforePenStops", "SustainedInputPublishesIntermediateAndLatestWithBoundedConcurrency"})
        # Fixed final evidence profile: no empty-glob or missing-supplement success.
        evidence = tests["evidence_files"]
        paths = [item["path"] for item in evidence]
        check("101_unique_test_records_with_hashes", len(evidence) == len(set(paths)) == 101 and
              all(safe_relative(item["path"]) and valid_sha(item["sha256"]) for item in evidence))
        groups = collections.defaultdict(list)
        for item in evidence:
            groups[item["group"]].append(item)
        supplementary = tests["supplement_runs"]
        check("supplement_groups_match_evidence_rows", set(supplementary) == set(groups) - {"baseline", "intermediate", "rc2", "candidate"} and
              all(all(sum(item[field] for item in groups[name]) == value[field] for field in ("total", "Passed", "Failed", "NotExecuted"))
                  for name, value in supplementary.items()))
        for phase, expected in {"baseline": result_counts(3754, 167, 91), "intermediate": result_counts(3761, 166, 91),
                                "rc2": result_counts(3763, 166, 91), "candidate": result_counts(3762, 168, 91)}.items():
            check("six_full_engine_records_" + phase, len(groups[phase]) == 6 and tests["full_stage_totals"][phase] == expected and
                  all(sum(item[field] for item in groups[phase]) == expected[field] for field in expected))
        expected_supplements = {
            "core-repeat": result_counts(1822, 17, 24), "rc2-core-repeat": result_counts(1823, 17, 24),
            "rc3-core-repeat": result_counts(1823, 17, 24), "package-base": result_counts(19, 0, 1),
            "library-check": result_counts(31), "green-ids": result_counts(21), "green-index": result_counts(32),
            "green-planning": result_counts(19), "green-store": result_counts(42), "green-switch": result_counts(18),
            "green-tether": result_counts(14), "red-ids": result_counts(8, 1),
        }
        for name in ("red-planning", "red-store", "red-switch", "red-tether"):
            expected_supplements[name] = result_counts(0, 1)
        for number in (1, 2, 3):
            expected_supplements["schedule-recheck" + str(number)] = result_counts(4)
            expected_supplements["mask-recheck" + str(number)] = result_counts(1)
        for number in (4, 5, 6):
            expected_supplements["mask-recheck" + str(number)] = result_counts(2)
        for name, expected in expected_supplements.items():
            check("fixed_supplement_" + name, supplementary[name] == expected and
                  len(groups[name]) == (2 if name == "library-check" else 1))
        extra_profile = {
            "CanvasPhotoPreviewTests/pass0": result_counts(3, 9), "CanvasPhotoPreviewTests/pass1": result_counts(0, 1),
            "LighttableReclaimTests/pass0": result_counts(2), "LightTableWorkflowTests/pass0": result_counts(4),
            "LightTableWorkflowTests/pass1": result_counts(1), "PlanningCanvasConsistencyTests/pass0": result_counts(16),
            "PlanningCanvasConsistencyTests/pass1": result_counts(1), "PlanningSummaryCanvasSnapshotTests/pass0": result_counts(8, 1),
            "R53CmsClosureTests/pass0": result_counts(6, 6), "R53CmsClosureTests/pass1": result_counts(0, 0, 1),
            "R54DevelopedStageTests/pass0": result_counts(1, 1), "R54DevelopedStageTests/pass1": result_counts(1),
            "R54HomeDesignFixTests/pass0": result_counts(0, 1), "R54HomeDesignFixTests/pass1": result_counts(0, 1),
            "R54StageLayoutTests/pass0": result_counts(2), "WorkspaceSaveRecoveryTests/pass0": result_counts(7),
            "WorkspaceSaveRecoveryTests/pass1": result_counts(1),
        }
        for prefix, report_name in (("extra", "extra_ab16fd74"), ("extra-rc2", "extra_rc2"), ("extra-rc3", "extra_rc3")):
            expected = {prefix + "/" + name: value for name, value in extra_profile.items()}
            actual = {name: value for name, value in supplementary.items() if name.startswith(prefix + "/")}
            report = tests["extra_runs"][report_name]
            check("17_fixed_extra_runs_" + prefix, actual == expected and all(len(groups[name]) == 1 for name in expected) and
                  report["total"] == result_counts(53, 20, 1) and report["full_failed_but_extra_passed"]["distinct_keys"] == 52)
        mask = load("tests/mask-timings.json")
        samples = mask["samples"]
        expected_mask = {(number, kind) for number in (4, 5, 6) for kind in ("COMPLEX_OVERLAY", "SCHEDULER")}
        check("six_rc3_mask_samples_bound_to_summary", mask == tests["mask_timing_evidence"] and mask["source_commit"] == COMMIT and
              len(samples) == 6 and {(item["run"], item["kind"]) for item in samples} == expected_mask and
              all(valid_sha(item["sha256"]) and item["firstFrameBudgetMs"] == 1000 and item["firstFrameWithinBudget"] is True and
                  0 < item["firstFrameMs"] < 1000 and item["maxConcurrency"] == 1 and item["last"] == 99 for item in samples))
        for filename, expected_rows in (("tests/all.tsv", 4021), ("tests/failures.tsv", 1223)):
            table = root / filename
            if table.is_symlink() or not table.resolve().is_relative_to(root):
                raise ValueError("Unsafe test table")
            with table.open(encoding="utf-8", newline="") as handle:
                rows = list(csv.DictReader(handle, delimiter="\t"))
            check("fixed_table_rows_" + filename, len(rows) == expected_rows)

        expected_retry = {"sameUploadIdentityAndBytes", "onlyFirstUploadRejected", "onePersistedServerAsset",
                          "repeatButtonDidNotDuplicateUpload", "originalUnchanged", "normalExitSameProcess", "memoryWithin2GiB"}
        check("retry_rc3_product_and_seven_assertions", retry["productVersion"] == VERSION and
              retry["exeSha256"] == executables["GuangJing-x64/KitaoPhotoSelector.exe"] and retry["status"] == "PASS" and
              set(retry["checks"]) == expected_retry and all(value is True for value in retry["checks"].values()))
        phases = retry["phases"]
        events = retry["proxyUploadEvents"]
        check("retry_original_identity_503_then_200_and_no_duplicate", set(phases) == {"import", "failed", "retried", "repeat"} and
              len(events) == 2 and [item["status"] for item in events] == [503, 200] and
              [item["forwarded"] for item in events] == [False, True] and
              len({item["albumId"] for item in phases.values()}) == len({item["assetId"] for item in phases.values()}) ==
              len({item["sourceSha256"] for item in phases.values()}) == len({item["proxySha256"] for item in phases.values()}) == 1 and
              phases["failed"]["serverAssetCount"] == 0 and phases["failed"]["lastErrorCode"] == "ServiceError" and
              phases["retried"]["serverAssetCount"] == phases["repeat"]["serverAssetCount"] == 1 and
              phases["retried"]["serverRevision"] == phases["repeat"]["serverRevision"] and
              events[0]["bodySha256"] == events[1]["bodySha256"] == phases["retried"]["proxySha256"])
        check("retry_service_graceful_owned_exit", retry["serviceExit"] == {
            "owned": True, "gracefulConsoleBreakRequested": True, "exitCode": 0, "retained": False, "forcedKill": False})
        expected_watch = {"runningBeforeClose", "stoppedAfterClose", "sameSessionAndAsset", "sourceUnchanged",
                          "normalExitSameProcess", "noStopOrKill", "memoryWithin2GiB"}
        check("watch_close_rc3_product_and_seven_assertions", watch_close["productVersion"] == VERSION and
              watch_close["exeSha256"] == executables["GuangJing-x64/KitaoPhotoSelector.exe"] and watch_close["status"] == "PASS" and
              set(watch_close["checks"]) == expected_watch and all(value is True for value in watch_close["checks"].values()))
        before_close, after_close = watch_close["beforeClose"], watch_close["afterClose"]
        check("watch_close_running_to_stopped_same_identity", before_close["sessionState"] == "Running" and before_close["stoppedAtUtc"] is None and
              after_close["sessionState"] == "Stopped" and bool(after_close["stoppedAtUtc"]) and
              all(before_close[field] == after_close[field] for field in ("projectId", "sessionId", "tetherAssetId", "libraryId", "assetId", "sourceSha256", "watchSha256")) and
              before_close["sourceSha256"] == before_close["watchSha256"] and all(
                  snapshot["mainIntegrity"] == snapshot["libraryIntegrity"] == ["ok"] and
                  snapshot["mainForeignKeyViolations"] == snapshot["libraryForeignKeyViolations"] == 0
                  for snapshot in (before_close, after_close)))
        for label, item in (("retry", retry), ("watch_close", watch_close)):
            memory = item["memory"]
            stages = item["nativeStages"]
            check("six_normal_stages_and_2GiB_" + label, len(stages) == 6 and all(stage["status"] == "PASS" for stage in stages) and
                  memory["samples"] > 0 and memory["forcedKill"] is False and memory["limitBytes"] == 2 * 1024**3 and
                  0 < memory["peakPrivateBytes"] < memory["limitBytes"])
        stress_cases = stress["cases"]
        check("stress_rc3_and_five_preserved_cases", stress["version"] == VERSION and set(stress_cases) == {"2", "3", "4", "5", "6"})
        for name, item in stress_cases.items():
            processes = item["processes"]
            check("stress_sources_and_normal_exit_" + name, bool(processes) and item["rawHashesUnchanged"] is True and all(
                process["exitCode"] == 0 and process["guardStop"] is False and process["guardSamples"] > 0 and
                0 < process["privatePeakMiB"] < 2048 and valid_sha(process["launchSHA256"]) for process in processes.values()))
        check("stress_32_drawings_each_in_03_05_06", all(stress_cases[name]["switch"]["status"] == "PASS" and
              stress_cases[name]["switch"]["actions"] == stress_cases[name]["switch"]["displayCount"] == 32 and
              stress_cases[name]["switch"]["observedTargets"] == "AB" * 16 for name in ("3", "5", "6")))
        check("stress_04_is_not_claimed_as_success", stress_cases["4"]["switch"]["status"] == "UNVERIFIED" and
              stress_cases["4"]["switch"]["observedTargets"] == "")
        checks.append({"check": "stress_04_mouse_message_switching", "status": "UNVERIFIED",
                       "note": "Recorded 64 native messages without alternating photo drawings. Preserved; never counted as a passing switch test."})
        check("stress_six_continuous_gestures_and_two_reopens", len(stress_cases["2"]["gestures"]) == 6 and
              stress_cases["2"]["repeatedReopens"] == 2 and all(gesture["changedBeforeRelease"] > 0 and
                  gesture["firstPostedMoveToChangedDrawMs"] > 0 and gesture["releaseToFullPreviewMs"] > 0
                  for gesture in stress_cases["2"]["gestures"]))
        screens = case["screenshots"]
        manifest = {item["file"]: item for item in screens}
        check("screenshot_manifest_nonempty_unique_required_entries", bool(screens) and len(manifest) == len(screens) and
              REQUIRED_SCREENS <= set(manifest) and all(safe_relative(name) and "/" not in name for name in manifest))
        for name, item in manifest.items():
            parent = root
            image = root / "screenshots" / name
            if name == "07d-library.png" and args.artifacts:
                parent = args.artifacts.resolve()
                image = parent / "workbench" / "rc3" / name
            if image.exists():
                check("screenshot_hash_" + name, not image.is_symlink() and image.resolve().is_relative_to(parent) and
                      image.is_file() and image.stat().st_size == item["bytes"] and sha(image) == item["sha256"])
            elif name in REQUIRED_SCREENS:
                optional("screenshot_hash_" + name, args.require_screenshots)
        if args.zip_path:
            archive = args.zip_path.resolve()
            check("zip_size_and_sha256", archive.is_file() and archive.stat().st_size == package["bytes"] and sha(archive) == package["sha256"])
            with zipfile.ZipFile(archive) as handle:
                files = [item for item in handle.infolist() if not item.is_dir()]
                names = [item.filename for item in files]
                check("zip_853_unique_safe_files", len(files) == 853 and len(set(name.casefold() for name in names)) == 853 and
                      all(safe_relative(name) for name in names) and sum(item.file_size for item in files) == package["uncompressedBytes"])
                check("zip_crc_all_members", handle.testzip() is None)
                for name, expected in executables.items():
                    with handle.open(name) as member:
                        check("zip_executable_hash_" + name, hashlib.file_digest(member, "sha256").hexdigest() == expected)
        else:
            optional("zip_not_supplied", args.require_zip)
    except (OSError, ValueError, KeyError, TypeError, zipfile.BadZipFile) as error:
        # Report only exception type, never private paths or file content.
        checks.append({"check": "required_evidence_schema_or_read", "status": "FAIL", "errorType": type(error).__name__})
    counts = dict(collections.Counter(item["status"] for item in checks))
    status = "FAIL" if counts.get("FAIL") else ("PARTIAL" if counts.get("UNVERIFIED") else "PASS")
    print(json.dumps({"status": status, "scope": "Offline recorded-evidence consistency only; no product/browser/database launch and no new acceptance claim.",
                      "checks": checks, "counts": counts}, ensure_ascii=False, indent=2))
    return 1 if counts.get("FAIL") else 0


if __name__ == "__main__":
    sys.exit(main())
