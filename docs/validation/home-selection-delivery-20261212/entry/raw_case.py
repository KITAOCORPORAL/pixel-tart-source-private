"""Validate an actual completed RAW delivery case and bind the desktop entry to its files."""
import argparse
import hashlib
import json
from pathlib import Path


PRODUCT = ('KitaoPhotoSelector.exe', 'KitaoPhotoSelector.dll', 'RAWSelectionAssistant.Core.dll')
SERVICE = ('PixelTart.SelectionApi.Server.exe', 'PixelTart.SelectionApi.Server.dll')
PRODUCT_DEPENDENCIES = ('raw_r.dll', 'KitaoSonyYcc0222.dll')
SERVICE_CONTENT = ('PixelTart.SelectionApi.Server.runtimeconfig.json', 'PixelTart.SelectionApi.Server.deps.json',
                   'wwwroot/selection.html',
                   'wwwroot/selection-client.js', 'wwwroot/selection-client.css')
OUTPUT_IMAGES = ('.tif', '.tiff', '.jpg', '.jpeg', '.png')


def read(path):
    return json.loads(path.read_bytes())


def sha(path):
    with path.open('rb') as image:
        return hashlib.file_digest(image, 'sha256').hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def validate(case, result, *, manual_mixed_raw=False):
    work = read(case / 'project.ptstudio.json')
    project = work['workflowProjectId']
    require(project == result['workflowProjectId'] and work['confirmedCustomerAlbumId'] == result['albumId'],
            'Work file and successful delivery receipt belong to different projects or albums')
    targets = work['targets']
    require(len(targets) == 2, 'Expected two original RAW targets')
    rows = []
    for t in targets:
        source = Path(t['path'])
        role = source.parent.name
        require(role in ('A', 'B'), 'Unexpected RAW source role')
        path = source.resolve(strict=True)
        source_dir = (case / 'sources' / role).resolve(strict=True)
        require(source_dir.is_relative_to(case) and path.parent == source_dir
                and (manual_mixed_raw or path.name.casefold() == 'frame.arw'), 'Unexpected RAW source path')
        photo = result['photos'][role]
        digest = sha(path)
        require(digest == t['sourceHash'].lower() == photo['sourceSHA256'] and t['id'] == photo['targetId'],
                'Different RAW bytes or target identity')
        rows.append(dict(role=role, path=str(path), sha256=digest, targetId=t['id'], manualSelected=t['selected']))
    require({r['role'] for r in rows} == {'A', 'B'}, 'Missing original A or B')
    a, b = (next(t for t in targets if Path(t['path']).parent.name == k) for k in ('A', 'B'))
    frozen = b['confirmedCustomerVersion']; main, = [v for v in b['editVersions'] if v['isMain']]
    require(not a.get('confirmedCustomerVersion') and work['confirmedCustomerTargetIds'] == [b['id']] and
            b['id'] == work['activeTargetId'] == frozen['studioTargetId'] and project == frozen['workflowProjectId'] and
            main['id'] == b['activeEditVersionId'] == result['currentMainVersionId'] and
            frozen['version']['id'] == result['approvedVersionId'] and main['id'] != frozen['version']['id'],
            'Saved active B, customer confirmation or current main changed')
    proofs = result['outputs']
    if manual_mixed_raw:
        require(a['selected'] and not b['selected'], 'Expected only manual A after reopening')
        a_main, = [v for v in a['editVersions'] if v['isMain']]
        expected = {'second': (b, frozen['version']), 'reopen-main': (b, main), 'a-control': (a, a_main)}
        for name, (target, version) in expected.items():
            check_output(case, proofs, name, target['sourceHash'].lower())
            require(proofs[name]['targetId'] == target['id'] and proofs[name]['versionId'] == version['id'],
                    'Wrong photo or version in export: ' + name)
        require(proofs['second']['pixels'] != proofs['reopen-main']['pixels'],
                'Expected different decoded pixels for customer bright and photographer dark exports')
    else:
        for name in ('first', 'second', 'approved-control', 'current-main', 'reopen-main'):
            check_output(case, proofs, name, result['photos']['B']['sourceSHA256'])
        require(proofs['first']['pixels'] == proofs['second']['pixels'] == proofs['approved-control']['pixels'] and
                proofs['current-main']['pixels'] == proofs['reopen-main']['pixels'] != proofs['first']['pixels'],
                'Missing independent decoded-pixel controls')
    return dict(workflowProjectId=project, albumId=result['albumId'], rows=rows, workFile=str(case / 'project.ptstudio.json'),
                activeTargetId=b['id'], confirmedVersion=frozen['version']['id'], confirmedVersionName=frozen['version']['name'],
                currentMainVersion=main['id'], currentMainVersionName=main['name'])


