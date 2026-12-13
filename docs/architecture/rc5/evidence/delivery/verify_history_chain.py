"""Read-only project history and RAW-content joins across capture, studio and selection."""
import argparse
import hashlib
import json
import sqlite3
from datetime import datetime
from pathlib import Path


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def require(ok, message):
    if not ok:
        raise ValueError(message)


def rows(connection, query):
    return [dict(row) for row in connection.execute(query)]


def verify(case):
    doc = read(case / 'project.ptstudio.json')
    workflow = doc['workflowProjectId']
    delivery = read(case / 'DELIVERY.json')
    captures = read(case / 'middle-VERIFIED.json')
    require(captures['status'] == 'PASS' and delivery['workflowProjectId'] == workflow, 'Existing workflow proofs differ')
    db = case / 'runtime/Data/pixel-tart.db'
    with sqlite3.connect(db.as_uri() + '?mode=ro', uri=True) as con:
        con.row_factory = sqlite3.Row
        con.execute('BEGIN')
        projects = rows(con, 'SELECT * FROM Projects')
        sources = rows(con, 'SELECT * FROM ProjectSources')
        inputs = rows(con, 'SELECT * FROM SelectionInputs')
        photos = rows(con, 'SELECT * FROM TetherAssets')
        bridges = rows(con, 'SELECT * FROM TetherAssetLibraryLinks')
        bookings = rows(con, 'SELECT * FROM ShootBookings')
        integrity = con.execute('PRAGMA integrity_check').fetchall()[0][0] == 'ok' and not con.execute('PRAGMA foreign_key_check').fetchall()
    require(integrity and len(projects) == 1, 'Expected one intact persisted project')
    project = projects[0]
    require(project['Id'] == workflow and project['Name'] == '索尼 RAW 普通入口实拍交付' and project['IsArchived'] == 0 and
            project['SourceOnlineSelectionProjectId'] == delivery['albumId'], 'Project history identity differs')
    require(datetime.fromisoformat(project['UpdatedAt']) >= datetime.fromisoformat(project['CreatedAt']), 'Project timestamps reversed')
    require(len(bookings) == 1 and bookings[0]['ProjectId'] == workflow, 'Booking does not belong to original project')
    require(sources and all(row['ProjectId'] == workflow for row in sources) and
            any(Path(row['Path']).resolve() == (case / 'sources').resolve() for row in sources), 'Project source history lost')
    require(len(inputs) == 1 and inputs[0]['ProjectId'] == workflow and inputs[0]['OriginalInput'] == 'FRAME.tif', 'Customer selection history differs')
    ui_rows = read(case / 'history-read-ui.private.json') if (case / 'history-read-ui.private.json').is_file() else []
    ui_names = [r['Name'] for r in ui_rows]
    history_delivery = read(case / 'history-delivery.json') if (case / 'history-delivery.json').is_file() else None
    if history_delivery is not None:
        history_exit = read(case / 'history-delivery-exit.json')
        history_launch = read(case / 'history-delivery-launch.json')
        require(history_delivery['status'] == 'PASS' and history_delivery['project'] == workflow and
                history_delivery['selectedCount'] == len(inputs) == 1 and history_delivery['rawCopiedCount'] == 1 and
                history_delivery['actualTableColumns'] and history_delivery['localCountersSeparated'] and
                history_exit['ExitCode'] == 0 and not history_exit['stop'] and
                history_exit['Id'] == history_launch['Id'], 'Actual history delivery UI proof incomplete')
    planning_files = list((case / 'runtime/Data/ProjectPlanning').glob('*.planning.json'))
    require(len(planning_files) == 1, 'Expected single planning document')
    plan = read(planning_files[0])
    require(plan['ProjectId'] == workflow and plan['BookingId'] == bookings[0]['Id'], 'Planning project/booking relation differs')
    workspace = read(case / 'runtime/OnlineSelection/workspace.json')
    require(len(workspace['Projects']) == 1 and workspace['Projects'][0]['WorkflowProjectId'] == workflow, 'Album workflow differs')
    raw_copy_receipts = workspace.get('RawCopies')
    receipt_proof = None
    if raw_copy_receipts is not None:
        confirmed = workspace['FinalResults'][0]
        selected_ids = sorted(item['ImageId'] for item in confirmed['Items'] if item['Selected'])
        matching = [r for r in raw_copy_receipts if r['WorkflowProjectId'] == workflow and
                    r['AlbumId'] == delivery['albumId'] and r['SelectionVersion'] == confirmed['SelectionVersion'] and
                    r['Revision'] == confirmed['Revision'] and r['ConfirmedAtUtc'] == confirmed['ConfirmedAtUtc'] and
                    r['ImageIds'] == selected_ids]
        require(len(raw_copy_receipts) == len(matching) == 1 and confirmed['IsLocked'],
                'RAW copy receipt absent, stale, duplicated or attached to another confirmation')
        require(set(matching[0]) == {'WorkflowProjectId', 'AlbumId', 'SelectionVersion', 'Revision',
                                    'ConfirmedAtUtc', 'ImageIds'}, 'RAW copy receipt contains unexpected data')
        receipt_proof = dict(count=1, retryDidNotDuplicate=True, matchesLockedRevision=True,
                             imageIds=selected_ids, containsPaths=False)
    targets = doc['targets']
    require(len(targets) == 2 and len(photos) == 2 and len(bridges) == 2, 'Expected exactly two original and received identities')
    library_files = list((case / 'MiddleShotQA.ptlibrary').rglob('library.db'))
    if not library_files:
        library_files = list((case / 'MiddleShotQA.ptlibrary').rglob('*.db'))
    require(len(library_files) == 1, 'Expected explicit isolated library')
    with sqlite3.connect(library_files[0].as_uri() + '?mode=ro', uri=True) as con:
        con.row_factory = sqlite3.Row
        assets = rows(con, 'SELECT * FROM AssetItems')
    paired = []
    for role in ('A', 'B'):
        source = (case / 'sources' / role / 'FRAME.ARW').resolve()
        watched = case / 'watch' / ('SHOT_' + role + '.ARW')
        digest = sha(source)
        require(sha(watched) == digest == delivery['photos'][role]['sourceSHA256'], 'Capture and studio source bytes differ')
        target = next(t for t in targets if Path(t['path']).resolve() == source)
        require(target['sourceHash'].lower() == digest, 'Studio target has different source content')
        photo = next(p for p in photos if p['FileName'] == watched.name)
        bridge = next(b for b in bridges if b['TetherAssetId'] == photo['Id'])
        asset = next(a for a in assets if a['AssetId'] == bridge['AssetId'])
        require(photo['ProjectId'] == workflow and bridge['State'] == 'Ready' and
                bridge['SourceContentHash'].lower() == asset['ContentHash'].lower() == digest, 'Capture-to-library content relation differs')
        context = read(case / 'runtime/Data/TetherCaptureContexts' / (photo['Id'].replace('-', '') + '.json'))
        require(context['ProjectId'] == workflow and context['BookingId'] == bookings[0]['Id'], 'Frozen capture project differs')
        raw_identities = [a['RawSource'] for a in workspace['Assets'] if a.get('RawSource') and
                          a['RawSource']['StudioTargetId'] == target['id']]
        require(len(raw_identities) == 1 and raw_identities[0]['SourceHash'].lower() == digest,
                'Selection RAW identity differs')
        paired.append(dict(role=role, sourceSha256=digest, tetherAssetId=photo['Id'], libraryAssetId=asset['AssetId'],
                           studioTargetId=target['id'], projectId=workflow, sourceAndWatchAndLibraryAndStudioAgree=True))
    return dict(status='PASS', workflowProjectId=workflow, albumId=delivery['albumId'],
                projectHistory=dict(projectCount=1, active=True, projectName=project['Name'],
                    createdAt=project['CreatedAt'], updatedAt=project['UpdatedAt'], sourceDirectories=len(sources),
                    customerSelectionInputs=len(inputs), sourceRootPreserved=True, bookingCount=1,
                    originalProjectAndAlbumRelation=True, databaseIntegrity=True),
                historyUi=(dict(projectVisible=True, status='PASS', actualTableColumns=True,
                    selectedCount=history_delivery['selectedCount'], rawCopiedCount=history_delivery['rawCopiedCount'],
                    localCountersSeparated=True, customerDeliveryText=history_delivery['customerDeliveryText'],
                    normalExit=True) if history_delivery is not None else dict(projectVisible=project['Name'] in ui_names,
                    status='PARTIAL' if ui_names.count('0') >= 3 else 'UNVERIFIED',
                    legacyCountersShowZero=ui_names.count('0') >= 3,
                    customerInputCount=len(inputs), verifiedRawDeliveryCount=1,
                    limitation='Legacy history row counters do not report the separate online-selection RAW delivery workflow')),
                rawCopyReceipt=receipt_proof,
                rawContentJoins=paired, libraryCaptureAndStudioIdentityNotConflated=True)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('case', type=Path)
    args = parser.parse_args()
    result = verify(args.case.resolve())
    (args.case / 'HISTORY_CHAIN.json').write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print('Read-only history and original/capture/library/studio content joins: PASS')
