"""Bind existing independent delivery/capture checks to one exact ordinary package; read-only."""
import argparse
import hashlib
import json
from pathlib import Path


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def require(ok, message):
    if not ok:
        raise ValueError(message)


def verify(case, product, service, manifest):
    package = read(manifest)
    source = package['sourceCommit']
    version = '2.3.0+' + source
    images = package['binarySha256']
    require(all(sha(product / name) == digest for name, digest in images.items()), 'Product package changed')
    require(sha(service / 'PixelTart.SelectionApi.Server.exe') == package['serviceSha256'], 'Service package changed')
    delivery = read(case / 'DELIVERY.json')
    middle = read(case / 'middle-VERIFIED.json')
    mapped = read(case / 'mapped.json')
    require(middle['status'] == 'PASS' and middle['checks'] and all(middle['checks'].values()), 'Middle workflow incomplete')
    fresh = read(case / 'rc5-fresh-ready.json')
    workflow = delivery['workflowProjectId']
    require(workflow == fresh['workflowProjectId'], 'Delivery belongs to another fresh project')
    planning_files = list((case / 'runtime/Data/ProjectPlanning').glob('*.planning.json'))
    require(len(planning_files) == 1 and read(planning_files[0])['ProjectId'] == workflow, 'Planning project identity differs')
    require(mapped['version'] == version and all(mapped['images'][name] == images[name]
            for name in ('KitaoPhotoSelector.exe', 'KitaoPhotoSelector.dll', 'RAWSelectionAssistant.Core.dll')),
            'Actual mapped grade process differs from the formal package')
    launches = {name: read(case / (name + '-launch.json')) for name in ('fresh', 'grade', 'reopen')}
    launches['middle'] = read(case / 'middle-launch.private.json')
    require(all(row['version'] == version for row in launches.values()), 'Ordinary process source version differs')
    require(launches['middle']['sha256'].lower() == images['KitaoPhotoSelector.exe'], 'Middle executable differs')
    ended = read(case / 'middle-exit.private.json')
    require(ended['exited'] and ended['exitCode'] == 0, 'Middle process did not close normally')
    memory = read(case / 'middle-memory-result.json')
    require(memory['samples'] > 0 and not memory['warning'] and not memory['forcedKill'] and
            0 < memory['peakPrivateBytes'] <= 2 * 1024**3, 'Middle resource guard failed')
    require(len({row['Id'] for row in launches.values()}) == 4, 'Expected four independent ordinary processes')
    require(not (case / 'client-error.txt').exists() and delivery['customerTransport'] == 'public-http' and
            not delivery['customerBrowserDisplayed'] and not delivery['realPhone'], 'Customer transport evidence differs')
    archives = list((case / 'archive').glob('*.json'))
    require(len(archives) == 1, 'Expected one original sync archive')
    archive = read(archives[0])
    require(all(row['MatchStatus'] == ('Matched' if row['Selected'] else 'NotSelected') for row in archive['Items']),
            'Original archive still contains unresolved RAW status')
    return dict(status='PASS', sourceCommit=source, version=version, binarySha256=images,
                serviceSha256=package['serviceSha256'], workflowProjectId=workflow,
                albumId=delivery['albumId'], captureChecks=middle['checks'],
                originalArchiveStates=[dict(selected=row['Selected'], matchStatus=row['MatchStatus']) for row in archive['Items']],
                ordinaryProcessGuards=delivery['guards'], middleMemory=memory,
                sourceHashes={role: delivery['photos'][role]['sourceSHA256'] for role in ('A', 'B')},
                customerTransport='public-http', browserOpened=False, realPhone=False,
                independentNativeRgb16Outputs=len(delivery['outputs']),
                currentMainAndCustomerAndManualIndependent=delivery['manualSelectionControlsVerified'])


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('case', type=Path)
    parser.add_argument('product', type=Path)
    parser.add_argument('service', type=Path)
    parser.add_argument('manifest', type=Path)
    args = parser.parse_args()
    result = verify(args.case.resolve(), args.product.resolve(), args.service.resolve(), args.manifest.resolve())
    (args.case / 'FORMAL.json').write_text(json.dumps(result, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print('Formal package source, four ordinary processes and complete workflow identity: PASS')
