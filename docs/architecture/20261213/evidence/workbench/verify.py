"""Verify existing isolated QA artifacts without launching or writing product data.

python verify.py --root <local-workbench-root> --cases candidate03 packed01 rc2 rc2b
Append later cases (e.g. rc3) explicitly. Output defaults beside this script.
Only allowlisted identifiers, states, counts and hashes enter verified.json.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import sqlite3
from collections import Counter
from datetime import datetime, timezone
from pathlib import Path


def load(path: Path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(path: Path) -> str:
    with path.open("rb") as stream:
        value = hashlib.file_digest(stream, "sha256")
    return value.hexdigest()


def within(path: Path, root: Path) -> Path:
    result = path.resolve()
    if not result.is_relative_to(root.resolve()):
        raise ValueError("Artifact path outside isolated case")
    return result


def file_from_record(value: str, root: Path) -> Path:
    # Persisted Windows paths can contain repeated separators; Path normalizes them.
    return within(Path(value), root)


def select(con, table, columns):
    # All identifiers are code constants; never interpolate artifact values as SQL.
    return [dict(row) for row in con.execute(
        "SELECT " + ",".join(columns) + " FROM " + table)]


def database(path: Path, tables):
    # mode=ro rejects absent files rather than creating an empty database. Do not
    # use immutable=1: a genuine WAL must remain visible to the reader.
    with sqlite3.connect(path.resolve().as_uri() + "?mode=ro", uri=True) as con:
        con.row_factory = sqlite3.Row
        integrity = [row[0] for row in con.execute("PRAGMA integrity_check")]
        foreign = list(con.execute("PRAGMA foreign_key_check"))
        data = {name: select(con, name, columns) for name, columns in tables.items()}
    return {"integrity": integrity, "foreignKeyViolations": len(foreign)}, data


MAIN_TABLES = {
    "Projects": ["Id", "IsArchived", "SourceOnlineSelectionProjectId"],
    "ShootBookings": ["Id", "ProjectId", "Revision", "IsArchived"],
    "TetherSessions": ["Id", "ProjectId", "State", "CopyToProject", "CopyToBackup", "LastErrorCode"],
    "TetherAssets": ["Id", "SessionId", "ProjectId", "SourcePath", "ProjectCopyPath", "BackupCopyPath",
                     "FileSize", "StabilityState", "ProcessingState", "PreviewState", "LastErrorCode"],
    "TetherAssetLibraryLinks": ["TetherAssetId", "LibraryId", "AssetId", "SourceContentHash", "State", "LastErrorCode"],
    "CrossModuleOperations": ["OperationId", "OperationType", "SourceId", "LibraryId", "AssetId", "State",
                              "AttemptCount", "PayloadHash", "LastErrorCode"],
}
LIBRARY_TABLES = {
    "AssetItems": ["AssetId", "SourcePath", "ContentHash", "FileSize", "Width", "Height", "ImportMode",
                   "ManagedCopyPath", "IsMissing", "IsArchived"],
    "ProjectAssetLinks": ["ProjectId", "AssetId", "Role"],
    "BookingAssetLinks": ["BookingId", "AssetId"],
}


def verify_case(root: Path, name: str):
    case = within(root / name, root)
    checks = []

    def check(label, condition):
        checks.append({"check": label, "status": "PASS" if condition else "FAIL"})

    stages = load(case / "RESULTS.private.json")
    if not isinstance(stages, list) or not stages:
        raise ValueError("No stage results")
    launch = load(case / "launch.private.json")
    exit_record = load(case / "exit.private.json")
    check("stage_names_unique", len({x["stage"] for x in stages}) == len(stages))
    check("exit_observation_same_process", exit_record["Id"] == launch["Id"])
    check("normal_close_stage_recorded", any(x["stage"] == "09-normal-close" for x in stages))
    stage_summary = [{"stage": x["stage"], "status": x["status"],
                      "screenshotRecorded": bool(x.get("screenshot"))} for x in stages]
    source = within(case / "sources/ARCH_0001.jpg", case)
    watch = within(case / "watch/ARCH_0002.jpg", case)
    source_hash, watch_hash = digest(source), digest(watch)
    check("synthetic_source_equals_watch_receipt", source_hash == watch_hash)

    main_info, rows = database(case / "runtime/Data/pixel-tart.db", MAIN_TABLES)
    check("main_database_integrity", main_info["integrity"] == ["ok"])
    check("main_database_foreign_keys", main_info["foreignKeyViolations"] == 0)
    for table in ["Projects", "ShootBookings", "TetherSessions", "TetherAssets"]:
        check(table + "_exactly_one", len(rows[table]) == 1)
    # Never accept an empty observation as a passing relationship.
    project, booking = rows["Projects"][0], rows["ShootBookings"][0]
    session, tether = rows["TetherSessions"][0], rows["TetherAssets"][0]
    project_id = project["Id"]
    check("project_booking_session_asset_same_project", all(
        x["ProjectId"] == project_id for x in [booking, session, tether]))
    check("project_and_booking_not_archived", project["IsArchived"] == 0 and booking["IsArchived"] == 0)
    check("asset_belongs_to_session", tether["SessionId"] == session["Id"])
    check("session_stopped", session["State"] == "Stopped")
    check("stable_receipt_and_preview_ready", tether["StabilityState"] == "Stable" and tether["PreviewState"] == "Ready")
    tether_source = file_from_record(tether["SourcePath"], case)
    check("tether_source_is_watch_file", tether_source == watch.resolve())
    check("tether_source_hash_and_size", digest(tether_source) == watch_hash and tether_source.stat().st_size == tether["FileSize"])

    planning_root = case / "runtime/Data/ProjectPlanning"
    planning_files = list(planning_root.glob("*.planning.json"))
    shot_files = list((case / "runtime/Data/ProjectShots").glob("*.shots.json"))
    check("exactly_one_planning_and_shot_document", len(planning_files) == 1 and len(shot_files) == 1)
    planning, shots = load(planning_files[0]), load(shot_files[0])
    document = planning["Document"]["Package"]
    check("planning_booking_project_link", planning["ProjectId"] == project_id and planning["BookingId"] == booking["Id"])
    check("planning_document_project_identity", document["ProjectId"] == project_id and bool(document["DocumentId"]))
    check("shot_catalog_project_and_nonempty", shots["ProjectId"] == project_id and len(shots["Shots"]) > 0)
    check("shot_identities_unique_and_project_bound", len({x["ShotId"] for x in shots["Shots"]}) == len(shots["Shots"]) and
          all(x["ProjectId"] == project_id for x in shots["Shots"]))
    check("document_shots_match_catalog", set(document["ShotIds"]) == {x["ShotId"] for x in shots["Shots"]})
    check("current_shot_not_selected_and_no_capture_assignment_claimed", planning.get("CurrentShotId") is None and
          len(planning.get("CapturedAssets") or []) == 0)
    copies = []
    references = planning["Document"]["References"]
    check("nonempty_project_reference_copies", len(references) > 0 and all(x.get("ProjectCopy") for x in references))
    for reference in references:
        copy = reference["ProjectCopy"]
        target = within(planning_root / copy["RelativePath"], planning_root)
        original = file_from_record(copy["OriginalPath"], case)
        actual_hash = digest(target)
        valid = (copy["ProjectId"] == project_id and copy["DocumentId"] == document["DocumentId"] and
                 copy["ReferenceId"] == reference["Source"]["ReferenceId"] and
                 actual_hash == copy["Sha256"].lower() == digest(original) == source_hash and
                 target.stat().st_size == copy["Bytes"])
        check("project_copy_identity_source_hash_and_bytes_" + copy["ReferenceId"], valid)
        copies.append({"referenceId": copy["ReferenceId"], "sha256": actual_hash, "bytes": target.stat().st_size,
                       "matchesSource": actual_hash == source_hash, "status": "PASS" if valid else "FAIL"})

    library_expected = any(x["stage"] == "05c-library" and x["status"] == "PASS" for x in stages)
    library = {"present": False}
    if library_expected:
        library_root = within(case / "ArchiveQA.ptlibrary", case)
        manifest = load(library_root / "library.manifest.json")
        lib_info, lib = database(within(library_root / manifest["database_relative_path"], library_root), LIBRARY_TABLES)
        check("library_database_integrity", lib_info["integrity"] == ["ok"])
        check("library_database_foreign_keys", lib_info["foreignKeyViolations"] == 0)
        check("library_exactly_one_asset_and_project_link", len(lib["AssetItems"]) == 1 and len(lib["ProjectAssetLinks"]) == 1)
        check("library_exactly_one_bridge_and_operation", len(rows["TetherAssetLibraryLinks"]) == 1 and len(rows["CrossModuleOperations"]) == 1)
        item, link, operation = lib["AssetItems"][0], rows["TetherAssetLibraryLinks"][0], rows["CrossModuleOperations"][0]
        item_source = file_from_record(item["SourcePath"], case)
        check("library_asset_source_hash_and_bytes", item_source == watch.resolve() and digest(item_source) == watch_hash == item["ContentHash"].lower()
              and item["FileSize"] == item_source.stat().st_size)
        check("library_asset_is_reference_not_managed_copy", item["ImportMode"] == "Reference" and item["ManagedCopyPath"] is None)
        check("bridge_matches_source_and_library_asset", link["TetherAssetId"] == tether["Id"] and link["LibraryId"] == manifest["library_id"]
              and link["AssetId"] == item["AssetId"] and link["SourceContentHash"].lower() == watch_hash and link["State"] == "Ready")
        check("operation_matches_bridge_and_is_ready", operation["OperationType"] == "TetherToLibrary" and operation["SourceId"] == tether["Id"]
              and operation["LibraryId"] == manifest["library_id"] and operation["AssetId"] == item["AssetId"]
              and operation["PayloadHash"].lower() == watch_hash and operation["State"] == "Ready" and operation["AttemptCount"] > 0)
        check("project_asset_link_matches", lib["ProjectAssetLinks"][0]["ProjectId"] == project_id and
              lib["ProjectAssetLinks"][0]["AssetId"] == item["AssetId"])
        check("no_booking_asset_link_without_frozen_current_shot", len(lib["BookingAssetLinks"]) == 0)
        check("tether_processing_ready", tether["ProcessingState"] == "Ready" and tether["LastErrorCode"] is None)
        library = {"present": True, "libraryId": manifest["library_id"], "database": lib_info,
                   "contentMode": manifest["content_mode"], "assetCount": len(lib["AssetItems"]),
                   "projectLinkCount": len(lib["ProjectAssetLinks"]), "bookingLinkCount": len(lib["BookingAssetLinks"]),
                   "assetId": item["AssetId"], "importMode": item["ImportMode"], "sha256": item["ContentHash"].lower(),
                   "bridgeState": link["State"], "operationState": operation["State"], "attemptCount": operation["AttemptCount"]}
    else:
        check("no_library_expected_offline_receipt_retained", tether["ProcessingState"] == "PartiallyCompleted" and tether["LastErrorCode"] == "LIBRARY_OFFLINE"
              and not rows["TetherAssetLibraryLinks"] and not rows["CrossModuleOperations"])

    saved_path = case / "synthetic.ptstudio.json"
    saved = {"present": saved_path.is_file()}
    if saved_path.is_file():
        work = load(saved_path)
        targets = work["targets"]
        check("saved_workfile_nonempty_project_bound", len(targets) == 1 and work.get("workflowProjectId") == project_id)
        check("saved_workfile_source_and_version_identity", all(file_from_record(x["path"], case) == source.resolve() and
              x["sourceHash"].lower() == source_hash and x["editVersions"] and
              all(v["sourceHash"].lower() == source_hash for v in x["editVersions"]) for x in targets))
        saved.update({"sha256": digest(saved_path), "targetCount": len(targets), "workflowProjectId": work.get("workflowProjectId"),
                      "targetsAreExternalSources": all(x.get("libraryId") is None and x.get("assetId") is None for x in targets)})
    late_path = case / "saved-and-exited.json"
    late = None
    if late_path.is_file():
        late_record = load(late_path)
        verified = (late_record["sameProcess"] == launch["Id"] and late_record["saveDialogConfirmed"] is True and
                    late_record["exitCode"] == 0 and saved_path.is_file() and
                    late_record["workFileSha256"].lower() == digest(saved_path) and late_record["targets"] == saved.get("targetCount"))
        check("supplemental_saved_and_exited_matches_original_process_and_workfile", verified)
        late = {"status": "PASS" if verified else "FAIL", "sameProcessVerified": late_record["sameProcess"] == launch["Id"],
                "saveDialogConfirmed": bool(late_record["saveDialogConfirmed"]), "exitCode": late_record["exitCode"],
                "workFileSha256": late_record["workFileSha256"].lower()}
    initial_exit_ok = exit_record["exited"] is True and exit_record["exitCode"] == 0
    check("eventual_normal_exit_observed", initial_exit_ok or late is not None and late["status"] == "PASS")

    screenshots = [{"file": p.name, "sha256": digest(p), "bytes": p.stat().st_size} for p in sorted(case.glob("*.png"))]
    check("nonempty_screenshots", len(screenshots) > 0)
    known_zero = name in {"rc2", "rc2b"}
    ui = {"stagePassMeansNavigationOnly": True, "pixelsAnalyzedByThisScript": False,
          "library07dScreenshot": next((x for x in screenshots if x["file"] == "07d-library.png"), None),
          "libraryAssetDisplay": "FAIL" if known_zero else "UNVERIFIED",
          "observation": ("Prior visual review observed 0 items in 07d-library.png although read-only database contains an asset; hash retained for reconciliation."
                          if known_zero else "This verifier cannot infer displayed image count from navigation stage or database rows.")}
    visible_path = case / "library-visible.json"
    if visible_path.is_file():
        observed = load(visible_path)
        visible_ok = (library.get("assetCount") == 1 and observed.get("count") == 1 and observed.get("allAssetsCount") == 1
                      and observed.get("assetId") == library.get("assetId") and observed.get("name") == "ARCH_0002.jpg"
                      and ui["library07dScreenshot"] is not None)
        check("visible_library_observer_matches_committed_asset", visible_ok)
        ui["visibleObserver"] = {key: observed.get(key) for key in ["count", "allAssetsCount", "assetId"]}
        ui["visibleObserverSha256"] = digest(visible_path)
        ui["libraryAssetDisplay"] = "PARTIAL" if visible_ok else "FAIL"
        ui["observation"] = "Read-only visual-tree observer found the committed card and count; screenshot still requires independent visual review."
        # This is an explicit human-readable review attestation, bound to exact
        # image bytes. It is not image analysis performed by this verifier.
        visual_reviews = {
            "rc4": {"sha256": "c453b10ba89a4a9dbe8a94ae1cc6c9de5338a9b268e2e658ee39715ac7ff91c8", "assetCount": 1,
                    "fileName": "ARCH_0002.jpg", "dimensions": [640, 480],
                    "result": "PASS", "method": "Viewed original RC4 07d-library.png: one gradient thumbnail, matching filename, dimensions, sidebar and footer counts."},
            "rc3": {"sha256": "1d8437aa05f3ab8719b8c73ffaa052f88858d551c7a1083eaf5625742679480a", "assetCount": 1,
                    "fileName": "ARCH_0002.jpg", "dimensions": [640, 480],
                    "result": "PASS", "method": "Viewed local 07d-library.png: one gradient thumbnail, matching filename and dimensions; sidebar and footer both show one asset."},
        }
        review = visual_reviews.get(name)
        if review is not None:
            matches = ui["library07dScreenshot"] is not None and review["sha256"] == ui["library07dScreenshot"]["sha256"]
            check("visual_review_bound_to_original_screenshot", matches)
            ui["visualReview"] = review
            ui["libraryAssetDisplay"] = "PASS" if visible_ok and matches else "FAIL"
            ui["observation"] = "Observer/database IDs match and independent local screenshot review confirms one displayed asset. Earlier rc2/rc2b failures remain recorded separately."
    boundary = {"currentShotId": planning.get("CurrentShotId"), "capturedAssetRelations": len(planning.get("CapturedAssets") or []),
                "shotAssignmentValidated": False, "bookingAssetAssignmentValidated": False,
                "projectCopyIsPlanningReferenceNotTetherProjectCopy": True,
                "tetherProjectCopyEnabled": bool(session["CopyToProject"]), "tetherBackupCopyEnabled": bool(session["CopyToBackup"]),
                "tetherProjectCopyPresent": bool(tether["ProjectCopyPath"]), "tetherBackupCopyPresent": bool(tether["BackupCopyPath"]),
                "customerBrowserValidated": False, "endToEndSingleContinuousWorkflow": False,
                "note": "An unselected current shot does not establish a shot capture relation. Database Ready does not prove UI refresh. Reference import does not own the original file."}
    failed = sum(x["status"] == "FAIL" for x in checks)
    return {"case": name, "verificationStatus": "FAIL" if failed else "PASS", "productAcceptanceStatus": "PARTIAL",
            "checkCounts": dict(Counter(x["status"] for x in checks)), "checks": checks,
            "product": {"version": launch["version"], "exeSha256": launch["sha256"].lower(), "createdUtc": launch["createdUtc"]},
            "stageCounts": dict(Counter(x["status"] for x in stages)), "stages": stage_summary,
            "inputArtifactSha256": {name: digest(case / name) for name in
                                    ["launch.private.json", "exit.private.json", "RESULTS.private.json"]},
            "exit": {"initialExited": exit_record["exited"], "initialExitCode": exit_record["exitCode"],
                     "closeStageStatus": next(x["status"] for x in stages if x["stage"] == "09-normal-close"),
                     "supplementalSaveAndExit": late},
            "mainDatabase": main_info, "projectId": project_id, "bookingId": booking["Id"],
            "planning": {"documentId": document["DocumentId"], "revision": planning["Revision"],
                         "shotRevision": shots["Revision"], "shotIds": [x["ShotId"] for x in shots["Shots"]],
                         "sha256": digest(planning_files[0]), "shotsSha256": digest(shot_files[0]), "copies": copies},
            "syntheticImages": {"sourceSha256": source_hash, "watchSha256": watch_hash, "sourceBytes": source.stat().st_size},
            "tether": {key: tether[key] for key in ["Id", "SessionId", "StabilityState", "ProcessingState", "PreviewState", "LastErrorCode"]},
            "library": library, "savedStudio": saved, "ui": ui, "boundaries": boundary, "screenshots": screenshots}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", required=True, type=Path)
    parser.add_argument("--cases", nargs="+", default=["candidate03", "packed01", "rc2", "rc2b", "rc3"])
    parser.add_argument("--output", type=Path, default=Path(__file__).with_name("verified.json"))
    args = parser.parse_args()
    if len(set(args.cases)) != len(args.cases) or any(not re.fullmatch(r"[A-Za-z0-9_-]+", x) for x in args.cases):
        parser.error("Cases must be unique simple names")
    root = args.root.resolve(strict=True)
    results = []
    for name in args.cases:
        try:
            result = verify_case(root, name)
        except Exception as error:
            # Exception messages and tracebacks can contain private absolute paths.
            result = {"case": name, "verificationStatus": "FAIL", "productAcceptanceStatus": "UNVERIFIED",
                      "errorType": type(error).__name__, "note": "Incomplete or invalid artifacts; no empty-set PASS."}
        results.append(result)
        print(name, result["verificationStatus"], result.get("checkCounts", {}))
    payload = {"schemaVersion": 1, "generatedUtc": datetime.now(timezone.utc).isoformat(),
               "method": "Existing artifacts only; Python sqlite3 URI mode=ro, JSON relationship and SHA-256 checks; no product/browser launch.",
               "limitations": ["Input paths and private names are not exported.", "Current read-only database state is not a screenshot-time snapshot.",
                               "PASS means artifact consistency, not full product acceptance or visual validation.",
                               "Known rc2/rc2b visual discrepancies remain FAIL even when navigation and database checks pass.",
                               "RC2 initial blocked close and subsequent save/exit are separate observations."],
               "cases": results}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    return 1 if any(x["verificationStatus"] == "FAIL" for x in results) else 0


if __name__ == "__main__":
    raise SystemExit(main())
