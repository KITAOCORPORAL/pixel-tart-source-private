import hashlib
import io
import json
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Thread
from uuid import uuid4
from copy import deepcopy

from PIL import Image
from customer_http import PublicClient, check_receipt, customer


def write(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data), encoding='utf8')


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def rejects(action):
    try:
        action()
    except ValueError:
        return
    raise AssertionError('Expected invalid customer input to fail closed')


with TemporaryDirectory() as work:
    case = Path(work)
    private = case / 'private'
    private.mkdir()
    public_id = 'e' * 36
    token = 'f' * 64
    api = '/v1/client/selection/' + public_id
    album_id, image_a, image_b = (str(uuid4()) for _ in range(3))
    state = {'locked': False, 'revision': 3, 'selected': False, 'confirm': None, 'order': []}
    assets = []
    targets = []
    previews = {}
    for i, (label, image_id, ext) in enumerate((('A', image_a, 'CR3'), ('B', image_b, 'ARW'))):
        path = case / 'sources' / label / ('FRAME.' + ext)
        path.parent.mkdir(parents=True)
        path.write_text(image_id, encoding='utf8')
        target = dict(id=str(uuid4()), activeEditVersionId=str(uuid4()), path=str(path), sourceHash=digest(path))
        targets.append(target)
        raster = Image.new('RGB', (240,160))
        raster.putdata([((x * (4 if i else 1)) % 256, (y * (1 if i else 4)) % 256, (x+y if i else x-y) % 256)
                        for y in range(160) for x in range(240)])
        prepared = case / 'private' / (label + '.png')
        raster.save(prepared)
        write(Path(str(prepared)+'.kitao-export.json'), dict(StudioTargetId=target['id'], SourceHash=target['sourceHash'],
              EditVersionId=target['activeEditVersionId'], OutputHash=digest(prepared)))
        assets.append(dict(Id=image_id, ProjectId=album_id, LocalSourcePath=str(prepared)))
        data = io.BytesIO()
        raster.save(data, format='JPEG', quality=92)
        previews[image_id] = data.getvalue()
    write(case/'before-send.json', dict(targets=targets))
    write(case/'runtime'/'OnlineSelection'/'workspace.json', dict(Projects=[dict(Id=album_id)], Assets=assets))

    class SimulatePage(BaseHTTPRequestHandler):
        def log_message(self, fmt, *args):
            pass

        def reply(self, body, mime='application/json'):
            if isinstance(body, dict):
                body = json.dumps(body).encode()
            self.send_response(200)
            self.send_header('Content-Type', mime)
            self.end_headers()
            self.wfile.write(body)

        def do_GET(self):
            state['order'].append(self.path)
            assert '#' not in self.path
            if self.path.startswith(api):
                assert self.headers['Authorization'] == 'Bearer ' + token
                if self.path == api:
                    self.reply(dict(project=dict(id=album_id, publicId=public_id, selectionVersion=1,
                        revision=state['revision']), isLocked=state['locked'], confirmation=state['confirm']))
                elif self.path == api+'/assets':
                    self.reply(dict(items=[dict(selectionAssetId=i, selected=i==image_b and state['selected'],
                        previewUrl=api+'/assets/'+i+'/preview') for i in previews], nextCursor=None))
                else:
                    self.reply(previews[self.path.split('/')[-2]], 'image/jpeg')
            else:
                assert self.headers.get('Authorization') is None
                if self.path == '/s/'+public_id:
                    self.reply(b'<link rel="stylesheet" href="/selection-client.css"><script defer src="/selection-client.js"></script>'
                               b'<div id="gallery"></div><button id="confirm"></button><div id="receipt"></div>', 'text/html')
                elif self.path == '/selection-client.js':
                    self.reply(b'const routes = ["/choices/", "/confirm", "item.previewUrl"];', 'text/javascript')
                else:
                    assert self.path == '/selection-client.css'
                    self.reply(b'html {}', 'text/css')

        def check_body(self):
            assert self.headers['Authorization'] == 'Bearer ' + token
            body = json.loads(self.rfile.read(int(self.headers['content-length'])))
            assert body['expectedRevision'] == state['revision'] and body['expectedSelectionVersion'] == 1
            return body

        def do_PUT(self):
            body = self.check_body()
            assert self.path == api+'/choices/'+image_b and body['selected'] is True and not body['favorite']
            assert len(body['operationId']) == 32
            state['selected'] = True
            state['revision'] += 1
            self.reply(dict(projectId=album_id, selectionAssetId=image_b, selectionVersion=1,
                            revision=state['revision'], isLocked=False))

        def do_POST(self):
            body = self.check_body()
            assert self.path == api+'/confirm' and body['confirmed'] and state['selected']
            assert len(body['confirmationNonce']) == 32
            state['locked'] = True
            state['revision'] += 1
            state['confirm'] = dict(projectId=album_id, selectionVersion=1, revision=state['revision'], isLocked=True,
                confirmedAtUtc='2026-12-12T12:00:00+00:00', items=[dict(imageId=i, selectionProjectId=album_id,
                    selected=(i==image_b)) for i in previews])
            self.reply(state['confirm'])

    with ThreadingHTTPServer(('127.0.0.1', 0), SimulatePage) as server:
        t = Thread(target=server.serve_forever, daemon=True)
        t.start()
        endpoint = f'http://127.0.0.1:{server.server_port}'
        invitation = private/'invitation'
        invitation.write_text(f'{endpoint}/s/{public_id}#token={token}', encoding='utf8')
        rejects(lambda: PublicClient('http://localhost:1234', f'{endpoint}/s/{public_id}#token={token}'))
        rejects(lambda: PublicClient(endpoint, f'http://127.0.0.1:1/s/{public_id}#token={token}'))
        rejects(lambda: PublicClient(endpoint, f'{endpoint}/s/{public_id}?token={token}'))
        client = PublicClient(endpoint, invitation.read_text())
        rejects(lambda: client.request('https://example.invalid/', 'text/html', authenticated=True))
        rejects(lambda: client.request('//example.invalid/', 'text/html', authenticated=True))
        inspect = customer(case, endpoint, inspect_only=True)
        assert not inspect['locked'] and invitation.exists() and not state['locked']
        assert inspect['timing']['firstJpegCompletedMs'] <= inspect['timing']['firstJpegDecodedMs']
        assert inspect['browser'] is None and not inspect['productUIConfirmation']
        assert 'no browser rendering' in inspect['timing']['scope']
        assert state['order'][0] == '/s/'+public_id and state['order'].count(api+'/assets') == 1
        report = customer(case, endpoint)
        assert report['locked'] and report['selectedImageIds'] == [image_b] and state['locked']
        assert not invitation.exists() and (case/'browser.json').exists()
        assert token not in (case/'browser.json').read_text(encoding='utf8')
        assert report['timing']['firstJpegCompletedMs'] <= report['timing']['firstJpegDecodedMs']
        assert report['timing']['firstJpegDecodedMs'] <= report['timing']['firstIdentityVerifiedMs']
        rejects(lambda: customer(case, endpoint))
        valid = report['confirmation']
        known = {image_a, image_b}
        invalid = deepcopy(valid)
        invalid['items'][0]['selected'] = True
        rejects(lambda: check_receipt(invalid, album_id, 1, 4, known, image_b))
        invalid = deepcopy(valid)
        invalid['items'][1]['imageId'] = image_a
        rejects(lambda: check_receipt(invalid, album_id, 1, 4, known, image_b))
        invalid = deepcopy(valid)
        invalid['selectionVersion'] = True
        rejects(lambda: check_receipt(invalid, album_id, 1, 4, known, image_b))
        invalid = deepcopy(valid)
        invalid['confirmedAtUtc'] = '2026-12-12T12:00:00'
        rejects(lambda: check_receipt(invalid, album_id, 1, 4, known, image_b))
        print('Passed public HTML/assets/JPEG read, B-only mutation/lock/readback and invite confidentiality')
        server.shutdown()
        t.join()
