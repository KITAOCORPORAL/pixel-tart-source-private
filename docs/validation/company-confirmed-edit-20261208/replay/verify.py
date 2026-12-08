"""Verify one completed ordinary desktop replay; write only redacted identifiers and measurements."""
import argparse
from contextlib import closing
from datetime import datetime
import hashlib
import json
from pathlib import Path
import re
import sqlite3

from PIL import Image, ImageChops, ImageStat


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read(path):
    return json.loads(path.read_bytes())


def one(items, name):
    items = list(items)
    require(len(items) == 1, f'{name}: expected one, found {len(items)}')
    return items[0]


def keyed(rows, key, expected, name):
    result = {row[key]: row for row in rows}
    require(len(rows) == len(result) and set(result) == set(expected), f'{name}: wrong or duplicated identities')
    return result


def sha(data):
    return hashlib.sha256(data).hexdigest()


def digest(path):
    return sha(path.read_bytes())


def rgb(path):
    with Image.open(path) as image:
        return image.convert('RGB')


def mae(a, b):
    require(a.size == b.size, 'unexpected pixel dimensions')
    return sum(ImageStat.Stat(ImageChops.difference(a, b)).mean) / 3


def same_keys(value):
    # Session documents use camel-case properties; receipt versions use Pascal-case.
    if isinstance(value, dict):
        return {k[:1].lower() + k[1:]: same_keys(v) for k, v in value.items()}
    if isinstance(value, list):
        return [same_keys(v) for v in value]
    return value


def sent_fingerprint(sidecar):
    # Non-indented prepared receipts embed the same System.Text.Json bytes hashed by ConfirmedFingerprint.
    text = sidecar.read_text(encoding='utf-8-sig')
    marker = one(re.finditer(r'"SelectionVersion"\s*:\s*', text), 'serialized selection version')
    start = marker.end()
    version, length = json.JSONDecoder().raw_decode(text[start:])
    require(version == json.loads(text)['SelectionVersion'], 'embedded selection version mismatch')
    return sha(text[start:start + length].encode())


def rows(path, query):
    with closing(sqlite3.connect(path.resolve(strict=True).as_uri() + '?mode=ro', uri=True)) as db:
        db.row_factory = sqlite3.Row
        return [dict(row) for row in db.execute(query)]


def exposure(version):
    node = one((n for n in version['stack']['nodes'] if n['enabled'] and n['type'] == 7), 'enabled BasicTone')
    return node['numericParameters']['exposure']


def guard(root, phase, workflow):
    start, end = [read(root / f'{phase}-{suffix}.json') for suffix in ('launch', 'exit')]
    require(start['Id'] == end['Id'] and start['projectId'] == workflow, f'{phase}: process identity')
    require(end['ExitCode'] == 0 and end['stop'] is False and not (root / f'{phase}-STOP.json').exists(), f'{phase}: abnormal exit')
    with (root / f'{phase}-samples.jsonl').open(encoding='utf-8-sig') as file:
        samples = [json.loads(line) for line in file]
    require(len(samples) == end['samples'] and samples, f'{phase}: missing guard samples')
    for key, peak in [('privateBytes', 'peakPrivateBytes'), ('osPeakWorkingSetBytes', 'osPeakWorkingSetBytes')]:
        require(0 < max(s[key] for s in samples) == end[peak] <= 2 * 1024**3, f'{phase}: {peak} guard')
    require(all(re.fullmatch('[a-fA-F0-9]{64}', start[k]) for k in ('exeSha256', 'dllSha256', 'coreSha256')), 'build hashes')
    return {**{k: start[k] for k in ('Id', 'version', 'exeSha256', 'dllSha256', 'coreSha256')},
            **{k: end[k] for k in ('samples', 'peakPrivateBytes', 'osPeakWorkingSetBytes', 'stop', 'ExitCode')}}


