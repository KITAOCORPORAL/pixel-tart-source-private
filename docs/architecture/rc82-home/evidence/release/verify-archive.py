"""Independently verify every compressed and extracted file against the stage manifest."""
import hashlib
import json
from pathlib import Path
import sys
import zipfile


def digest(stream):
    return hashlib.file_digest(stream, 'sha256').hexdigest()


def verify(root):
    package = json.loads((root / 'package.json').read_bytes())
    manifest = package['files']
    archive = root / package['archive']
    output = root / 'unpacked'
    with archive.open('rb') as stream:
        sha = digest(stream)
    if sha != package['sha256'] or archive.stat().st_size != package['archiveBytes']:
        raise ValueError('Unexpected archive')
    actual = {file.relative_to(output).as_posix() for file in output.rglob('*') if file.is_file()}
    with zipfile.ZipFile(archive) as z:
        if not manifest or len(z.infolist()) != len(manifest) or set(z.namelist()) != manifest.keys() or actual != manifest.keys():
            raise ValueError('Extra, duplicate or missing files')
        for name, info in manifest.items():
            file = output / name
            if not file.resolve().is_relative_to(output.resolve()) or file.stat().st_size != info['bytes'] or z.getinfo(name).file_size != info['bytes']:
                raise ValueError('Entry changed')
            with z.open(name) as packed, file.open('rb') as expanded:
                if digest(packed) != info['sha256'] or digest(expanded) != info['sha256']:
                    raise ValueError('File hash mismatch')
    result = dict(sourceCommit=package['sourceCommit'], archiveSha256=sha, bothArchiveAndExtractionMatched=len(manifest),
                  contentBytes=sum(f['bytes'] for f in manifest.values()), sha256PerFile=True, extraOrMissingFiles=0)
    with (root / 'verified.json').open('x', encoding='utf-8', newline='\n') as receipt:
        receipt.write(json.dumps(result, indent=2) + '\n')


if __name__ == '__main__':
    verify(Path(sys.argv[1]))
