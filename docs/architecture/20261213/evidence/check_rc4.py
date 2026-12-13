"""Read-only RC4 evidence consistency gate. Never launches product, tests or browser.

python -B check_rc4.py --zip <external-package.zip> --unpacked <unpacked-root>
    --artifacts <local-gj-arch-1213-root> --require-zip --require-screenshots
Missing optional ZIP, extracted root or complete TRX are UNVERIFIED/PARTIAL;
recorded product failures remain failures, not evidence-gate failures.
"""
from __future__ import annotations

import argparse
import csv
from collections import Counter
from datetime import datetime, timezone
import hashlib
import json
import math
from pathlib import Path, PurePosixPath
import re
import statistics
import struct
import sys
import xml.etree.ElementTree as ET
import zipfile

COMMIT = "03f2d0506722301cf874a66e9f8d8b9a79ddfc8b"
BASE = "53bdddd1f531220d3b9b6f882f3393492fb2c7a4"
VERSION = "2.3.0+" + COMMIT
OUTPUTS = {"approved-control", "current-main", "first", "second", "a-control", "reopen-main"}
SCREENS = {"01-workbench.png", "03-calendar.png", "05b-link-schedule.png", "06-live.png",
           "07-history.png", "07b-develop.png", "07c-selection.png", "07d-library.png"}
PROJECTS = ["PixelTart.DocumentPrototype.Tests", "PixelTart.ModularHarness.Tests", "PixelTart.NativeAcceptance",
            "RAWSelectionAssistant.DpiTests", "RAWSelectionAssistant.Tests", "RAWSelectionAssistant.WpfTests"]


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def digest_bytes(data):
    return hashlib.sha256(data).hexdigest()


def valid_sha(value):
    return isinstance(value, str) and re.fullmatch("[0-9a-f]{64}", value) is not None


def safe_relative(value):
    return isinstance(value, str) and "\\" not in value and not PurePosixPath(value).is_absolute() and all(
        part not in {"", ".", ".."} and ":" not in part for part in value.split("/"))