def output(root, phase, target, version_id, confirmed):
    folder = root / phase
    # Fail on any extra final file, including another encoded image with a different extension.
    files = [p for p in folder.iterdir() if p.is_file()]
    photo = one((p for p in files if p.suffix.lower() in ('.jpg', '.jpeg')), phase + ' JPEG')
    side = Path(str(photo) + '.kitao-export.json')
    require(set(files) == {photo, side}, phase + ': unexpected output files')
    receipt = read(side)
    require(read(one(folder.rglob('task.json'), phase + ' task')) == receipt, phase + ': task differs from receipt')
    require(receipt['CompletionState'] == 'Completed' and receipt['ExportId'] == receipt['ManagedTaskId'], phase + ': incomplete task')
    require(Path(receipt['OutputPath']) == photo and receipt['OutputHash'].lower() == digest(photo), phase + ': output hash/path')
    require((receipt['LibraryId'], receipt['AssetId'], receipt['SourceHash'].lower(), receipt['EditVersionId']) ==
            (target['libraryId'], target['assetId'], target['sourceHash'].lower(), version_id), phase + ': wrong photo/edit')
    if confirmed:
        require(receipt['StudioTargetId'] == target['id'], phase + ': wrong confirmed darkroom target')
    with Image.open(photo) as image:
        require(image.format == 'JPEG', phase + ': expected a JPEG')
        pixels = image.convert('RGB')
    recipe = receipt['RecipeSnapshot']
    require((recipe['Width'], recipe['Height']) == pixels.size and recipe['BitDepth'] == 8, phase + ': size/bit depth')
    return pixels, {'taskId': receipt['ManagedTaskId'], 'editVersionId': version_id, 'assetId': receipt['AssetId'],
                    'size': pixels.size, 'encodedSHA256': digest(photo), 'decodedRGB': sha(pixels.tobytes()),
                    'adjustmentFingerprint': recipe['AdjustmentFingerprint'].lower()}


