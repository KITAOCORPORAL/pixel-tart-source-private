"""Re-read every archive member and extracted file against the original build inventory."""
from pathlib import Path, PurePosixPath
import hashlib
import json
import sys
import zipfile


def require(ok, message):
    if not ok:
        raise ValueError(message)


def sha(file):
    with file.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def main(root, output):
    manifest = json.loads((root / 'package.json').read_text('utf-8-sig'))
    archive = root / manifest['archive']
    require(sha(archive) == manifest['sha256'] and archive.stat().st_size == manifest['archiveBytes'], 'Archive mismatch')
    unpacked = root / 'unpacked'
    expected = manifest['files']
    require({item.relative_to(unpacked).as_posix() for item in unpacked.rglob('*') if item.is_file()} == set(expected),
            'Extraction inventory changed')
    total = 0
    with zipfile.ZipFile(archive) as z:
        require(len(z.namelist()) == len(set(z.namelist())) == len(expected) and set(z.namelist()) == set(expected),
                'Duplicate or missing entries')
        for item in z.infolist():
            name = item.filename
            path = PurePosixPath(name)
            require(not path.is_absolute() and '..' not in path.parts and ':' not in name and chr(92) not in name,
                    'Invalid archive path')
            require(path.parts[0] in ('GuangJing-x64', 'service'), 'Unexpected top-level folder')
            file = unpacked / name
            require(file.resolve().is_relative_to(unpacked.resolve()) and not file.is_symlink(), 'Unexpected link')
            require(file.stat().st_size == item.file_size == expected[name]['bytes'], 'Size mismatch')
            with z.open(item) as stream:
                member = hashlib.file_digest(stream, 'sha256').hexdigest()
            require(member == expected[name]['sha256'] == sha(file), 'Digest mismatch')
            total += item.file_size
    require(total == manifest['extractedBytes'] and len(expected) == manifest['extractedFiles'], 'Totals mismatch')
    result = dict(sourceCommit=manifest['sourceCommit'], archiveSha256=manifest['sha256'],
                  bothArchiveAndExtractionMatched=len(expected), contentBytes=total,
                  sha256PerFile=True, extraOrMissingFiles=0)
    with output.open('x', encoding='utf-8') as stream:
        json.dump(result, stream, indent=2)
        stream.write(chr(10))
    print(json.dumps(result))


if __name__ == '__main__':
    main(Path(sys.argv[1]), Path(sys.argv[2]))
