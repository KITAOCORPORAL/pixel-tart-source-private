"""Read only four isolated replay databases. Output contains no paths or photos."""
from collections import Counter
from contextlib import closing, contextmanager
import hashlib
import json
from pathlib import Path
import sqlite3
import sys


def require(value, message):
    if not value:
        raise ValueError(message)


def sha(file):
    with file.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


@contextmanager
def verified(file):
    before = sha(file)
    with closing(sqlite3.connect(file.resolve(strict=True).as_uri() + '?mode=ro', uri=True)) as db:
        db.execute('pragma query_only=ON')
        require(db.execute('pragma integrity_check').fetchall() == [('ok',)], 'integrity')
        require(not db.execute('pragma foreign_key_check').fetchall(), 'foreign keys')
        yield db
    require(sha(file) == before, 'database changed')


def check(root):
    data = json.loads((root / 'summary.json').read_bytes())
    c, client, studio = data['capture'], data['client'], data['studio']
    project, library = c['projectId'], c['libraryId']
    require(project == client['workflowProjectId'] == studio['project'] and library == studio['LibraryId'], 'identity mismatch')
    summary = dict(sourceCommit=data['sourceCommit'], project=project, library=library, readOnly=True)
    prior = None
    for phase in ['capture', 'studio']:
        folder = root / phase
        with verified(folder / 'runtime/Data/pixel-tart.db') as db:
            require(db.execute('select lower(Id) from Projects').fetchall() == [(project,)], 'project')
            require(db.execute('select lower(ProjectId),lower(Id) from ShootBookings').fetchall() == [(project,c['bookingId'])], 'calendar')
            require(db.execute('select lower(ProjectId),count(*) from TetherSessions group by 1').fetchall() == [(project,2)], 'sessions')
            pairs, = db.execute('''select count(*) from TetherAssets a join TetherAssets b on a.PairedAssetId=b.Id
                and b.PairedAssetId=a.Id and b.SessionId=a.SessionId and b.Extension<>a.Extension''').fetchone()
            require(pairs == c['pairedReceipts'] == 8, 'reciprocal candidates')
            rows = db.execute('''select lower(a.Id),lower(b.AssetId),lower(b.SourceContentHash) from TetherAssets a
                join TetherAssetLibraryLinks b on a.Id=b.TetherAssetId join TetherSessions s on s.Id=a.SessionId
                where lower(s.ProjectId)=? and s.ProjectId=a.ProjectId and lower(b.LibraryId)=? and b.State='Ready' ''', (project, library)).fetchall()
            require(len(rows) == len({x[0] for x in rows}) == c['count'] == 104, 'receipts')
            require(db.execute('select count(*) from TetherAssets').fetchone() == (104,), 'extra receipt')
            require(db.execute('select State,count(*) from CrossModuleOperations group by 1').fetchall() == [('Ready',104)], 'transfers')
            expected = [('BatchCompression','Completed',1)] if phase=='studio' else []
            require(db.execute('select Type,State,count(*) from Tasks group by 1,2').fetchall() == expected, 'compression job')
            if phase == 'studio':
                draft, = (folder / 'delivery').rglob('*.json')
                batch = json.loads(draft.read_bytes())
                require(project == batch['ProjectId'] and batch['ZipSha256'] == studio['ZipSha256'] and
                        batch['MailStatus']=='DraftOnly' and batch['Count']==20, 'batch identity')
                task, outcome = db.execute('select lower(Id), ResultSummary from Tasks where lower(ProjectId)=?', (project,)).fetchone()
                require(task == batch['CompressionTaskId'] and json.loads(outcome)['Succeeded']==20, 'delivery task')
                checkpoints = [json.loads(row[0]) for row in db.execute(
                    "select Checkpoint from TaskSteps where lower(TaskId)=? and Sequence<0 and State='Completed'", (task,))]
                require(len(checkpoints)==20 and all(c['TaskId'].lower()==task and c['Stage']=='Recorded' and c['HasOwnership']
                        for c in checkpoints), 'publication ownership')
            operations = db.execute('''select lower(OptionalSourceHash),lower(OptionalOutputHash) from OperationItems
                where State='Completed' ''').fetchall()
            require(db.execute('select count(*) from OperationItems').fetchone() == (len(operations),), 'unfinished operation')
        with verified(folder / 'PSYLOS1.ptlibrary/database/asset-library-v16.db') as db:
            items = db.execute('''select p.Role,lower(a.AssetId),lower(a.ContentHash) from ProjectAssetLinks p
                join AssetItems a on p.AssetId=a.AssetId where lower(p.ProjectId)=?''', (project,)).fetchall()
            require(db.execute('select count(*) from AssetItems').fetchone() == (len(items),), 'unlinked item')
            require(db.execute('select count(*) from ProjectAssetLinks').fetchone() == (len(items),), 'unexpected link')
        captured = {(i,h) for role,i,h in items if role=='TetherCapture'}
        require(captured == {(i,h) for _,i,h in rows} and len(captured)==c['distinctFileContents']==102, 'asset and source identity')
        state = (captured, set(rows))
        require(prior is None or prior == state, 'changed receipt or asset')
        prior = state
        roles = Counter(t[0] for t in items)
        require(roles == ({'TetherCapture':102} if phase=='capture' else {'TetherCapture':102, 'StudioExport':40}), 'asset roles')
        if phase=='studio':
            outputs = {sha(file) for kind,ext in [('jpeg','*.jpg'),('tiff','*.tif')] for file in (folder / kind).rglob(ext)}
            require(len(outputs)==40 and outputs=={h for role,i,h in items if role=='StudioExport'}, 'export identity')
            # The copy operation publishes an already encoded temporary file. The JPEG before
            # compression has a different hash, verified separately by the export and handoff tests.
            compressed = {sha(file) for file in (folder / 'compressed').rglob('*.jpg')}
            require(len(operations)==len(compressed)==20 and {(h,h) for h in compressed}==set(operations)
                    and {c['Hash'].lower() for c in checkpoints}==compressed, 'published compression hashes')
        else:
            require(not operations, 'early tasks')
        summary[phase] = dict(checkedDatabases=2, integrity='ok', foreignKeyViolations=0, unchanged=True,
            sessions=2, pairedRows=pairs, readyReceipts=len(rows), roles=roles, verifiedCompressionOperations=len(operations))
    return summary


if __name__ == '__main__':
    print(json.dumps(check(Path(sys.argv[1]).resolve(strict=True)), indent=2))