def version_strings(path):
    """Read PE version strings via Windows version.dll; no executable loading."""
    if sys.platform != "win32":
        return None
    import ctypes as c
    from ctypes import wintypes as w
    lib = c.WinDLL("version", use_last_error=True)
    lib.GetFileVersionInfoSizeW.argtypes = [w.LPCWSTR, c.POINTER(w.DWORD)]
    lib.GetFileVersionInfoSizeW.restype = w.DWORD
    lib.GetFileVersionInfoW.argtypes = [w.LPCWSTR, w.DWORD, w.DWORD, w.LPVOID]
    lib.GetFileVersionInfoW.restype = w.BOOL
    lib.VerQueryValueW.argtypes = [w.LPCVOID, w.LPCWSTR, c.POINTER(c.c_void_p), c.POINTER(w.UINT)]
    lib.VerQueryValueW.restype = w.BOOL
    ignored = w.DWORD()
    size = lib.GetFileVersionInfoSizeW(str(path), c.byref(ignored))
    if not size:
        raise ValueError("Missing PE version resource")
    data = c.create_string_buffer(size)
    if not lib.GetFileVersionInfoW(str(path), 0, size, data):
        raise ValueError("PE version read failed")
    pointer, length = c.c_void_p(), w.UINT()
    if not lib.VerQueryValueW(data, "\\VarFileInfo\\Translation", c.byref(pointer), c.byref(length)):
        raise ValueError("PE version translation missing")
    translation = c.string_at(pointer, length.value)
    versions = []
    for language, codepage in struct.iter_unpack("<HH", translation):
        query = f"\\StringFileInfo\\{language:04x}{codepage:04x}\\ProductVersion"
        if lib.VerQueryValueW(data, query, c.byref(pointer), c.byref(length)):
            versions.append(c.wstring_at(pointer).rstrip("\0"))
    return versions


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--evidence", type=Path, default=Path(__file__).resolve().parent)
    parser.add_argument("--zip", dest="zip_path", type=Path)
    parser.add_argument("--unpacked", type=Path)
    parser.add_argument("--artifacts", type=Path)
    parser.add_argument("--require-zip", action="store_true")
    parser.add_argument("--require-screenshots", action="store_true")
    parser.add_argument("--require-trx", action="store_true")
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    root = args.evidence.resolve()
    checks, evidence_files, details = [], {}, {}

    def check(name, condition, note=None):
        item = {"check": name, "status": "PASS" if condition else "FAIL"}
        if note:
            item["note"] = note
        checks.append(item)

    def optional(name, required=False, note="Optional artifact absent; no validation claimed."):
        checks.append({"check": name, "status": "FAIL" if required else "UNVERIFIED", "note": note})

    def load(relative):
        if not safe_relative(relative):
            raise ValueError("Unsafe fixed evidence name")
        path = root / relative
        if not path.is_file() or path.is_symlink() or not path.resolve().is_relative_to(root):
            raise ValueError("Required evidence missing or unsafe")
        evidence_files[relative] = sha(path)
        return json.loads(path.read_text(encoding="utf-8-sig"))

    def section(name, action):
        try:
            action()
        except Exception as error:
            # Do not export arbitrary messages/tracebacks containing local paths.
            checks.append({"check": name + "_read_or_structure", "status": "FAIL", "errorType": type(error).__name__})

    package = load("rc4-package.json")
    files = load("rc4-file-sha256.json")
    exe_hash = package["binarySha256"]["KitaoPhotoSelector.exe"]

    def package_section():
        check("package_source_and_853_manifest", package["sourceCommit"] == package["productSource"] == COMMIT and
              package["filesChecked"] == len(files) == 853 and package["extractedFileHashesEqual"] is True and
              valid_sha(package["sha256"]) and all(safe_relative(k) and valid_sha(v) for k, v in files.items()))
        if not all(safe_relative(k) for k in files):
            raise ValueError("Invalid package manifest path")
        expected = {"GuangJing-x64/" + k: v for k, v in package["binarySha256"].items()}
        expected.update(package["executables"])
        check("five_product_and_service_hashes_in_full_manifest", len(package["binarySha256"]) == 5 and
              all(files.get(k) == v for k, v in expected.items()))
        if args.zip_path:
            archive = args.zip_path.resolve(strict=True)
            check("external_zip_bytes_and_sha256", archive.stat().st_size == package["bytes"] and sha(archive) == package["sha256"])
            with zipfile.ZipFile(archive) as zipped:
                members = [x for x in zipped.infolist() if not x.is_dir()]
                names = [x.filename for x in members]
                check("zip_exact_unique_safe_853_members", len(names) == len(set(names)) == 853 and set(names) == set(files)
                      and all(safe_relative(x) for x in names))
                check("zip_uncompressed_size", sum(x.file_size for x in members) == package["uncompressedBytes"])
                bad = []
                for item in members:
                    with zipped.open(item) as stream:
                        if hashlib.file_digest(stream, "sha256").hexdigest() != files.get(item.filename):
                            bad.append(item.filename)
                check("all_853_zip_file_hashes_and_crc", not bad)
                details["zip"] = {"fileCount": len(members), "sha256Mismatches": len(bad)}
        else:
            optional("external_zip_validation", args.require_zip)
        if args.unpacked:
            unpacked = args.unpacked.resolve(strict=True)
            bad = []
            for name, expected_hash in files.items():
                path = unpacked / name
                if path.is_symlink() or not path.resolve().is_relative_to(unpacked) or not path.is_file() or sha(path) != expected_hash:
                    bad.append(name)
            check("all_853_extracted_file_hashes", not bad)
            versions = {}
            for name in ["KitaoPhotoSelector.exe", "KitaoPhotoSelector.dll", "RAWSelectionAssistant.Core.dll", "PixelTart.Modules.AssetLibrary.dll", "PixelTart.SelectionApi.Server.exe"]:
                group = "service" if name == "PixelTart.SelectionApi.Server.exe" else "GuangJing-x64"
                values = version_strings(unpacked / group / name)
                versions[name] = values
                if values is None:
                    optional("actual_pe_version_" + name, note="Version resources require Windows; binary hashes still verified.")
                else:
                    check("actual_pe_version_" + name, bool(values) and all(v == VERSION for v in values))
            details["actualPEProductVersions"] = versions
        else:
            optional("extracted_file_and_pe_version_validation")

    section("package", package_section)

    def delivery_section():
        delivery, baseline, measure = load("rc4-DELIVERY.json"), load("before01-DELIVERY.json"), load("rc4-MEASUREMENT.json")
        check("delivery_actual_product_and_album_identity", measure["mapped"]["version"] == VERSION and
              measure["projectId"] == delivery["workflowProjectId"] and measure["albumId"] == delivery["albumId"] and
              all(measure["mapped"]["images"][k] == package["binarySha256"][k] for k in measure["mapped"]["images"]))
        check("customer_frozen_b_and_current_main_are_separate", delivery["selectionVersion"] == 1 and delivery["confirmedRevision"] == 5 and
              delivery["approvedEV"] == 1.25 and delivery["mainEV"] == -1.5 and delivery["approvedVersionId"] != delivery["currentMainVersionId"])
        check("exactly_six_outputs_in_baseline_and_rc4", set(delivery["outputs"]) == set(baseline["outputs"]) == OUTPUTS)
        for label in ["A", "B"]:
            photo, old = delivery["photos"][label], baseline["photos"][label]
            preview = photo["customerPreview"]
            check("source_and_http_identity_" + label, photo["sourceSHA256"] == old["sourceSHA256"] == measure["content"][label]["rawSHA256"] and
                  preview["imageId"] == photo["onlineImageId"] and preview["decodedRGB"] == preview["httpSrgb"] == measure["content"][label]["decodedRGB"])
        for name in sorted(OUTPUTS):
            current, old = delivery["outputs"][name], baseline["outputs"][name]
            label = "A" if name == "a-control" else "B"
            version = delivery["currentMainVersionId"] if name in {"current-main", "reopen-main"} else delivery["photos"][label]["publishedVersionId"]
            check("baseline_file_and_native_rgb16_parity_" + name, valid_sha(current["outputSHA256"]) and
                  current["outputSHA256"] == old["outputSHA256"] and current["pixels"] == old["pixels"] and
                  current["pixels"]["bitDepth"] == 16 and current["pixels"]["format"] == "TIFF")
            check("source_target_version_" + name, current["sourceSHA256"] == delivery["photos"][label]["sourceSHA256"] and
                  current["targetId"] == delivery["photos"][label]["targetId"] and current["versionId"] == version)
        check("delivery_three_normal_processes_under_2GiB", set(delivery["guards"]) == {"fresh", "grade", "reopen"} and
              all(x["productVersion"] == VERSION and x["normalExit"] is True and x["samples"] > 0 and
                  0 < x["peakPrivateBytes"] < 2 * 1024**3 for x in delivery["guards"].values()))
        check("delivery_browser_and_phone_limits_preserved", delivery["customerBrowserDisplayed"] is False and delivery["realPhone"] is False)
        archive = load("rc4-archive.json")
        check("legacy_raw_notfound_is_preserved", archive["albumId"] == delivery["albumId"] and
              archive["matchStatus"] == ["NotFound", "NotSelected"] and valid_sha(archive["archiveSha256"]),
              "Legacy filename RAW matching remains NeedsAttention; frozen-version delivery parity is a separate path.")
        if args.artifacts:
            matches = list((args.artifacts / "delivery-rc4/archive").glob("*.json"))
            check("legacy_archive_original_hash", len(matches) == 1 and sha(matches[0]) == archive["archiveSha256"])

    section("delivery", delivery_section)

    def workbench_section():
        record = load("workbench/RC4.json")
        cases = [x for x in record["cases"] if x["case"] == "rc4"]
        check("exactly_one_rc4_workbench", len(cases) == 1)
        case = cases[0]
        assertions = case["checks"]
        check("workbench_exact_43_unique_pass_assertions", len(assertions) == len({x["check"] for x in assertions}) == 43 and
              all(x["status"] == "PASS" for x in assertions) and case["checkCounts"] == {"PASS": 43} and case["verificationStatus"] == "PASS")
        check("workbench_actual_rc4_product", case["product"]["version"] == VERSION and case["product"]["exeSha256"] == exe_hash)
        check("workbench_15_unique_pass_stages", len(case["stages"]) == len({x["stage"] for x in case["stages"]}) == 15 and
              all(x["status"] == "PASS" for x in case["stages"]))
        check("workbench_both_database_integrity", all(x["integrity"] == ["ok"] and x["foreignKeyViolations"] == 0
              for x in [case["mainDatabase"], case["library"]["database"]]))
        check("workbench_visible_asset_identity_and_normal_exit", case["ui"]["libraryAssetDisplay"] == "PASS" and
              case["ui"]["visibleObserver"]["assetId"] == case["library"]["assetId"] and case["library"]["assetCount"] == 1 and
              case["exit"]["initialExited"] is True and case["exit"]["initialExitCode"] == 0)
        recorded = {x["file"]: x for x in case["screenshots"]}
        folder = root / "screenshots/rc4"
        actual = {x.name for x in folder.glob("*.png")}
        # The library title bar displays an absolute path. Verify the untouched
        # eighth PNG in the external artifact root. Never publish that path or file.
        private = "07d-library.png"
        check("exact_seven_shared_rc4_screenshots", actual == SCREENS - {private})
        for name in sorted(SCREENS):
            if name == private:
                if args.artifacts is None:
                    optional("screenshot_" + name, args.require_screenshots, "Original with local path stays in the workbench artifact root.")
                    continue
                parent = args.artifacts.resolve()
                relative = "workbench/rc4/" + name
            else:
                parent = root
                relative = "screenshots/rc4/" + name
            path = parent / relative
            if not path.is_file():
                optional("screenshot_" + name, args.require_screenshots)
                continue
            if path.is_symlink() or not path.resolve().is_relative_to(parent):
                raise ValueError("Invalid screenshot path")
            digest = sha(path)
            check("screenshot_sha_" + name, digest == recorded[name]["sha256"] and path.stat().st_size == recorded[name]["bytes"])
            if name == private:
                details["localLibraryScreenshotSha256"] = digest
            else:
                evidence_files[relative] = digest
        check("workbench_limits_not_upgraded_to_full_flow", case["productAcceptanceStatus"] == "PARTIAL" and
              case["boundaries"]["endToEndSingleContinuousWorkflow"] is False and case["boundaries"]["customerBrowserValidated"] is False)

    section("workbench", workbench_section)

    def startup_section():
        data = load("startup/rc4/RC4.json")
        check("startup_exact_six_alternating_records", data["status"] == "PASS" and len(data["runs"]) == 6 and
              [(x["pair"], x["label"]) for x in data["runs"]] == [(p, label) for p in range(1, 4) for label in ["baseline", "candidate"]])
        for label in ["baseline", "candidate"]:
            rows = [x for x in data["runs"] if x["label"] == label]
            values = [x["processStartToWorkbenchObservedMs"] for x in rows]
            commit = COMMIT if label == "candidate" else BASE
            check("startup_version_exit_memory_" + label, len(rows) == 3 and all(x["productVersion"] == "2.3.0+" + commit and
                  x["exitCode"] == 0 and x["forcedKill"] is False and not x["memory"]["warning"] and
                  0 < x["memory"]["peakPrivateBytes"] < 2 * 1024**3 and x["mainIntegrity"] == ["ok"] and
                  x["foreignKeyViolations"] == 0 and x["projectCount"] == 0 for x in rows))
            check("startup_statistics_" + label, len(values) == data["summary"][label]["count"] == 3 and
                  values == data["summary"][label]["samplesMs"] and statistics.median(values) == data["summary"][label]["medianMs"])
        deltas = [data["runs"][2*p+1]["processStartToWorkbenchObservedMs"] - data["runs"][2*p]["processStartToWorkbenchObservedMs"] for p in range(3)]
        check("startup_pairwise_arithmetic_and_load_limit", all(math.isclose(x, y["candidateMinusBaselineMs"], abs_tol=1e-6)
              for x, y in zip(deltas, data["pairedDeltas"])) and math.isclose(statistics.median(deltas), data["pairedDeltaMedianMs"], abs_tol=1e-6)
              and bool(data["hostLoadNote"]) and data["candidateSourceCommit"] == COMMIT)

    section("startup", startup_section)

    def rawbatch_section():
        data, prior = load("rawbatch/RC4.json"), load("rawbatch/RESULT.json")
        check("rawbatch_actual_rc4_and_six_completed", data["status"] == "PASS" and data["productSource"] == COMMIT and
              data["productVersion"] == VERSION and data["exeSha256"] == exe_hash and data["sourceCount"] == len(data["outputs"]) == 6 and
              data["task"]["State"] == "Completed" and data["task"]["ResultSummary"]["Succeeded"] == 6 and data["task"]["ResultSummary"]["Failed"] == 0)
        check("rawbatch_source_protection_and_normal_exit", data["sourcesUnchanged"] is True and data["database"]["integrity"] == "ok" and
              data["database"]["foreignKeyViolations"] == 0 and data["close"]["normalExit"] is True and data["close"]["exitCode"] == 0 and
              data["guard"]["stop"] is False and 0 < data["guard"]["privatePeak"] < data["guard"]["limit"] == 2 * 1024**3)
        current = {x["name"]: x for x in data["outputs"]}
        old = {x["name"]: x for x in prior["outputs"]}
        check("rawbatch_outputs_match_rc3_by_actual_receipt", len(current) == len(old) == 6 and set(current) == set(old) and
              all(current[k]["sha256"].lower() == old[k]["sha256"].lower() and current[k]["width"] == old[k]["width"] and
                  current[k]["height"] == old[k]["height"] for k in current))
        details["rawbatch"] = {"sourceCount": data["sourceCount"], "distinctSourceHashes": len({x["sha256"] for x in data["originalHashes"]}),
                               "elapsedMs": data["elapsedMs"], "scope": "Recorded ordinary batch; two camera samples in six independent copies."}
        if args.artifacts:
            case = args.artifacts / "rawbatch-rc4-01"
            check("rawbatch_original_artifact_hashes", bool(data["sources"]) and all(safe_relative(name) and (case / name).is_file() and sha(case / name) == expected
                  for name, expected in data["sources"].items()))

    section("rawbatch", rawbatch_section)

    def shot_section():
        switch = load("shot-switch/RC4.json")
        check("shot_switch_real_published_assemblies", switch["status"] == "FIX_VERIFIED" and switch["expectedCommit"] == COMMIT and
              switch["productVersion"] == VERSION and switch["productSha256"] == package["binarySha256"]["KitaoPhotoSelector.dll"] and
              switch["coreSha256"] == package["binarySha256"]["RAWSelectionAssistant.Core.dll"])
        check("shot_switch_old_A_retained_new_B_frozen", all(switch["freezeChecks"].values()) and switch["afterNext"]["uiIsB"] is True and
              switch["afterNext"]["storedIsB"] is True and switch["afterNext"]["captureStillA"] is False and switch["noDatabaseCreated"] is True)
        path = root / "shot-workbench/RC4-RESULT.json"
        if not path.exists():
            optional("two_shot_native_evidence_pending", note="Collaborative native two-shot artifact not yet present; no acceptance claimed.")
            return
        data = load("shot-workbench/RC4-RESULT.json")
        check("two_shot_native_14_assertions_and_12_stages", data["status"] == "PASS" and data["sourceCommit"] == COMMIT and data["productVersion"] == VERSION and
              data["exeSha256"] == exe_hash and len(data["checks"]) == 14 and all(data["checks"].values()) and len(data["stages"]) == 12 and
              len({x["stage"] for x in data["stages"]}) == 12 and all(x["status"] == "PASS" for x in data["stages"]))
        check("two_photos_not_four_photos", data["receivedCount"] == 2 and data["capturedRelationsCount"] == data["planningSummaryRelationCount"] == 4 and
              data["relationshipKinds"] == {"Tether": 2, "Library": 2} and data["bookingAssetLinkCount"] == 2 and data["overviewCountStatus"] == "PASS")
        check("two_native_frozen_contexts_match_two_shots", len(data["frozenContexts"]) == len(data["shotIdentities"]) == 2 and
              {x["label"] for x in data["frozenContexts"]} == {"A", "B"} and len({x["tetherAssetId"] for x in data["frozenContexts"]}) == 2 and
              all(x["correctShot"] and x["projectMatches"] and x["frozenShotId"] == x["expectedShotId"] for x in data["frozenContexts"]))
        check("two_shot_three_original_screenshot_hashes", len(data["screenshots"]) == 3 and all(safe_relative(x["file"]) and
              (root / "shot-workbench" / x["file"]).is_file() and sha(root / "shot-workbench" / x["file"]) == x["sha256"] for x in data["screenshots"]))
        first = load("shot-workbench/RC4-first-attempt.json")
        check("first_blocked_attempt_remains_recorded", first["status"] == "BLOCKED" and first["checks"]["all12Stages"] is False)

    section("shot", shot_section)

    def entry_section():
        entry = load("workbench-entry/RC4.json")
        check("rc4_persistent_entry_is_actual_empty_normal_workbench", entry["status"] == "PASS" and entry["sourceCommit"] == COMMIT and
              entry["actualShortcutOpened"] and entry["nonInputDesktop"] and entry["workbenchVisible"] and entry["appExitCode"] == 0 and
              entry["databaseExistedBeforeSmoke"] is False and entry["emptyBusinessRoot"] and entry["integrity"] == ["ok"] and
              entry["foreignKeyViolations"] == 0 and entry["noStartupHook"] and entry["noRegressionMemoryStop"] and entry["oldRC3ShortcutsUnchanged"])
        check("rc4_entry_binary_hashes_match_package", all(package["binarySha256"][k] == v for k, v in entry["binarySha256"].items()))

    section("entry", entry_section)

    def trx_section():
        if not args.artifacts:
            optional("full_rc4_trx_not_supplied", args.require_trx)
            return
        existing, missing, totals = [], [], Counter()
        for project in PROJECTS:
            path = args.artifacts / "full-rc4" / project / "run.trx"
            if not path.is_file():
                missing.append(project)
                continue
            tree = ET.parse(path).getroot()
            results = tree.findall(".//{*}UnitTestResult")
            counts = Counter(x.get("outcome") for x in results)
            check("trx_nonempty_known_outcomes_" + project, bool(results) and set(counts) <= {"Passed", "Failed", "NotExecuted"})
            counters = tree.find(".//{*}Counters")
            check("trx_total_matches_rows_" + project, counters is not None and int(counters.get("total")) == len(results) and
                  int(counters.get("passed")) == counts["Passed"] and int(counters.get("failed")) == counts["Failed"])
            existing.append({"project": project, "sha256": sha(path), "counts": dict(counts), "total": len(results)})
            totals.update(counts)
        if missing:
            optional("full_rc4_all_six_trx_complete", args.require_trx, "Incomplete full run; missing project reports are not counted as passed.")
        else:
            check("full_rc4_all_six_trx_complete", len(existing) == 6)
        details["fullTRX"] = {"complete": not missing, "missingProjects": missing, "observedProjectCount": len(existing),
                              "counts": dict(totals), "projectRecords": existing,
                              "meaning": "Recorded test outcomes; FAIL and NotExecuted retained, never converted into product acceptance PASS."}

    section("trx", trx_section)

    def summary_section():
        summary = load("tests/rc4/final01/summary.json")
        expected = {"total": 4027, "Passed": 3770, "Failed": 166, "NotExecuted": 91}
        check("rc4_full_test_summary_exact_source_and_failures", summary["candidate_source_commit"] == COMMIT and
              summary["candidate_run"] == "full-rc4" and summary["candidate"] == expected and
              summary["baseline"] == {"total": 4012, "Passed": 3754, "Failed": 167, "NotExecuted": 91})
        check("rc4_six_project_summary_arithmetic", len(summary["per_project"]) == 6 and all(
              sum(x["candidate"][key] for x in summary["per_project"].values()) == expected[key] for key in expected))
        records = summary["evidence_files"]
        check("summary_all_record_paths_unique_safe_and_hashed", bool(records) and len(records) == len({x["path"] for x in records}) and
              all(safe_relative(x["path"]) and valid_sha(x["sha256"]) for x in records))
        if args.artifacts:
            bad = [x for x in records if not safe_relative(x["path"]) or not (args.artifacts / x["path"]).is_file() or sha(args.artifacts / x["path"]) != x["sha256"]]
            check("all_summary_trx_source_hashes", not bad)
            observed = details.get("fullTRX", {})
            check("rc4_summary_equals_current_six_trx", observed.get("complete") is True and
                  observed.get("counts") == {k: v for k, v in expected.items() if k != "total"})
        supplements = summary["supplement_runs"]
        check("shot_green_and_red_supplements_preserved", all(name in supplements for name in ["green-shot-final", "red-shot", "green-count", "red-count"]) and
              supplements["green-shot-final"] == {"total": 53, "Passed": 53, "Failed": 0, "NotExecuted": 0} and
              supplements["red-shot"]["Failed"] == 1 and supplements["red-count"]["Failed"] == 1)
        details["testSummary"] = {"candidate": summary["candidate"], "baseline": summary["baseline"],
                                  "evidenceRecords": len(records), "meaning": "166 recorded product-test failures and 91 skips remain; gate PASS is consistency only."}

    section("summary", summary_section)
    def extras_section():
        build = load("release-build.json")
        check("all_source_projects_have_build_receipts", build["sourceCommit"] == COMMIT and build["warnings"] == 526 and
              build["errors"] == 0 and len(set(build["sourceProjectsBuilt"])) == 13 and len(build["solutionMembers"]) == 12 and
              len(build["separateReleaseBuilds"]) == 2 and all(r["errors"] == 0 and not r["launched"] for r in build["separateReleaseBuilds"]))
        if args.artifacts:
            check("build_logs_immutable", all(safe_relative(k) and sha(args.artifacts / k) == v for k, v in build["releaseLogSha256"].items()) and
                  all(safe_relative(x["project"]) and sha(args.artifacts / "rc4-separated-builds" / (x["project"] + ".log")) == x["logSha256"]
                      for x in build["separateReleaseBuilds"]))
        else:
            optional("build_log_hashes")
        profile = load("baseline-and-git.json")
        check("nine_source_commits_and_product_checkpoint", len(set(profile["commits"])) == 9 and profile["commits"][-1] == COMMIT and
              profile["originProductCheckpoint"]["architecture/guangjing-core-20261213"] == COMMIT and profile["baseVsPlanning"] == [83, 43])
        report = load("database/ordered-plan.json")
        check("both_snapshot_restores_and_unchanged_sources", report["status"] == "PASS" and
              report["nativeSha256"] == files["GuangJing-x64/e_sqlite3.dll"] and report["managedSha256"] == files["GuangJing-x64/Microsoft.Data.Sqlite.dll"] and
              len(report["snapshot"]) == 2 and {s["requiredVersion"] for s in report["snapshot"]} == {7, 9} and
              all(s["integrityOfSourceBackupRestore"] == "ok" and s["foreignKeyViolations"] == 0 and s["sourceMainFileUnchanged"] for s in report["snapshot"]))
        check("scaled_plan_identical_pairs", len(report["plans"]) == 3 and report["extraReadyRows"] == 30000 and
              all(c["rows"] == 2 and c["allIdentitiesMatch"] and len(c["samplesMs"]) == 11 and statistics.median(c["samplesMs"]) == c["medianMs"] for c in report["plans"]))
        booking = load("booking-close/RESULT.json")
        check("two_booking_refusals_prevent_close", booking["productVersion"] == VERSION and booking["status"] == "PASS" and
              booking["productDllSha256"] == package["binarySha256"]["KitaoPhotoSelector.dll"] and len(booking["cases"]) == 2 and
              all(c["pendingCloseCompleted"] and c["refusalPreservedLiveEditor"] and c["stillEditable"] and c["sourceContentAndTimestampUnchanged"] and
                  c["documentMutationCalls"] == 0 and c["cleanupClosed"] for c in booking["cases"]))
        ui, component = load("cancel/RC4.json"), load("cancel-command/RESULT.json")
        check("ordinary_cancel_not_invoked", ui["productSource"] == COMMIT and ui["status"] == "BLOCKED" and
              ui["observed"]["cancelInvoked"] is False and ui["observed"]["retryInvoked"] is False)
        stats = component["checks"]
        check("public_command_cancel_retry_cleanup", component["productVersion"] == VERSION and component["status"] == "PASS" and
              component["assemblySha256"]["KitaoPhotoSelector.dll"] == package["binarySha256"]["KitaoPhotoSelector.dll"] and
              stats["firstAttemptHandoffs"] == 0 and stats["retryHandoffs"] == 1 and stats["retryFiles"] == 2 and stats["sourceHashesUnchanged"] and
              len(component["leaseEvidence"]) == 2 and all(x["state"] == "Released" and x["allOwnedFilesAbsent"] for x in component["leaseEvidence"]))
        images = load("tests/rc4/image-check.json")
        check("image_supplement_keeps_failure", images["productSource"] == COMMIT and len(images["stages"]) == images["fixtureCount"] == 16 and
              Counter(x["outcome"] for x in images["runs"]) == {"Passed": 2, "Failed": 1})
        if args.artifacts:
            check("image_trx_and_results_hashes", all(safe_relative(x["run"]) and sha(args.artifacts / x["run"]) == x["sha256"] for x in images["runs"]) and
                  sha(args.artifacts / "image-check-rc4/numerical/STAGES.json") == images["stagesSha256"] and
                  sha(args.artifacts / "image-check-rc4/pixel/AB.json") == images["pixelAbSha256"])
        else:
            optional("image_trx_and_results_hashes", args.require_trx)
        comparison = []
        for prefix, version in [("album-base-rc4", "2.3.0+" + BASE), ("album-rc4", VERSION)]:
            seq = [load(f"selection/{prefix}-pair{i}.json") for i in range(1, 4)]
            check("published_versions_and_timing_" + prefix, all(o["version"] == version and [r["n"] for r in o["rows"]] == [50, 500, 2000, 5000] and
                  all(len(r["samples"]) == 9 and statistics.median(r["samples"]) == r["medianMs"] for r in o["rows"]) for o in seq))
            comparison.append((statistics.median(o["rows"][-1]["medianMs"] for o in seq), statistics.median(o["rows"][-1]["medianAllocatedBytes"] for o in seq)))
        check("selection_5000_median_and_allocation", comparison == [(18.5731, 440104), (0.2041, 210472)])
        with (root / "tests/rc4/locations.tsv").open(encoding="utf-8-sig", newline="") as handle:
            locations = list(csv.DictReader(handle, delimiter="\t"))
        with (root / "tests/rc4/final01/candidate-failures.tsv").open(encoding="utf-8-sig", newline="") as handle:
            nonpassing = list(csv.DictReader(handle, delimiter="\t"))
        check("every_failure_and_skip_has_a_source_location", Counter(x["rc4"] for x in locations) == {"Failed": 166, "NotExecuted": 91} and
              all(safe_relative(x["path"]) and int(x["line"]) > 0 for x in locations) and
              Counter((x["rc4"], x["class"], x["method"], x["row_name"]) for x in locations) ==
              Counter((x["outcome"], x["class"].split(".")[-1], x["method"], x["row_name"]) for x in nonpassing))

    section("additional_rc4_evidence", extras_section)
    counts = dict(Counter(x["status"] for x in checks))
    status = "FAIL" if counts.get("FAIL") else "PARTIAL" if counts.get("UNVERIFIED") else "PASS"
    report = {"status": status, "scope": "Offline recorded-evidence consistency only; no executable/test/browser launch, no new pixel or UI acceptance.",
              "sourceCommit": COMMIT, "generatedUtc": datetime.now(timezone.utc).isoformat(), "checkCounts": counts,
              "checks": checks, "details": details, "evidenceFileSha256": evidence_files,
              "limitations": ["Hashes bind existing records and optional package bytes; they do not prove all product behavior correct.",
                              "Recorded visual review remains its original claim; this script does not inspect image content.",
                              "Recorded RGB16 parity is compared, not recomputed from RAW or TIFF by this gate.",
                              "Passing evidence consistency does not erase full-test failures, unsupported inputs or environment limits."]}
    output = args.output or root / "rc4-checks.json"
    output.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"status": status, "checkCounts": counts, "fullTRXComplete": details.get("fullTRX", {}).get("complete")}))
    return 1 if counts.get("FAIL") else 0


if __name__ == "__main__":
    raise SystemExit(main())
