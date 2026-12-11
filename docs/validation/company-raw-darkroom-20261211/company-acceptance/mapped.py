"""Capture real module mappings while an ordinary Windows GUI process is alive."""
import hashlib
import json
from pathlib import Path
import sys

import psutil


def main():
    pid = int(sys.argv[1])
    executable = Path(sys.argv[2]).resolve(strict=True)
    process = psutil.Process(pid)
    if Path(process.exe()) != executable:
        raise ValueError('Different executable')
    names = (executable.name, 'KitaoPhotoSelector.dll', 'RAWSelectionAssistant.Core.dll',
             'KitaoSonyYcc0222.dll', 'raw_r.dll')
    found = {name: set() for name in names}
    for mapping in process.memory_maps(grouped=False):
        path = Path(mapping.path)
        if path.name in found:
            found[path.name].add(path)
    images = []
    for name, paths in found.items():
        if paths != {executable.parent / name}:
            raise ValueError(f'Unexpected mapping for {name}: {paths}')
        path, = paths
        with path.open('rb') as binary:
            digest = hashlib.file_digest(binary, 'sha256').hexdigest()
        images.append(dict(path=str(path), sha256=digest))
    receipt = dict(pid=pid, processCreated=process.create_time(), images=images)
    Path(sys.argv[3]).write_text(json.dumps(receipt, indent=2)+'\n', encoding='utf-8')


if __name__ == '__main__':
    main()
