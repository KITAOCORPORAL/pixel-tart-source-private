"""Verify native 16-bit delivery files from one ordinary Windows RAW project."""

import argparse
import importlib.util
import json
from datetime import datetime
from pathlib import Path


MANUAL_SNAPSHOTS = ('manual-before', 'reopen-state', 'manual-final')
PHASES = ('fresh', 'grade', 'reopen')


def load(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def verify(case, validation_root):
    pix = load('company_output_pixels', validation_root / 'company-sony-raw-delivery-20261209/delivery/pixels.py')
    checks = load('company_receipt_checks', validation_root / 'company-confirmed-edit-20261208/replay/verify.py')
    require, one, digest = pix.require, pix.one, pix.digest
    read, same_keys, exposure = checks.read, checks.same_keys, checks.exposure

    def snapshot(name):
        return read(case / (name + '.json'))

    def active(target):
        return one((v for v in target['editVersions'] if v['id'] == target['activeEditVersionId']), 'active edit')

    base = snapshot('before-send')
    workflow = base['workflowProjectId']
    require(len(base['targets']) == 2 and len({target['id'] for target in base['targets']}) == 2 and
            all(not target.get('confirmedCustomerVersion') for target in base['targets']),
            'Expected exactly two fresh, unconfirmed RAW targets')
    sources = {}
    for target in base['targets']:
        path = Path(target['path']).resolve(strict=True)
        label = path.parent.name.upper()
        allowed = {'.arw', '.cr3'} if label == 'A' else {'.arw'}
        require(label in ('A', 'B') and label not in sources and path.stem.casefold() == 'frame' and
                path.suffix.casefold() in allowed and path.parent == (case / 'sources' / label).resolve(),
                'Unexpected source in this two-RAW project')
        sha = digest(path)
        require(sha == target['sourceHash'].lower() and target['selected'] is True, 'Wrong source or send selection')
        sources[label] = (path, sha, target)
    require(set(sources) == {'A', 'B'} and len({row[1] for row in sources.values()}) == 2,
            'Expected distinct original RAWs A and B')
    a, b = (sources[label][2] for label in ('A', 'B'))
    approved = active(b)
    require(base['activeTargetId'] == b['id'] and abs(exposure(approved) - 1.25) < 1e-8,
            'B must be active in its sent bright edit')

    client = snapshot('browser')
    album = client['albumId']
    ids = {label: client[label + 'ImageId'] for label in ('A', 'B')}
    require(client['transport'] == 'public-http' and client['browser'] is None and
            client['productUIConfirmation'] is False and client['realPhone'] is False and client['locked'] is True and
            len(set(ids.values())) == 2 and client['selectedImageIds'] == [ids['B']], 'Public customer did not lock B alone')
    confirm = client['confirmation']
    revision, version = confirm['revision'], confirm['selectionVersion']
    require(confirm['projectId'] == album and confirm['isLocked'] is True and revision > 0 and version > 0,
            'Customer confirmation identity mismatch')

    def selected_rows(rows, id_key, selected_key):
        known = {row[id_key]: row[selected_key] for row in rows}
        require(len(rows) == 2 and known == {ids['A']: False, ids['B']: True} and
                known[ids['A']] is False and known[ids['B']] is True, 'Lock must contain A unchecked and B checked')

    selected_rows(confirm['items'], 'imageId', 'selected')
    require(all(row['selectionProjectId'] == album for row in confirm['items']), 'Wrong customer album item')
    locked_at = datetime.fromisoformat(confirm['confirmedAtUtc'])
    require(locked_at.tzinfo is not None, 'Customer confirmation time has no timezone')
    workspace = read(case / 'runtime/OnlineSelection/workspace.json')
    project = one(workspace['Projects'], 'published album')
    local = one(workspace['FinalResults'], 'synced lock')
    archived = read(one((case / 'archive').rglob('*.json'), 'selection archive'))
    server = read(case / 'service-state/Data/selection-v1.json')
    # The archive has album id, confirmation time and per-image choices only.
    # Lock, selection version and revision are persisted by the service and workspace.
    remote = one(server.values(), 'isolated service album')
    require(project['Id'] == album and project['WorkflowProjectId'] == workflow and
            one(server.keys(), 'isolated service key') == remote['id'] == album and
            local['SelectionProjectId'] == archived['SelectionProjectId'] == album and
            local['IsLocked'] is True and remote['locked'] is True and
            local['Revision'] == remote['confirmedRevision'] == remote['revision'] == revision and
            local['SelectionVersion'] == remote['version'] == version and
            locked_at == datetime.fromisoformat(local['ConfirmedAtUtc']) == datetime.fromisoformat(archived['ConfirmedAtUtc']) ==
            datetime.fromisoformat(remote['confirmedAt']),
            'Synced or archived customer confirmation belongs to another album, version or revision')
    for record in (local, archived):
        selected_rows(record['Items'], 'ImageId', 'Selected')
    require(all(row['MatchStatus'] == ('Matched' if row['Selected'] else 'NotSelected')
                for row in archived['Items']), 'RAW archive contains unresolved or incorrect match status')

    photos, published, fingerprints = {}, {}, {}
    assets = checks.keyed(workspace['Assets'], 'Id', ids.values(), 'published assets')
    previews = checks.keyed(client['images'], 'imageId', ids.values(), 'customer JPEG previews')
    require(set(remote['assets']) == set(ids.values()), 'Service assets do not match the two published photos')
    for label, (path, sha, target) in sources.items():
        image_id = ids[label]
        preview = previews[image_id]
        asset = assets[image_id]
        prepared = Path(asset['LocalSourcePath']).resolve(strict=True)
        sidecar = Path(str(prepared) + '.kitao-export.json')
        receipt = read(sidecar)
        sent = same_keys(receipt['SelectionVersion'])
        proxy = case / 'service-state/Objects' / album.replace('-', '') / image_id.replace('-', '') / 'preview.jpg'
        require(asset['ProjectId'] == album and prepared.is_relative_to(case / 'runtime/OnlineSelection/Prepared') and
                receipt['CompletionState'] == 'Completed' and receipt['StudioTargetId'] == target['id'] and
                receipt['SelectionWorkflowProjectId'] == workflow and receipt['SourceHash'].lower() == sha and
                receipt['EditVersionId'] == target['activeEditVersionId'] == sent['id'] and
                receipt['AssetId'] == target['assetId'] and receipt['LibraryId'] == target['libraryId'] and
                digest(prepared) == receipt['OutputHash'].lower(), 'Published source/version/file mismatch ' + label)
        require(client['rawSources'][label]['sha256'] == sha and preview['label'] == label and
                remote['assets'][image_id]['id'] == image_id and
                remote['assets'][image_id]['selected'] is (label == 'B') and
                digest(proxy) == preview['encodedSHA256'], 'Customer JPEG does not match stored media ' + label)
        with pix.Image.open(proxy) as proxy_image:
            require(proxy_image.format == 'JPEG' and list(proxy_image.size) == preview['size'] and
                    checks.sha(proxy_image.convert('RGB').tobytes()) == preview['decodedRGB'],
                    'HTTP-decoded JPEG pixels differ from stored media ' + label)
        published[label] = sent
        fingerprints[label] = checks.sent_fingerprint(sidecar)
        photos[label] = dict(sourceSHA256=sha, targetId=target['id'], assetId=target['assetId'],
                             libraryId=target['libraryId'], sourceFormat=path.suffix.lstrip('.').upper(),
                             onlineImageId=image_id, publishedVersionId=sent['id'], selected=label == 'B',
                             prepared=pix.native(prepared), customerPreview={key: preview[key] for key in (
                                 'label', 'imageId', 'size', 'encodedSHA256', 'decodedRGB', 'httpSrgb',
                                 'sceneCorrelationA', 'sceneCorrelationB', 'maeToA', 'maeToB')})

    def targets(doc):
        require(doc['workflowProjectId'] == workflow, 'Snapshot belongs to another project')
        indexed = checks.keyed(doc['targets'], 'id', (a['id'], b['id']), 'snapshot targets')
        for path, sha, target in sources.values():
            row = indexed[target['id']]
            require(Path(row['path']).resolve() == path and row['sourceHash'].lower() == sha, 'Snapshot source changed')
        return indexed[a['id']], indexed[b['id']]

    after = snapshot('after-main-change')
    main = active(targets(after)[1])
    require(main['mainExplicit'] and main['isMain'] and main['id'] != approved['id'] and
            main.get('originVersionId') == approved['id'] and
            abs(exposure(main) + 1.5) < 1e-8, 'B must have an independent dark main version')
    for phase in ('after-confirm', 'after-main-change', 'reopen-b-only', *MANUAL_SNAPSHOTS, 'project.ptstudio'):
        doc = snapshot(phase)
        target_a, target_b = targets(doc)
        frozen = target_b['confirmedCustomerVersion']
        expected = approved if phase == 'after-confirm' else main
        require(doc['confirmedCustomerAlbumId'] == album and doc['confirmedCustomerTargetIds'] == [b['id']] and
                not target_a.get('confirmedCustomerVersion') and frozen['workflowProjectId'] == workflow and
                frozen['studioTargetId'] == b['id'] and frozen['version'] == published['B'],
                phase + ' frozen B does not match the published bright edit')
        require(doc['activeTargetId'] == b['id'] and active(target_b)['id'] == expected['id'], phase + ' active B changed')
        if phase != 'after-confirm':
            designated = one((v for v in target_b['editVersions'] if v['isMain']), phase + ' main version')
            require(designated['id'] == main['id'] and designated['mainExplicit'] and
                    abs(exposure(designated) + 1.5) < 1e-8, phase + ' dark main changed')
        if phase in ('after-main-change', 'reopen-b-only'):
            require(target_a['selected'] is False and target_b['selected'] is True,
                    phase + ' expected B only')
        if phase == 'after-confirm':
            require(target_a['selected'] is True and target_b['selected'] is True,
                    'Customer sync changed photographer manual checks')
        if phase in (*MANUAL_SNAPSHOTS, 'project.ptstudio'):
            require(target_a['selected'] is True and target_b['selected'] is False, phase + ' manual selection is not A alone')

    row = one(checks.rows(case / 'runtime/Data/pixel-tart.db',
                          'SELECT Id, SourceOnlineSelectionProjectId FROM Projects'), 'saved workflow')
    require(row['Id'] == workflow and row['SourceOnlineSelectionProjectId'] == album,
            'Reopened application project database points to a different album')
    raw_outputs = list((case / 'raw-delivery').rglob('*.ARW'))
    require(len(raw_outputs) == 1 and digest(raw_outputs[0]) == sources['B'][1],
            'Copied original is not the unique confirmed B')
    for pass_name in ('first', 'reopen'):
        raw_receipt = snapshot('raw-copy-' + pass_name)
        require(raw_receipt['count'] == 1 and raw_receipt['selected'] == 'B' and
                raw_receipt['sha256'].lower() == sources['B'][1] and raw_receipt['sourceUnchanged'],
                'RAW copy or restart verification is incomplete')
    for phase in ('first-after', 'reopen-after'):
        ui = snapshot(phase)
        cards = checks.keyed(ui['cards'], 'targetId', (a['id'], b['id']), phase + ' photo strip')
        require(cards[a['id']]['confirmed'] is False and cards[b['id']]['confirmed'] is True and
                str(sources['B'][0]).casefold() in ui['detail'].casefold() and
                str(sources['A'][0]).casefold() not in ui['detail'].casefold() and
                approved['name'] in ui['detail'] and '+1.25 EV' in ui['detail'] and
                main['name'] not in ui['detail'],
                phase + ' visible confirmation does not identify bright B')

    exports = {
        'approved-control': ('B', approved['id']), 'current-main': ('B', main['id']),
        'first': ('B', approved['id']), 'second': ('B', approved['id']),
        'a-control': ('A', active(a)['id']), 'reopen-main': ('B', main['id']),
    }
    proofs, paths = {}, {}
    for phase, (label, edit_id) in exports.items():
        _, sha, target = sources[label]
        folder = case / phase
        image = one((p for p in folder.iterdir() if p.is_file() and p.suffix.lower() in {'.tif', '.tiff'}), phase + ' TIFF')
        sidecar = Path(str(image) + '.kitao-export.json')
        require(set(p for p in folder.iterdir() if p.is_file()) == {image, sidecar}, phase + ' has extra output files')
        receipt = read(sidecar)
        task = read(one(folder.rglob('task.json'), phase + ' tool task'))
        output_sha = digest(image)
        require(task == receipt == snapshot(phase + '-receipt') and receipt['ManagedTaskId'] and
                receipt['ExportId'] == receipt['ManagedTaskId'] and
                receipt['CompletionState'] == 'Completed' and Path(receipt['OutputPath']).resolve() == image.resolve() and
                receipt['SourceHash'].lower() == sha and receipt['OutputHash'].lower() == output_sha and
                receipt['EditVersionId'] == edit_id and receipt['AssetId'] == target['assetId'] and
                receipt['LibraryId'] == target['libraryId'], phase + ' completed task, source, version or byte identity mismatch')
        pixels = pix.native(image)
        recipe = receipt['RecipeSnapshot']
        require(pixels['format'] == 'TIFF' and pixels['bitDepth'] == recipe['BitDepth'] == 16 and
                pixels['orientation'] == 1 and pixels['size'] == [recipe['Width'], recipe['Height']] and
                pixels['iccSHA256'] != 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855',
                phase + ' expected full-width, oriented and color-tagged RGB16 output')
        if phase in ('first', 'second'):
            require(receipt['StudioTargetId'] == b['id'] and recipe['AdjustmentFingerprint'].lower() == fingerprints['B'],
                    phase + ' immutable customer adjustment fingerprint mismatch')
        proofs[phase] = dict(pixels=pixels, taskId=receipt['ManagedTaskId'], outputSHA256=output_sha,
                             assetId=target['assetId'], targetId=target['id'], sourceSHA256=sha, versionId=edit_id)
        paths[phase] = image
    require(len({proof['taskId'] for proof in proofs.values()}) == len(exports), 'Outputs do not come from six independent tasks')
    planes = {key: proof['pixels'] for key, proof in proofs.items()}
    require(planes['first'] == planes['second'] == planes['approved-control'] == photos['B']['prepared'] and
            planes['current-main'] == planes['reopen-main'] != planes['first'] and
            planes['a-control'] == photos['A']['prepared'] != planes['first'],
            'Full native RGB16 pixels do not match the independent frozen, main and manual controls')
    require(planes['first']['size'] == planes['current-main']['size'] and
            planes['first']['iccSHA256'] == planes['current-main']['iccSHA256'],
            'Bright and dark B exports do not use the same frame and ICC')

    bright, dark = (pix.display(paths[phase], 1600) for phase in ('first', 'reopen-main'))
    mean_bright = pix.ImageStat.Stat(bright.convert('L')).mean[0]
    mean_dark = pix.ImageStat.Stat(dark.convert('L')).mean[0]
    delta = pix.difference(bright, dark)
    require(mean_bright > mean_dark and delta > 5, 'Dark main is not measurably darker than the customer edit')

    guards = {}
    for phase in PHASES:
        start, end = snapshot(phase + '-launch'), snapshot(phase + '-exit')
        require(start['Id'] == end['Id'] and start['resume'] is (phase != 'fresh') and end['ExitCode'] == 0 and
                end['stop'] is False and end['samples'] > 0 and
                0 < max(end['peakPrivateBytes'], end['osPeakWorkingSetBytes']) <= 2 * 1024**3,
                phase + ' ordinary guarded process failed')
        require(not (case / (phase + '-STOP.json')).exists(), phase + ' has a guard stop checkpoint')
        with (case / (phase + '-samples.jsonl')).open(encoding='utf-8-sig') as sample_file:
            samples = [json.loads(line) for line in sample_file]
        require(len(samples) == end['samples'] and samples and
                all(0 <= first['elapsedMs'] <= second['elapsedMs']
                    for first, second in zip(samples, samples[1:])), phase + ' missing or unordered guard samples')
        for sample_key, peak_key in (('privateBytes', 'peakPrivateBytes'),
                                     ('osPeakWorkingSetBytes', 'osPeakWorkingSetBytes')):
            require(0 < max(sample[sample_key] for sample in samples) == end[peak_key] <= 2 * 1024**3,
                    phase + ' sampled memory peak does not match its exit receipt')
        guards[phase] = dict(pid=end['Id'], productVersion=start['version'], normalExit=True,
                             peakPrivateBytes=end['peakPrivateBytes'], osPeakWorkingSetBytes=end['osPeakWorkingSetBytes'],
                             samples=end['samples'])
    require(len({g['pid'] for g in guards.values()}) == 3 and len({g['productVersion'] for g in guards.values()}) == 1,
            'Expected three distinct ordinary processes of one Release')
    return dict(workflowProjectId=workflow, albumId=album, confirmedRevision=revision, selectionVersion=version,
                customerTransport='public-http', customerBrowserDisplayed=False, manualSelectionControlsVerified=True,
                realPhone=False, approvedVersionId=approved['id'], approvedEV=exposure(approved),
                currentMainVersionId=main['id'], mainEV=exposure(main), brightDarkDisplayDifference=delta,
                brightness=dict(sampleSize=list(bright.size), metric='mean grayscale of oriented 8-bit sRGB display',
                                brightMean=mean_bright, darkMean=mean_dark, delta=mean_bright - mean_dark),
                photos=photos, outputs=proofs, guards=guards)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('case', type=Path)
    parser.add_argument('output', type=Path, nargs='?')
    parser.add_argument('--validation-root', type=Path, default=Path(__file__).resolve().parents[4] / 'validation')
    args = parser.parse_args()
    root = args.case.resolve(strict=True)
    delivery = verify(root, args.validation_root.resolve(strict=True))
    output = args.output or root / 'DELIVERY.json'
    output.write_text(json.dumps(delivery, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print('Verified locked bright B, dark main B, and manual A using full native RGB16 pixels.')
