"""Verify the ordinary EXE same-name watch-folder run without changing its local state."""

import argparse
from contextlib import closing
import hashlib
import json
from pathlib import Path
import sqlite3


LIMIT = 2 ** 31
VERSION = "2.3.0+05a9291f99f330f7159423616653f09189ccd47a"
EXE = "2fd5b5fb234da77b4725da74b04f866ac2575d7833f762061b4782702e4f611a"
DLL = "b5decc4e0c68b7df65178638af21625990edca3e7f22d3e9cc9faa2e91592133"


def require(condition, description):
    if not condition:
        raise ValueError(description)


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def file_hash(path):
    with path.open("rb") as file:
        return hashlib.file_digest(file, "sha256").hexdigest()


def query(db, sql):
    with closing(sqlite3.connect(db.as_uri() + "?mode=ro", uri=True)) as connection:
        connection.row_factory = sqlite3.Row
        return [dict(row) for row in connection.execute(sql)]


def verify(root):
    runtime = root / "runtime/Data/pixel-tart.db"
    libraries = list((root / "library-home").glob("*.ptlibrary/database/asset-library-v16.db"))
    require(len(libraries) == 1, "Expected one isolated library")
    lib = libraries[0]
    project = read_json(root / "project.json")
    pid = project["id"]
    require(query(runtime, "SELECT Id, Name FROM Projects") == [{"Id": pid, "Name": project["name"]}],
            "UI-selected workflow project differs from the only persisted project")
    require(query(runtime, "SELECT ProjectId, Path FROM ProjectSources") ==
            [{"ProjectId": pid, "Path": str(root / "watched")}], "Wrong persisted source root")
    sessions = query(runtime, "SELECT Id, ProjectId, WatchDirectory, State, ImportExisting, CopyToProject, CopyToBackup FROM TetherSessions")
    require(len(sessions) == 2, "Expected two sequential top-level watch sessions")
    assets = query(runtime, """
        SELECT a.Id, a.SessionId, a.ProjectId, a.SourcePath, a.FileName, a.FileSize,
            a.StabilityState, a.ProcessingState, a.PreviewState,
            n.Rating, n.ClientFavorite, b.LibraryId, b.AssetId AS LibraryAssetId,
            b.SourceContentHash, b.State AS LinkState
        FROM TetherAssets a
        LEFT JOIN TetherAnnotations n ON n.AssetId = a.Id
        LEFT JOIN TetherAssetLibraryLinks b ON b.TetherAssetId = a.Id
    """)
    library_assets = query(lib, """
        SELECT a.AssetId, a.SourcePath, a.DisplayName, a.Rating, a.ContentHash,
            p.ProjectId, p.Role
        FROM AssetItems a LEFT JOIN ProjectAssetLinks p ON p.AssetId = a.AssetId
    """)
    require(len(assets) == len(library_assets) == 2, "Expected separate assets with two links")
    require(len({x["Id"] for x in assets}) == len({x["LibraryAssetId"] for x in assets}) == 2,
            "Asset identities collapsed")
    require(len({x["LibraryId"] for x in assets}) == 1 and None not in {x["LibraryId"] for x in assets},
            "Assets do not belong to one library")
    reopened = read_json(root / "reopened-library.json")
    require(any(x["Name"].startswith("共 2 个素材，当前显示 2 个") for x in reopened),
            "Expected two visible assets after reopen")
    rows = []
    for side, rating in (("A", 4), ("B", 2)):
        folder = root / "watched" / side
        source = folder / "FRAME.jpg"
        original = root / "samples" / (side + ".jpg")
        digest = file_hash(source)
        require(digest == file_hash(original), f"{side} landing changed the original bytes")
        session, = (x for x in sessions if Path(x["WatchDirectory"]) == folder)
        require((session["ProjectId"], session["State"], session["ImportExisting"], session["CopyToProject"], session["CopyToBackup"])
                == (pid, "Stopped", 0, 0, 0), f"{side} watch session was not the selected project / fresh landing")
        asset, = (x for x in assets if Path(x["SourcePath"]) == source)
        require((asset["SessionId"], asset["ProjectId"], asset["FileName"], asset["FileSize"]) ==
                (session["Id"], pid, "FRAME.jpg", source.stat().st_size), f"{side} tether asset targets the wrong file")
        require((asset["StabilityState"], asset["ProcessingState"], asset["PreviewState"], asset["LinkState"]) ==
                ("Stable", "Ready", "Ready", "Ready"), f"{side} file did not finish stability, ingest and preview")
        require((asset["Rating"], asset["ClientFavorite"], asset["SourceContentHash"].lower()) ==
                (rating, 0, digest), f"{side} tether rating or source digest differs")
        card, = (x for x in library_assets if x["AssetId"] == asset["LibraryAssetId"])
        require((Path(card["SourcePath"]), card["DisplayName"], card["Rating"], card["ContentHash"].lower(), card["ProjectId"], card["Role"]) ==
                (source, "FRAME.jpg", rating, digest, pid, "TetherCapture"), f"{side} library identity, project or rating differs")
        native_id = "AssetCard_" + card["AssetId"].replace("-", "").lower()
        require(any(x["AutomationId"] == native_id and x["Name"] == f"素材 FRAME.jpg，评分 {rating}"
                    and not x["IsOffscreen"] for x in reopened), f"{side} exact asset card/rating not visible after reopen")
        landed = read_json(root / ("landed-" + side + ".json"))
        require(any("就绪 1" in x["Name"] for x in landed) and any(x["Name"] == "FRAME.jpg" for x in landed)
                and any(x["kind"] == "ControlType.Slider" and x["Name"] == "照片评分" and x["value"] == str(rating)
                        for x in landed), f"{side} missing visible landing or rating proof")
        rows.append(dict(input=f"{side}/FRAME.jpg", sessionId=session["Id"], tetherAssetId=asset["Id"],
                         libraryAssetId=card["AssetId"], rating=rating, sha256=digest, bytes=source.stat().st_size))
    require(rows[0]["sha256"] != rows[1]["sha256"], "Fixtures must contain different image bytes")
    require(any(x["Name"].startswith("综合索引已更新：JPG 2，RAW 0，共 2 个文件")
                for x in read_json(root / "reopened-workflow.json")), "Project did not re-index both sources")
    desktop = read_json(root / "desktop.json")
    require(desktop["current"].startswith("KitaoQA_") and desktop["input"] != desktop["current"], "Wrong desktop isolation")
    processes = []
    for stage, resumed in (("first", None), ("reopen", pid)):
        launch, exit_info = (read_json(root / f"{stage}-{part}.json") for part in ("launch", "exit"))
        require((launch["version"], launch["exeSha256"], launch["dllSha256"], launch["desktop"], launch["projectId"]) ==
                (VERSION, EXE, DLL, desktop["current"], resumed), f"{stage} binary, desktop or project mismatch")
        require(launch["Id"] == exit_info["Id"] and exit_info["ExitCode"] == 0 and not exit_info["stop"] and
                exit_info["samples"] > 0 and max(exit_info["peakPrivateBytes"], exit_info["osPeakWorkingSetBytes"]) <= LIMIT,
                f"{stage} did not exit normally within the two guards")
        processes.append({"stage": stage, "pid": launch["Id"], **{k: v for k, v in exit_info.items() if k != "Id"}})
    require(processes[0]["pid"] != processes[1]["pid"], "Reopen must use a new ordinary EXE process")
    return dict(date="2026-12-01", status="PASS_ORDINARY_EXE_SAME_NAME_POST_LANDING_REOPEN",
                scope={"cameraShutter": "NOT_RUN", "remoteShutter": "NOT_RUN", "watchFolder": "PASS",
                       "projectIndexAndLibraryReopen": "PASS", "customerSelection": "SEPARATE_BRANCH"},
                version=VERSION, exeSha256=EXE, dllSha256=DLL, sourceTree="829426d93baed5bd8797298b585d4ab3e72bdc88",
                projectId=pid, projectName=project["name"], libraryId=assets[0]["LibraryId"], assets=rows,
                reopenedScanned={"jpeg": 2, "raw": 0}, separateInactiveDesktop=True, processes=processes,
                localEvidenceSha256={name: file_hash(root / name) for name in (
                    "ui.log", "landed-A.json", "landed-B.json", "reopened-library.json", "reopened-workflow.json")})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path, help="isolated local run directory")
    print(json.dumps(verify(parser.parse_args().root.resolve(strict=True)), indent=2))
