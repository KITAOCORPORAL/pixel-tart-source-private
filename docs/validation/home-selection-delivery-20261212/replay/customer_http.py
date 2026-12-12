"""Exercise the public two-photo HTTP contract, without opening or rendering a browser."""

import argparse
import hashlib
import io
import json
import re
import secrets
import time
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
from html.parser import HTMLParser
from pathlib import Path
from statistics import correlation
from urllib.error import HTTPError
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, ProxyHandler, Request, build_opener
from uuid import UUID

from PIL import Image, ImageChops, ImageCms, ImageOps, ImageStat


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class CustomerPage(HTMLParser):
    def __init__(self):
        super().__init__()
        self.ids = set()
        self.resources = {}

    def handle_starttag(self, tag, attrs):
        attributes = dict(attrs)
        if 'id' in attributes:
            self.ids.add(attributes['id'])
        if tag == 'script' and 'defer' in attributes:
            self.resources['script'] = attributes.get('src')
        if tag == 'link' and attributes.get('rel') == 'stylesheet':
            self.resources['stylesheet'] = attributes.get('href')


def require(condition, message):
    if not condition:
        raise ValueError(message)


def read_json(path):
    return json.loads(path.read_bytes())


def sha256(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def srgb(image):
    profile = image.info.get('icc_profile')
    frame = ImageOps.exif_transpose(image).convert('RGB')
    if profile:
        return ImageCms.profileToProfile(frame, ImageCms.ImageCmsProfile(io.BytesIO(profile)),
                                         ImageCms.createProfile('sRGB'), outputMode='RGB')
    return frame


def reference(path, size=None):
    with Image.open(path) as image:
        frame = srgb(image)
    if size:
        frame.thumbnail((size, size), Image.Resampling.LANCZOS)
    return frame


def to_grid(image):
    return list(image.convert('L').resize((48, 32), Image.Resampling.BOX).getdata())


def mae(frame, control):
    resized = control.resize(frame.size, Image.Resampling.LANCZOS) if control.size != frame.size else control
    return sum(ImageStat.Stat(ImageChops.difference(frame, resized)).mean) / 3


def clock():
    return dict(perfCounterNs=time.perf_counter_ns(), utc=datetime.now(timezone.utc).isoformat())


def elapsed(start, end):
    return (end['perfCounterNs'] - start['perfCounterNs']) / 1_000_000


class PublicClient:
    def __init__(self, endpoint, invitation):
        service = urlsplit(endpoint)
        require(service.scheme == 'http' and service.hostname == '127.0.0.1' and service.port and
                service.netloc == f'127.0.0.1:{service.port}' and service.path in ('', '/') and
                not service.query and not service.fragment, 'Expected one isolated loopback service')
        link = urlsplit(invitation)
        require((link.scheme, link.netloc) == (service.scheme, service.netloc) and not link.query,
                'Invitation belongs to another service')
        public_id = re.fullmatch(r'/s/([0-9a-f]{36})', link.path)
        token = re.fullmatch(r'token=([A-Fa-f0-9]{64})', link.fragment)
        require(public_id and token, 'Invalid protected customer invitation')
        self.endpoint = endpoint.rstrip('/')
        self.page_path = link.path
        self.public_id = public_id[1]
        self.api_path = '/v1/client/selection/' + self.public_id
        self.token = token[1]
        self.opener = build_opener(ProxyHandler({}), NoRedirect())

    def request(self, path, content_type, *, authenticated=False, method='GET', value=None):
        require(path.startswith('/') and not path.startswith('//') and
                not any(character in path for character in ('#', '\\', '\r', '\n')),
                'Expected one same-origin HTTP resource path')
        headers = {'Cache-Control': 'no-store'}
        if authenticated:
            headers['Authorization'] = 'Bearer ' + self.token
        body = None
        if value is not None:
            headers['Content-Type'] = 'application/json'
            body = json.dumps(value).encode('utf-8')
        request = Request(self.endpoint + path, headers=headers, data=body, method=method)
        try:
            with self.opener.open(request, timeout=15) as response:
                require(response.status == 200 and response.headers.get_content_type() == content_type,
                        f'Unexpected customer {method} {content_type} response')
                return response.read()
        except HTTPError as error:
            raise ValueError(f'Customer {method} {content_type} returned HTTP {error.code}') from None

    def api(self, suffix='', method='GET', value=None):
        return json.loads(self.request(self.api_path + suffix, 'application/json', authenticated=True,
                                       method=method, value=value))


def published_references(case):
    state = read_json(case / 'before-send.json')
    require(len(state['targets']) == 2, 'Expected exactly two original RAW targets')
    require(len({target['id'] for target in state['targets']}) == 2,
            'Original RAW target identities must be distinct')
    workspace = read_json(case / 'runtime' / 'OnlineSelection' / 'workspace.json')
    require(len(workspace['Projects']) == 1, 'Expected the isolated workspace album')
    album = workspace['Projects'][0]['Id']
    assets = [row for row in workspace['Assets'] if row['ProjectId'] == album]
    require(len(assets) == 2, 'Expected exactly two published renders')
    refs = {}
    for target in state['targets']:
        source = Path(target['path']).resolve(strict=True)
        label = source.parent.name
        require((case / 'sources' / label).resolve() == source.parent and label in ('A', 'B') and label not in refs,
                'Target is outside the two-photo case')
        source_sha = sha256(source)
        require(source_sha == target['sourceHash'].lower(), 'Original RAW target hash mismatch')
        matches = []
        for asset in assets:
            prepared = Path(asset['LocalSourcePath'])
            receipt = read_json(Path(str(prepared) + '.kitao-export.json'))
            if receipt['StudioTargetId'] != target['id']:
                continue
            require(receipt['SourceHash'].lower() == source_sha and
                    receipt['EditVersionId'] == target['activeEditVersionId'] and
                    receipt['OutputHash'].lower() == sha256(prepared), 'Published render identity mismatch')
            matches.append((asset['Id'], prepared))
        require(len(matches) == 1, 'Expected one current render per RAW target')
        image_id, prepared = matches[0]
        refs[label] = dict(imageId=image_id, path=str(source), sha256=source_sha,
                           targetId=target['id'], editVersionId=target['activeEditVersionId'],
                           frame=reference(prepared, 1600))
    require(refs['A']['sha256'] != refs['B']['sha256'], 'A and B are identical RAWs')
    controls_dir = case / 'approved-control'
    if controls_dir.is_dir():
        controls = [p for p in controls_dir.iterdir() if p.suffix.lower() in {'.jpg', '.jpeg', '.tif', '.tiff', '.png'}]
        require(len(controls) == 1, 'Expected exactly one independently exported bright B control')
        control = reference(controls[0], 1600)
        require(control.size == refs['B']['frame'].size and mae(control, refs['B']['frame']) < 6,
                'Published B does not match the independently exported bright B')
    return album, refs


def check_receipt(receipt, album, version, previous_revision, ids, chosen):
    require(chosen in ids and receipt['projectId'] == album and
            type(receipt['selectionVersion']) is int and receipt['selectionVersion'] == version and
            type(receipt['revision']) is int and receipt['revision'] > previous_revision and receipt['isLocked'] is True and
            datetime.fromisoformat(receipt['confirmedAtUtc']).tzinfo is not None,
            'Invalid customer confirmation receipt')
    items = receipt['items']
    require(len(items) == len(ids) and {item['imageId'] for item in items} == ids and
            all(item['selectionProjectId'] == album and item['selected'] is (item['imageId'] == chosen)
                for item in items), 'Server did not lock B alone')


def customer(case, endpoint, *, inspect_only=False):
    invitation = case / 'private' / 'invitation'
    report_path = case / ('customer-inspection.json' if inspect_only else 'browser.json')
    require(not report_path.exists(), 'Customer checkpoint already exists')
    client = PublicClient(endpoint, invitation.read_text(encoding='utf-8-sig').strip())
    started = clock()
    document = CustomerPage()
    document.feed(client.request(client.page_path, 'text/html').decode('utf-8'))
    require({'gallery', 'confirm', 'receipt'}.issubset(document.ids) and
            document.resources == {'script': '/selection-client.js', 'stylesheet': '/selection-client.css'},
            'Unexpected public customer page controls or resources')
    with ThreadPoolExecutor(max_workers=2) as downloads:
        js = downloads.submit(client.request, '/selection-client.js', 'text/javascript')
        css = downloads.submit(client.request, '/selection-client.css', 'text/css')
        script = js.result().decode('utf-8')
        require(css.result() and '/choices/' in script and '/confirm' in script and 'item.previewUrl' in script,
                'Unexpected customer script contract')

    view = client.api()
    project = view['project']
    version, revision = project['selectionVersion'], project['revision']
    require(project['publicId'] == client.public_id and
            type(version) is int and version > 0 and type(revision) is int and revision >= 0 and
            view['isLocked'] is False, 'Expected the new unlocked customer invitation')
    page = client.api('/assets')
    items = page['items']
    require(len(items) == 2 and page['nextCursor'] is None and
            len({UUID(item['selectionAssetId']) for item in items}) == 2 and
            all(item['selected'] is False for item in items), 'Expected two unselected customer photos')
    previews = []
    for item in items:
        image_id = item['selectionAssetId']
        preview_path = f'{client.api_path}/assets/{image_id}/preview'
        require(item['previewUrl'] == preview_path, 'Preview URL does not belong to the customer album')
        encoded = client.request(preview_path, 'image/jpeg', authenticated=True)
        downloaded = clock()
        with Image.open(io.BytesIO(encoded)) as image:
            require(image.format == 'JPEG', 'Customer preview is not a JPEG')
            decoded = image.convert('RGB')
            decoded_at = clock()
            frame = srgb(image)
        previews.append((image_id, encoded, downloaded, decoded, decoded_at, frame))

    # Prove which source was served only after collecting page-to-preview timings.
    # Reading full-resolution local reference files is outside those timings.
    album, refs = published_references(case)
    refs_by_id = {UUID(ref['imageId']): label for label, ref in refs.items()}
    require(UUID(project['id']) == UUID(album) and
            {UUID(item['selectionAssetId']) for item in items} == set(refs_by_id),
            'Customer album or photo identity differs from the publication')
    reference_grids = {label: to_grid(ref['frame']) for label, ref in refs.items()}
    rows = []
    for image_id, encoded, downloaded, decoded, decoded_at, frame in previews:
        label = refs_by_id[UUID(image_id)]
        grid = to_grid(frame)
        scores = {key: correlation(grid, reference_grid) for key, reference_grid in reference_grids.items()}
        errors = {key: mae(frame, ref['frame']) for key, ref in refs.items()}
        other = 'B' if label == 'A' else 'A'
        w, h = frame.size
        rw, rh = refs[label]['frame'].size
        require(abs(w - h * rw / rh) <= 2 and scores[label] > 0.4 and scores[label] > scores[other] + 0.12 and
                errors[label] < max(8, errors[other] * 0.45),
                'Customer JPEG does not match the expected published RAW render')
        verified = clock()
        rows.append(dict(imageId=image_id, label=label, size=list(frame.size),
                         encodedSHA256=hashlib.sha256(encoded).hexdigest(),
                         decodedRGB=hashlib.sha256(decoded.tobytes()).hexdigest(),
                         httpSrgb=hashlib.sha256(frame.tobytes()).hexdigest(),
                         sceneCorrelationA=scores['A'], sceneCorrelationB=scores['B'],
                         maeToA=errors['A'], maeToB=errors['B'],
                         jpegReceived=downloaded, jpegDecoded=decoded_at, identityVerified=verified))
    by_label = {row['label']: row for row in rows}
    chosen = by_label['B']['imageId']
    receipt = None
    if not inspect_only:
        result = client.api('/choices/' + chosen, 'PUT', dict(selected=True, favorite=False,
                            expectedSelectionVersion=version, expectedRevision=revision,
                            operationId=secrets.token_hex(16)))
        require(result['projectId'] == project['id'] and result['selectionAssetId'] == chosen and
                result['selectionVersion'] == version and result['revision'] > revision and
                result['isLocked'] is False, 'Invalid customer choice receipt')
        receipt = client.api('/confirm', 'POST', dict(confirmed=True, confirmationNonce=secrets.token_hex(16),
                             expectedSelectionVersion=version, expectedRevision=result['revision']))
        ids = {row['imageId'] for row in rows}
        check_receipt(receipt, project['id'], version, result['revision'], ids, chosen)
        locked_view = client.api()
        require(locked_view['isLocked'] is True and locked_view['confirmation'] == receipt and
                locked_view['project']['revision'] == receipt['revision'], 'Customer readback returned a different lock')

    first = rows[0]
    timing = dict(requestStarted=started, firstJpegCompleted=first['jpegReceived'], firstJpegDecoded=first['jpegDecoded'],
                  firstIdentityVerified=first['identityVerified'],
                  firstJpegCompletedMs=elapsed(started, first['jpegReceived']),
                  firstJpegDecodedMs=elapsed(started, first['jpegDecoded']),
                  firstIdentityVerifiedMs=elapsed(started, first['identityVerified']),
                  scope='HTTP HTML/resources/API/first JPEG transfer and Python decode; no browser rendering',
                  identityVerificationIncludesLocalReferenceIO=True)
    report = dict(transport='public-http', browser=None, realPhone=False, productUIConfirmation=False,
                  endpoint=endpoint, locked=bool(receipt), albumId=project['id'], confirmation=receipt,
                  timing=timing, rawSources={k: {key: value for key, value in ref.items() if key != 'frame'}
                                             for k, ref in refs.items()},
                  images=rows, AImageId=by_label['A']['imageId'], BImageId=chosen,
                  selectedImageIds=[chosen] if receipt else [])
    temporary = case / 'private' / (report_path.name + '.tmp')
    temporary.write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    temporary.replace(report_path)
    if receipt:
        invitation.unlink()
    return report


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('case', type=Path)
    parser.add_argument('endpoint')
    parser.add_argument('--inspect-only', action='store_true')
    args = parser.parse_args()
    report = customer(args.case.resolve(strict=True), args.endpoint, inspect_only=args.inspect_only)
    print(f"Customer first JPEG decoded in {report['timing']['firstJpegDecodedMs']:.2f} ms. Locked B: {report['locked']}.")
