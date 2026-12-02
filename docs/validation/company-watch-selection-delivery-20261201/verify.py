"""Verify one local ordinary-EXE run. Requires Pillow. Prints sanitized JSON only."""
import argparse
import hashlib
import json
from pathlib import Path
import sqlite3
from contextlib import closing
from PIL import Image, ImageChops, ImageStat


def require(ok, message):
    if not ok:
        raise ValueError(message)


def get(path):
    return json.loads(path.read_bytes())


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def rows(path, sql):
    with closing(sqlite3.connect(path.resolve().as_uri() + '?mode=ro', uri=True)) as db:
        db.row_factory = sqlite3.Row
        return [dict(row) for row in db.execute(sql)]


def verify(root):
    runtime = root / 'runtime'
    db = runtime / 'Data/pixel-tart.db'
    library, = (root / 'library-home').glob('*.ptlibrary/database/asset-library-v16.db')
    project = get(root / 'project.json')['id']
    work = get(root / 'case.ptstudio.json')
    workspace = get(runtime / 'OnlineSelection/workspace.json')
    album, = workspace['Projects']
    server, = get(root / 'desktop-service-state/Data/selection-v1.json').values()
    landing_desktop=get(root/'desktop.json')
    require(landing_desktop['current'].startswith('KitaoQA_') and landing_desktop['current']!=landing_desktop['input'], 'input desktop was used')
    archive_path, = (root / 'archive').rglob('*.json')
    archive = get(archive_path)
    project_row, = rows(db, 'SELECT Id, SourceOnlineSelectionProjectId FROM Projects')
    require(project == project_row['Id'] == work['workflowProjectId'] == album['WorkflowProjectId'], 'workflow mismatch')
    require(album['Id'] == server['id'] == archive['SelectionProjectId'] == project_row['SourceOnlineSelectionProjectId'], 'album mismatch')
    require(server['locked'], 'album not locked')
    browser = get(root / 'desktop-browser-proof.json')
    require(browser['count'] == 2 and browser['locked'] and not browser['realPhone'], 'browser result mismatch')
    require(len(work['targets']) == len(workspace['Assets']) == len(archive['Items']) == len(server['assets']) == 2, 'expected pair')
    tether = rows(db, '''SELECT a.Id, a.SessionId, a.ProjectId, a.SourcePath, a.StabilityState, a.ProcessingState,
                    a.PreviewState, n.Rating, b.AssetId, b.LibraryId, b.SourceContentHash,
                    s.WatchDirectory, s.ImportExisting FROM TetherAssets a JOIN TetherAnnotations n ON a.Id=n.AssetId
                    JOIN TetherAssetLibraryLinks b ON b.TetherAssetId=a.Id JOIN TetherSessions s ON s.Id=a.SessionId''')
    catalog = rows(library, 'SELECT a.AssetId, a.SourcePath, a.ContentHash, a.Rating, p.ProjectId, p.Role FROM AssetItems a JOIN ProjectAssetLinks p ON p.AssetId=a.AssetId')
    require(len(tether) == len(catalog) == 2, 'expected two tether and library records')
    result = {}
    for key, rating in [('A', 4), ('B', 2)]:
        path = root / 'watched' / key / 'FRAME.jpg'
        sha = digest(path)
        asset, = [v for v in tether if Path(v['SourcePath']) == path]
        lib, = [v for v in catalog if v['AssetId'] == asset['AssetId']]
        target, = [v for v in work['targets'] if Path(v['path']) == path]
        require((asset['ProjectId'], lib['ProjectId'], lib['Role']) == (project, project, 'TetherCapture'), 'wrong library project')
        require((asset['StabilityState'], asset['ProcessingState'], asset['PreviewState'], asset['ImportExisting']) == ('Stable','Ready','Ready',0), 'not fresh ready landing')
        require(Path(asset['WatchDirectory']) == path.parent and Path(lib['SourcePath']) == path, 'wrong watch folder')
        require(not target.get('libraryId') and not target.get('assetId'), 'indexed target unexpectedly carried embedded library IDs')
        require(sha == digest(root / 'samples' / (key + '.jpg')) == lib['ContentHash'].lower() == asset['SourceContentHash'].lower() == target['sourceHash'].lower(), 'source hash mismatch')
        require(asset['Rating'] == lib['Rating'] == rating and target['selected'] == (key == 'B'), 'rating or selection mismatch')
        def prepared(image): return get(Path(image['LocalSourcePath'] + '.kitao-export.json'))
        photo, = [v for v in workspace['Assets'] if prepared(v)['StudioTargetId'] == target['id']]
        side = prepared(photo)
        require(side['SourceHash'].lower() == sha and photo['ProjectId'] == album['Id'] and not side.get('AssetId') and not side.get('LibraryId'), 'prepared snapshot mismatch')
        require(photo['Id'] == browser[key + 'ImageId'], 'browser photo identity')
        archive_item, = [i for i in archive['Items'] if i['ImageId'] == photo['Id']]
        server_item, = [i for i in server['assets'].values() if i['id'] == photo['Id']]
        require(archive_item['Selected'] == server_item['selected'] == (key == 'B'), 'confirmation mismatch')
        result[key] = dict(tetherId=asset['Id'], watchSession=asset['SessionId'], libraryId=asset['LibraryId'], assetId=asset['AssetId'], sourceSHA256=sha, rating=rating, studioTargetId=target['id'], editVersion=target['activeEditVersionId'], onlineImage=photo['Id'], clientSelected=archive_item['Selected'])
    require(result['A']['sourceSHA256'] != result['B']['sourceSHA256'], 'fixture collision')
    outputs = []
    for phase in ('first','second'):
        image, = (root / (phase+'-output')).rglob('*.jpg')
        side = get(Path(str(image)+'.kitao-export.json'))
        expected = result['B']
        require((side['SourceHash'].lower(), side['AssetId'], side['LibraryId'], side['EditVersionId']) == (expected['sourceSHA256'],None,None,expected['editVersion']), 'wrong output origin')
        require(digest(image) == side['OutputHash'].lower(), 'wrong output bytes')
        with Image.open(image) as f:
            rgb = f.convert('RGB'); rgbsha = hashlib.sha256(rgb.tobytes()).hexdigest(); icc=f.info.get('icc_profile',b'')
        errors = {}
        for k in ('A','B'):
            with Image.open(root / 'samples' / (k+'.jpg')) as ref:
                delta=ImageChops.difference(rgb, ref.convert('RGB')); errors[k]=[round(v,4) for v in ImageStat.Stat(delta).mean]
        require(sum(errors['B']) < .1*sum(errors['A']) and len(icc)>0, 'pixels/ICC inconsistent')
        outputs.append(dict(phase=phase,exportId=side['ExportId'],jpegBytes=image.stat().st_size,sha256=digest(image),decodedRGB=rgbsha,dimensions=list(rgb.size),iccBytes=len(icc),iccSHA256=hashlib.sha256(icc).hexdigest(),meanAbsoluteRGBToSource=errors))
    require(outputs[0]['sha256']==outputs[1]['sha256'] and outputs[0]['exportId']!=outputs[1]['exportId'], 're-export not independently equal')
    log=(root/'ui.log').read_text(encoding='utf-8-sig').splitlines()
    stages=['landed after watcher start: A/FRAME.jpg','live rating readback: 4','landed after watcher start: B/FRAME.jpg','live rating readback: 2','[WorkflowEditIndexedPhotos]','publish-product-album','wait desktop browser','sync','[OnlineSyncWorkflow]','verified path accepted: first-output','reopen-without-sync','verified path accepted: second-output']
    start=0
    for step in stages:
        start=next(i for i in range(start,len(log)) if step in log[i])+1
    reopen_log=log[next(i for i,line in enumerate(log) if 'reopen-without-sync' in line):]
    require(not any('OnlineSyncWorkflow' in line or '发布项目' in line for line in reopen_log),'reopen repeated publish/sync')
    saved=get(root/'studio-targets-before.json')
    require(len(saved)==2 and all(r['selected'] for r in saved),'both originals must be in preparation before confirmation')
    for checkpoint in ('studio-targets-first.json','studio-targets-reopen.json'):
        snapshot=get(root/checkpoint)
        require(len(snapshot)==2,'saved target count')
        for r in snapshot:
            side=Path(r['source']).parent.name
            require(r['id']==result[side]['studioTargetId'] and r['selected']==(side=='B'),'wrong persisted target selection')
    processes=[]
    for fp in sorted(root.glob('*-launch.json')):
        name=fp.name.removesuffix('-launch.json'); launch=get(fp); end=get(root/(name+'-exit.json')); require(launch['Id']==end['Id'] and not end['stop'], 'bad process record')
        require(launch['desktop']==landing_desktop['current'], 'wrong ordinary-EXE desktop')
        processes.append(dict(step=name,pid=launch['Id'],version=launch['version'],exeSHA256=launch['exeSha256'],exitCode=end['ExitCode'],privatePeak=end['peakPrivateBytes'],workingSetPeak=end['osPeakWorkingSetBytes'],stop=end['stop']))
    require(len(set(p['version'] for p in processes))==1 and len(set(p['exeSHA256'] for p in processes))==1,'different binaries')
    require({p['step'] for p in processes}=={'first','reopen'} and all(p['exitCode']==0 and max(p['privatePeak'],p['workingSetPeak'])<=2**31 for p in processes),'expected only two normally closed guarded ordinary EXEs')
    require(get(root/'reopen-launch.json')['projectId']==project and get(root/'first-launch.json')['projectId'] is None,'wrong startup project')
    return dict(status='PASS_WATCH_TO_DESKTOP_CLIENT_TO_REOPEN_EXPORT', project=project, album=album['Id'], version=server['version'], revision=server['revision'], confirmedUtc=server['confirmedAt'], browser=browser['anonymousDesktopChrome'], browserViewport=browser['desktopViewport'], physicalCamera='NOT_RUN', physicalPhone='NOT_RUN', archiveSHA256=digest(archive_path), assets=result, outputs=outputs, processes=processes)


if __name__ == '__main__':
    ap=argparse.ArgumentParser(description=__doc__); ap.add_argument('run_root',type=Path)
    print(json.dumps(verify(ap.parse_args().run_root.resolve()),indent=2))
