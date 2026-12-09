"""Validate an actual completed RAW delivery case and bind the desktop entry to its files."""
import argparse
import hashlib
import json
from pathlib import Path


PRODUCT = ('KitaoPhotoSelector.exe', 'KitaoPhotoSelector.dll', 'RAWSelectionAssistant.Core.dll')
SERVICE = ('PixelTart.SelectionApi.Server.exe', 'PixelTart.SelectionApi.Server.dll')


def read(path):
    return json.loads(path.read_bytes())


def sha(path):
    with path.open('rb') as image:
        return hashlib.file_digest(image, 'sha256').hexdigest()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def validate(case, result):
    work = read(case / 'project.ptstudio.json')
    project = work['workflowProjectId']
    require(project == result['workflowProjectId'] and work['confirmedCustomerAlbumId'] == result['albumId'],
            'Work file and successful delivery receipt belong to different projects or albums')
    targets = work['targets']
    require(len(targets) == 2, 'Expected two original RAW targets')
    rows = []
    for t in targets:
        path = Path(t['path']).resolve(strict=True)
        role = path.parent.name
        require(role in ('A', 'B') and path == (case / 'sources' / role / 'FRAME.ARW').resolve(strict=True),
                'Unexpected RAW source path')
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
    for item in ('first', 'second', 'approved-control', 'current-main', 'reopen-main'):
        jpg, = [p for p in (case / item).iterdir() if p.is_file() and p.suffix.lower() in ('.tif', '.tiff', '.jpg', '.jpeg', '.png')]
        require(proofs[item]['outputSHA256'] == sha(jpg) and proofs[item]['sourceSHA256'] == result['photos']['B']['sourceSHA256'],
                'An exported photograph differs from its verified receipt: ' + item)
    require(proofs['first']['pixels'] == proofs['second']['pixels'] == proofs['approved-control']['pixels'] and
            proofs['current-main']['pixels'] == proofs['reopen-main']['pixels'] != proofs['first']['pixels'],
            'Missing independent decoded-pixel controls')
    return dict(workflowProjectId=project, albumId=result['albumId'], rows=rows, workFile=str(case / 'project.ptstudio.json'),
                activeTargetId=b['id'], confirmedVersion=frozen['version']['id'], confirmedVersionName=frozen['version']['name'],
                currentMainVersion=main['id'], currentMainVersionName=main['name'])


def create_profile(root, case, receipt, version, product_dir, service_dir):
    product = (root / product_dir).resolve(strict=True)
    service = (root / service_dir).resolve(strict=True)
    for directory in (product, service):
        require(directory.is_dir() and directory != root and directory.is_relative_to(root),
                'The release directories must be inside the isolated run root')
    require(case != root and case.is_relative_to(root), 'Choose the successful case under the isolated run root')
    result = read(receipt)
    identity = validate(case, result)
    config = read(case / 'private/service-profile.json')
    instance = (case / 'service-state/service-instance.id').read_text(encoding='utf-8-sig').strip()
    require(config['instanceId'] == instance and (case / 'private/service-owner.dpapi').stat().st_size > 0,
            'Existing private service state is incomplete')
    require(read(case / 'reopen-launch.json')['version'] == version, 'Installed EXE differs from verified project run')
    return dict(case=case.relative_to(root).as_posix(), projectId=identity['workflowProjectId'], instanceId=instance,
                productDir=product.relative_to(root).as_posix(), serviceDir=service.relative_to(root).as_posix(),
                productVersion=version, productSha256={n: sha(product / n) for n in PRODUCT},
                serviceSha256={n: sha(service / n) for n in SERVICE},
                deliveryProofSha256=sha(receipt), rawIdentity=identity)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('root', 'case', 'receipt', 'version'):
        parser.add_argument(name)
    parser.add_argument('--product-dir', default='ordinary-published')
    parser.add_argument('--service-dir', default='selection-service')
    args = parser.parse_args()
    profile = create_profile(*(Path(v).resolve(strict=True) for v in [args.root, args.case, args.receipt]),
                             args.version, args.product_dir, args.service_dir)
    print(json.dumps(profile, ensure_ascii=True))
