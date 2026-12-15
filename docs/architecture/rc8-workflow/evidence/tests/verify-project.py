"""Read a completed isolated workflow. Emit no local paths, private manifests, or media."""
from collections import Counter
from email import message_from_bytes, policy
import hashlib
import io
import json
from pathlib import Path
import sys
import zipfile
from PIL import Image


def require(condition, label):
    if not condition:
        raise ValueError(label)


def digest(file):
    with file.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def check(root):
    studio = root / 'studio'
    data = json.loads((root / 'summary.json').read_bytes())
    capture, client, batch = data['capture'], data['client'], data['studio']
    require(capture['projectId'] == client['workflowProjectId'] == batch['project'] and capture['libraryId'] == batch['LibraryId'], 'Project continuity')
    require(len(set(capture['shotIds'])) == 10 and len(set(capture['lookIds'])) == 5, 'Shot continuity')
    require(capture['count'] == capture['filed'] == 104 and capture['unassigned'] == 0, 'Unreviewed capture')
    require(capture['originalSourcesUnchanged'] and capture['watchedSourcesUnchanged'] and client['sourcesIntact'], 'Changed originals')
    require(client['firstSelected'] == batch['selected'] == batch['verifiedOriginals'] == 20 and client['secondSelected'] == 19, 'Confirmation')
    require(batch['reopen'] and batch['distinctMainAndActive'] and batch['linksAdded'] == 40, 'Reopen and output registration')
    require(digest(studio / 'run.trx') == data['studioTRX'].lower() and digest(root / 'customer/run.trx') == data['customerTRX'].lower(), 'Test run identity')
    # The originals are only verified against the handoff within this explicitly supplied test directory.
    approved = json.loads((studio / 'input.private.json').read_bytes())['photos']
    originals = {}
    for item in approved:
        path = Path(item['source']).resolve(strict=True)
        require(path.is_relative_to((root / 'capture').resolve()) and digest(path) == item['sha'].lower(), 'Unverified source')
        originals[item['id'].lower()] = item['sha'].lower()
    require(len(originals) == 20, 'Distinct source identity')
    result = {}
    exported = set()
    compressed = Counter()
    for folder, typ, ext in [('jpeg', 'JPEG', '*.jpg'), ('tiff', 'TIFF', '*.tif'), ('compressed', 'JPEG', '*.jpg')]:
        files = list((studio / folder).rglob(ext))
        require(len(files) == 20, 'Image count')
        by_size, bits = Counter(), Counter()
        iccs = 0
        seen = set()
        for file in files:
            with Image.open(file) as im:
                require(im.format == typ, 'Decoder')
                im.load()
                by_size[str(im.size)] += 1
                if im.info.get('icc_profile'):
                    iccs += 1
                if typ == 'TIFF':
                    bits[str(tuple(im.tag_v2[258]))] += 1
                    require(set(im.tag_v2[258]) == {16}, 'TIFF precision')
            if folder == 'compressed':
                compressed[digest(file)] += 1
                continue
            receipt = json.loads(Path(str(file) + '.kitao-export.json').read_bytes())
            require(receipt['ExportProjectId'] == batch['project'] and receipt['LibraryId'] == batch['LibraryId'], 'Export context')
            asset = receipt['AssetId'].lower()
            require(asset not in seen and originals.get(asset) == receipt['SourceHash'].lower(), 'Asset identity')
            require(receipt['ExportId'] not in exported and digest(file) == receipt['OutputHash'].lower(), 'Unique export and digest')
            require(receipt['CompletionState'] == 'Completed' and receipt['RecipeSnapshot'] and receipt['EditVersionId'], 'Incomplete output')
            seen.add(asset)
            exported.add(receipt['ExportId'])
        require(iccs == 20, 'Embedded profile')
        if folder != 'compressed':
            require(seen == originals.keys(), 'Expected all selected photos')
        result[folder] = dict(count=len(files), dimensions=by_size, tiffBits=bits, embeddedIcc=iccs, bytes=sum(f.stat().st_size for f in files))
    archive, = list((studio / 'delivery').rglob('*.zip'))
    eml, = list((studio / 'delivery').rglob('*.eml'))
    mail = message_from_bytes(eml.read_bytes(), policy=policy.default)
    require(mail['X-Unsent'] == '1' and not any(mail[h] for h in ['To', 'Cc', 'Bcc']), 'Draft privacy')
    attachment, = list(mail.iter_attachments())
    require(attachment.get_payload(decode=True) == archive.read_bytes() and digest(archive) == batch['ZipSha256'].lower(), 'Draft and archive')
    with zipfile.ZipFile(archive) as z:
        require(len(z.namelist()) == len(set(z.namelist())) == 20 and z.testzip() is None, 'ZIP entries')
        require(Counter(hashlib.sha256(z.read(n)).hexdigest() for n in z.namelist()) == compressed, 'Compressed JPEG inventory')
        for name in z.namelist():
            with Image.open(io.BytesIO(z.read(name))) as im:
                im.load()
    result.update(source=data['sourceCommit'], originalIdsVerified=len(originals), distinctExportIds=len(exported),
                  zipSha256=batch['ZipSha256'], verifiedUncompressedFiles=20, draftZipMatches=True,
                  draftHasRecipients=False, unsentHeader=True, decoder='Pillow ' + Image.__version__)
    return result


if __name__ == '__main__':
    summary = check(Path(sys.argv[1]))
    with Path(sys.argv[2]).open('x', encoding='utf-8', newline='\n') as target:
        target.write(json.dumps(summary, indent=2) + '\n')