def verify(root, baseline):
    workfiles = ['before-publication', 'after-confirm', 'after-main-change', 'manual-selection', 'after-reopen', 'project.ptstudio']
    docs = {name: read(root / (name + '.json')) for name in workfiles}
    base = docs['before-publication']
    workflow = base['workflowProjectId']
    originals = {label: root / label / 'FRAME.jpg' for label in 'AB'}
    source_pixels = {k: rgb(p) for k, p in originals.items()}
    require(mae(source_pixels['A'], source_pixels['B']) > 15, 'originals must be visibly distinct')
    sessions = {}
    for name, doc in docs.items():
        require(doc['workflowProjectId'] == workflow, name + ': workflow changed')
        mapping = keyed(doc['targets'], 'path', [str(p) for p in originals.values()], name)
        sessions[name] = {label: mapping[str(path)] for label, path in originals.items()}
    ws = read(root / 'runtime/OnlineSelection/workspace.json')
    album = one(ws['Projects'], 'desktop album'); album_id = album['Id']
    final = one(ws['FinalResults'], 'desktop final confirmation')
    archive = read(one((root / 'archive').rglob('*.json'), 'archived confirmation'))
    service = read(root / 'service-state/Data/selection-v1.json')
    remote = one(service.values(), 'service album')
    record = one(rows(root / 'runtime/Data/pixel-tart.db', 'SELECT Id, SourceOnlineSelectionProjectId FROM Projects'), 'desktop workflow')
    require(album['WorkflowProjectId'] == record['Id'] == workflow and album_id == record['SourceOnlineSelectionProjectId'] ==
            final['SelectionProjectId'] == archive['SelectionProjectId'] == remote['id'] == one(service.keys(), 'server key'), 'workflow/album linkage')
    require(remote['locked'] is True and final['IsLocked'] is True and final['Revision'] == remote['confirmedRevision'] == remote['revision'] and
            final['SelectionVersion'] == remote['version'] and datetime.fromisoformat(final['ConfirmedAtUtc']) ==
            datetime.fromisoformat(archive['ConfirmedAtUtc']) == datetime.fromisoformat(remote['confirmedAt']), 'lock/revision/confirmation time')
    browser = read(root / 'browser.json')
    require(browser['realPhone'] is False and browser['locked'] is True and browser['productUIConfirmation'] is True, 'browser provenance')
    ids = {label: browser[label + 'ImageId'] for label in 'AB'}
    require(len(set(ids.values())) == 2 and list(browser['selectedImageIds']) == [ids['B']], 'customer selected only B')
    previews = keyed(browser['images'], 'imageId', ids.values(), 'displayed browser previews')
    published = keyed(ws['Assets'], 'Id', ids.values(), 'published assets')
    locked = keyed(final['Items'], 'ImageId', ids.values(), 'desktop final items')
    archived = keyed(archive['Items'], 'ImageId', ids.values(), 'archived items')
    require(set(remote['assets']) == set(ids.values()), 'service assets')
    library_id = read(root / 'QA.ptlibrary/library.manifest.json')['library_id']
    assets = keyed(rows(root / 'QA.ptlibrary/database/asset-library-v16.db', 'SELECT AssetId,SourcePath,ContentHash,Rating FROM AssetItems'),
                  'SourcePath', [str(p) for p in originals.values()], 'library assets')
    targets, prepared_pixels, preview_pixels, fingerprints, frozen_versions = {}, {}, {}, {}, {}
    for label, path in originals.items():
        sent_target = sessions['before-publication'][label]
        final_id = ids[label]; selected = label == 'B'; asset = assets[str(path)]; uploaded = published[final_id]
        expected_sha = digest(path)
        require(asset['ContentHash'].lower() == expected_sha and asset['Rating'] == (2 if selected else 4), label + ': library source/rating')
        for snapshot in sessions.values():
            target = snapshot[label]
            require((target['id'], target['assetId'], target['libraryId'], target['sourceHash'].lower()) ==
                    (sent_target['id'], asset['AssetId'], library_id, expected_sha), label + ': source or target changed')
        item = remote['assets'][final_id]
        require(item['id'] == final_id and uploaded['ProjectId'] == locked[final_id]['SelectionProjectId'] == album_id and
                all(s is selected for s in (locked[final_id]['Selected'], archived[final_id]['Selected'], item['selected'])), label + ': selected identity')
        prep = Path(uploaded['LocalSourcePath']); side = Path(str(prep) + '.kitao-export.json')
        require(prep.is_relative_to(root / 'runtime/OnlineSelection/Prepared'), label + ': not a prepared image')
        receipt = read(side); version = same_keys(receipt['SelectionVersion'])
        staged = Path(receipt['OutputPath'])
        require(staged.name == prep.name and staged.parent.name == sent_target['id'] and prep.parent.name == sent_target['id'].replace('-', ''), label + ': staged/durable target')
        require(receipt['CompletionState'] == 'Completed' and digest(prep) == receipt['OutputHash'].lower(), label + ': prepared bytes')
        require(sent_target['selected'] is True and (receipt['SelectionWorkflowProjectId'], receipt['StudioTargetId'], receipt['EditVersionId']) ==
                (workflow, sent_target['id'], sent_target['activeEditVersionId']) and
                version['id'] == receipt['EditVersionId'] and version['sourceHash'].lower() == receipt['SourceHash'].lower() == expected_sha and
                version['libraryId'] == receipt['LibraryId'] == library_id and version['assetId'] == receipt['AssetId'] == asset['AssetId'], label + ': published edit identity')
        fingerprints[label] = sent_fingerprint(side); frozen_versions[label] = version
        proxy = Path(uploaded['ProxyJpegPath']); obj = root / 'service-state/Objects' / album_id.replace('-', '') / final_id.replace('-', '') / 'preview.jpg'
        require(proxy.is_relative_to(root / 'runtime/OnlineSelection') and digest(proxy) == item['uploadSha'].lower(), label + ': uploaded proxy')
        displayed = previews[final_id]; preview_pixels[label] = rgb(obj); prepared_pixels[label] = rgb(prep)
        require(digest(obj) == displayed['encodedSHA256'] and sha(preview_pixels[label].tobytes()) == displayed['decodedRGB'] and
                list(preview_pixels[label].size) == displayed['size'], label + ': server preview differs from displayed image')
        targets[label] = dict(targetId=sent_target['id'], assetId=asset['AssetId'], libraryId=library_id, sourceSHA256=expected_sha, rating=asset['Rating'],
                              publishedVersionId=version['id'], imageId=final_id, selected=selected, preparedDecodedRGB=sha(prepared_pixels[label].tobytes()),
                              browserDecodedRGB=displayed['decodedRGB'], browserEncodedSHA256=displayed['encodedSHA256'])
    target_b = sessions['before-publication']['B']; approved = frozen_versions['B']; approved_id = approved['id']
    require(approved['name'] == '客户送选亮版' and exposure(approved) == 1.25, 'published warm exposure')
    for label in 'AB':
        require(sessions['before-publication'][label].get('confirmedCustomerVersion') is None, 'fixture already confirmed')
    for name in workfiles[1:]:
        a, b = sessions[name]['A'], sessions[name]['B']; binding = b['confirmedCustomerVersion']
        require(docs[name]['confirmedCustomerAlbumId'] == album_id and docs[name]['confirmedCustomerTargetIds'] == [b['id']] and
                a.get('confirmedCustomerVersion') is None and (binding['workflowProjectId'], binding['studioTargetId'], binding['version']) ==
                (workflow, b['id'], approved), name + ': frozen binding differs from original publication')
    for name in workfiles:
        a, b = sessions[name]['A'], sessions[name]['B']
        main = one((v for v in b['editVersions'] if v['isMain']), name + ' main')
        require(main['mainExplicit'] is True and b['activeEditVersionId'] == main['id'], name + ': explicit active main')
        if name in workfiles[:2]:
            require(main['id'] == approved_id and exposure(main) == 1.25, name + ': expected approved main')
        else:
            require(main['id'] != approved_id and exposure(main) == -1.5 and main['name'] == '摄影师暗版', name + ': expected new dark main')
        if name in ('after-confirm', 'after-main-change'):
            require(a['selected'] is False and b['selected'] is True, name + ': synchronization checkboxes')
        elif name in ('manual-selection', 'after-reopen', 'project.ptstudio'):
            require(a['selected'] is True and b['selected'] is False, name + ': manual checks failed to diverge from frozen selection')
    dark_id = sessions['after-main-change']['B']['activeEditVersionId']
    require(all(sessions[n]['B']['activeEditVersionId'] == dark_id for n in workfiles[2:]), 'dark main changed on reopen')
    controls, outputs = {}, {}
    for phase, edit, is_customer in [('approved-control', approved_id, False), ('current-control', dark_id, False), ('first', approved_id, True), ('second', approved_id, True)]:
        controls[phase], outputs[phase] = output(root, phase, target_b, edit, is_customer)
    require(len({o['taskId'] for o in outputs.values()}) == 4, 'expected four independent desktop exports')
    bright, dark = controls['approved-control'], controls['current-control']
    delta = mae(bright, dark)
    require(delta > 10, 'bright and dark controls indistinguishable')
    proxy_deltas = {}
    for label, expected, other in [('A', source_pixels['A'], bright), ('B', bright, dark)]:
        observed = preview_pixels[label]
        expected_small = expected.resize(observed.size, Image.Resampling.LANCZOS)
        other_small = other.resize(observed.size, Image.Resampling.LANCZOS)
        d1, d2 = mae(observed, expected_small), mae(observed, other_small)
        require(d1 < .2 * d2 and mae(prepared_pixels[label], expected) < .2 * mae(prepared_pixels[label], other), label + ': wrong color/photo was published')
        proxy_deltas[label] = {'toExpected': round(d1, 6), 'toOther': round(d2, 6)}
    for phase in ('first', 'second'):
        pixels = controls[phase]
        require(pixels.tobytes() == bright.tobytes() and pixels.size == bright.size, phase + ': decoded pixels differ from approved control')
        require(outputs[phase]['adjustmentFingerprint'] == fingerprints['B'], phase + ': output recipe differs from received frozen snapshot')
        outputs[phase].update(maeToApproved=0, maeToCurrent=round(mae(pixels, dark), 6))
    ui, guards = {}, {}
    for phase in ('first', 'reopen'):
        status = read(root / f'{phase}-ui.json'); detail = status['detail']
        require(status['badgeOnA'] is False and status['badgeOnB'] is (not baseline), phase + ': displayed confirmation badges')
        if baseline:
            require(detail == '', phase + ': expected baseline without frozen edit display')
        else:
            require(str(originals['B']) in detail and str(originals['A']) not in detail and approved['name'] in detail and
                    '+1.25 EV' in detail and '摄影师暗版' not in detail, phase + ': displayed receipt is not approved B')
        ui[phase] = {'badgeOnA': False, 'badgeOnB': status['badgeOnB'], 'matchesFrozenSourceNameAndExposure': not baseline}
        guards[phase] = guard(root, phase, workflow)
    require(all(guards['first'][k] == guards['reopen'][k] for k in ('version', 'exeSha256', 'dllSha256', 'coreSha256')), 'build changed between launches')
    return dict(mode='baseline' if baseline else 'candidate', workflowProjectId=workflow, albumId=album_id,
                selectionVersion=remote['version'], revision=remote['confirmedRevision'], confirmedAtUtc=final['ConfirmedAtUtc'],
                browser=browser['browser'], realPhone=False, targets=targets, browserMeanAbsoluteErrors=proxy_deltas,
                sourceMeanAbsoluteDifference=round(mae(*source_pixels.values()), 6), approvedVersionId=approved_id,
                approvedExposureEV=1.25, confirmedRecipeSHA256=fingerprints['B'], currentMainVersionId=dark_id,
                currentMainExposureEV=-1.5, controlMeanAbsoluteDifference=round(delta, 6), manualChecksAfterChange=['A'],
                confirmedPhotos=['B'], ui=ui, outputs=outputs, guards=guards)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('run', type=Path)
    parser.add_argument('output', type=Path, help='sanitized JSON result')
    parser.add_argument('--baseline', action='store_true', help='expect the old build to lack the confirmed-edit UI')
    args = parser.parse_args()
    result = verify(args.run.resolve(strict=True), args.baseline)
    args.output.write_text(json.dumps(result, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
    print('Verified both ordinary exports against the approved and current controls.')