def check_output(case, proofs, name, source_hash):
    folder = (case / name).resolve(strict=True)
    require(folder.is_relative_to(case), 'Export folder escaped the isolated case: ' + name)
    image, = [p for p in folder.iterdir() if p.is_file() and p.suffix.lower() in OUTPUT_IMAGES]
    require(proofs[name]['outputSHA256'] == sha(image) and proofs[name]['sourceSHA256'] == source_hash,
            'An exported photograph differs from its verified receipt: ' + name)


def create_profile(root, case, receipt, version, product_dir, service_dir, *, manual_mixed_raw=False):
    product = (root / product_dir).resolve(strict=True)
    service = (root / service_dir).resolve(strict=True)
    for directory in (product, service):
        require(directory.is_dir() and directory != root and directory.is_relative_to(root),
                'The release directories must be inside the isolated run root')
    require(case != root and case.is_relative_to(root), 'Choose the successful case under the isolated run root')
    result = read(receipt)
    identity = validate(case, result, manual_mixed_raw=manual_mixed_raw)
    config = read(case / 'private/service-profile.json')
    instance = (case / 'service-state/service-instance.id').read_text(encoding='utf-8-sig').strip()
    require(config['instanceId'] == instance and (case / 'private/service-owner.dpapi').stat().st_size > 0,
            'Existing private service state is incomplete')
    require(read(case / 'reopen-launch.json')['version'] == version, 'Installed EXE differs from verified project run')
    profile = dict(case=case.relative_to(root).as_posix(), projectId=identity['workflowProjectId'], instanceId=instance,
                productDir=product.relative_to(root).as_posix(), serviceDir=service.relative_to(root).as_posix(),
                productVersion=version, productSha256={n: sha(product / n) for n in PRODUCT},
                serviceSha256={n: sha(service / n) for n in SERVICE},
                deliveryProofSha256=sha(receipt), rawIdentity=identity)
    if manual_mixed_raw:
        mapped = read(case / 'mapped.json')
        require(mapped['version'] == version and mapped['pid'] == read(case / 'grade-launch.json')['Id']
                and all(mapped['images'][n] == sha(product / n) for n in (*PRODUCT, 'raw_r.dll')),
                'Delivery was measured with different mapped product binaries')
        service_runtime = read(service / SERVICE_CONTENT[0])['runtimeOptions']
        if 'includedFrameworks' in service_runtime:
            for library in ('hostfxr.dll', 'coreclr.dll'):
                require((service / library).is_file(), 'Incomplete self-contained service: ' + library)
        profile.update(manualMixedRaw=True,
                       productDependencySha256={n: sha(product / n) for n in PRODUCT_DEPENDENCIES},
                       serviceContentSha256={n: sha(service / n) for n in SERVICE_CONTENT})
    return profile


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('root', 'case', 'receipt', 'version'):
        parser.add_argument(name)
    parser.add_argument('--product-dir', default='ordinary-published')
    parser.add_argument('--service-dir', default='selection-service')
    parser.add_argument('--manual-mixed-raw', action='store_true')
    args = parser.parse_args()
    profile = create_profile(*(Path(v).resolve(strict=True) for v in [args.root, args.case, args.receipt]),
                             args.version, args.product_dir, args.service_dir, manual_mixed_raw=args.manual_mixed_raw)
    print(json.dumps(profile, ensure_ascii=True))
