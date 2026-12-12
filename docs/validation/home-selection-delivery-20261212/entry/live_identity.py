"""Collect the three mapped ordinary binaries and the actual resumed RAW document from its verified PID."""
import json
from pathlib import Path
import sys
import psutil
from raw_case import read, require, sha, validate


def inspect(pid, created, exe, entry):
    proc = psutil.Process(pid)
    require(abs(proc.create_time() - created) < .02 and Path(proc.exe()) == exe, 'Product process identity changed')
    profile = read(entry / 'profile.json')
    case = (entry.parent / profile['case']).resolve(strict=True)
    delivery = entry / 'verified-delivery.json'
    require(sha(delivery) == profile['deliveryProofSha256'], 'The installed verification receipt changed')
    identity = validate(case, read(delivery), manual_mixed_raw=profile.get('manualMixedRaw', False))
    require(identity == profile['rawIdentity'], 'Live RAW work file differs from installation evidence')
    require(proc.cmdline()[1:] == ['--workflow-project=' + identity['workflowProjectId'], '--studio-resume=' + identity['workFile']],
            'Running candidate did not resume the original RAW document')
    expected = profile['productSha256']
    paths = {name: set() for name in expected}
    for mapping in proc.memory_maps(grouped=False):
        path = Path(mapping.path)
        if path.name in paths:
            paths[path.name].add(path)
    images = []
    for name, mapped in paths.items():
        require(mapped == {exe.parent / name}, 'Unexpected live mappings for ' + name)
        image, = mapped
        digest = sha(image)
        require(digest == expected[name], 'Different build of ' + name)
        images.append(dict(path=str(image), sha256=digest))
    return dict(processId=pid, mappedImages=images, **identity)


if __name__ == '__main__':
    print(json.dumps(inspect(int(sys.argv[1]), float(sys.argv[2]), Path(sys.argv[3]), Path(sys.argv[4]))))
