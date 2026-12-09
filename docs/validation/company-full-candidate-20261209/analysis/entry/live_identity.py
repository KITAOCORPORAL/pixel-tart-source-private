"""Read only the verified ordinary candidate process, its mapped images and opened project."""
import hashlib
import json
from pathlib import Path
import sys
import psutil


def inspect(app_id, created, exe, entry):
    process = psutil.Process(app_id)
    if abs(process.create_time() - created) >= .02 or Path(process.exe()) != exe:
        raise ValueError('Program identity changed')
    profile = json.loads((entry / 'profile.json').read_bytes())
    expected = profile['productSha256']
    images = {name: set() for name in expected}
    for mapping in process.memory_maps(grouped=False):
        path = Path(mapping.path)
        if path.name in images:
            images[path.name].add(path)
    mapped = []
    for name, paths in images.items():
        if paths != {exe.parent / name}:
            raise ValueError(f'Unexpected set of mapped paths for {name}: {paths}')
        path, = paths
        with path.open('rb') as binary:
            digest = hashlib.file_digest(binary, 'sha256').hexdigest()
        if digest != expected[name]:
            raise ValueError(f'Mapped image differs from the frozen build: {name}')
        mapped.append(dict(path=str(path), sha256=digest))
    project = profile['projectId']
    work = (entry.parent / profile['case'] / 'project.ptstudio.json').resolve(strict=True)
    if process.cmdline()[1:] != ['--workflow-project=' + project, '--studio-resume=' + str(work)]:
        raise ValueError('Active process arguments differ from the expected project and work file')
    document = json.loads(work.read_bytes())
    a, b = document['targets']
    frozen = b['confirmedCustomerVersion']
    main, = [v for v in b['editVersions'] if v['isMain']]
    if not (project == document['workflowProjectId'] == frozen['workflowProjectId'] and
            document['confirmedCustomerTargetIds'] == [b['id']] and
            b['id'] == frozen['studioTargetId'] == document['activeTargetId'] and
            a['selected'] and not b['selected'] and main['id'] == b['activeEditVersionId'] and
            main['id'] != frozen['version']['id']):
        raise ValueError('Saved customer confirmation, active photo, main variant or manual selection changed')
    return dict(processId=app_id, source='psutil.Process.memory_maps(grouped=False) on Windows',
                mappedImages=mapped, workflowProjectId=project, workFile=str(work), activeTargetId=b['id'],
                confirmedVersion=frozen['version']['id'], mainVersion=main['id'], manualSelection=a['id'])


if __name__ == '__main__':
    print(json.dumps(inspect(int(sys.argv[1]), float(sys.argv[2]), Path(sys.argv[3]), Path(sys.argv[4]))))
