"""Start a disposable loopback-only published room, then run its real Chromium UI test.

python accept_prop_images.py --dotnet PATH --dll PATH --openssl PATH --chrome PATH --output NEW_DIR
Requires Node.js with playwright (or NODE_PATH); output is private and must not exist.
No production endpoint, destination, credentials, profile or certificates are accepted.
"""
import argparse
import base64
import hashlib
import http.client
import json
import os
from pathlib import Path
import secrets
import socket
import ssl
import subprocess
import time
from uuid import uuid4


def run(args):
    here = Path(__file__).resolve().parent
    dll = Path(args.dll).resolve(strict=True)
    root = Path(args.output).resolve()
    root.mkdir(exist_ok=False)
    # Private key and browser state stay under this new QA root.
    key, cert, pfx = [root / n for n in ('qa-key.pem', 'qa-cert.pem', 'qa.pfx')]
    def openssl(*cmd, stdin=None):
        return subprocess.run([args.openssl, *map(str, cmd)], input=stdin,
                              capture_output=True, check=True).stdout
    openssl('req', '-new', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '1',
            '-subj', '/CN=Planning props isolated QA', '-addext', 'subjectAltName=IP:127.0.0.1',
            '-keyout', key, '-out', cert)
    openssl('pkcs12', '-export', '-inkey', key, '-in', cert, '-out', pfx, '-passout', 'pass:')
    spki = base64.b64encode(hashlib.sha256(openssl('pkey', '-pubin', '-outform', 'DER',
        stdin=openssl('x509', '-in', cert, '-noout', '-pubkey'))).digest()).decode()
    with socket.socket() as sock:
        sock.bind(('127.0.0.1', 0))
        port = sock.getsockname()[1]
    tls = ssl.create_default_context(cafile=str(cert))
    token = secrets.token_hex(32)
    secret_file = root / 'qa-control.key'
    secret_file.write_text(token, encoding='ascii')
    uid = lambda: str(uuid4())
    destination, project, document, prop, other, shot = [uid() for _ in range(6)]
    identity = dict(destinationId=destination, projectId=project, documentId=document)
    origin = f'https://127.0.0.1:{port}'
    source = {'ProjectId': project, 'Document': {'Title': '服化道配图隔离验收', 'Body': '纯合成场景',
        'Package': {'ProjectId': project, 'DocumentId': document}, 'Resources': {'Items': [
            {'$kind':'prop','Id':prop,'Name':'旧外套 · 纵横图','Category':'服装','Quantity':2,'Notes':'保留旧备注','ShotIds':[shot]},
            {'$kind':'prop','Id':other,'Name':'秋冬全身造型 · 长外套与领针','Category':'服装与配饰','Quantity':1,'Notes':'试装时保留长靴，银色领针别在左翻领。'}]}}}
    encode = lambda x: json.dumps(x, ensure_ascii=False).encode()
    compact = project.replace('-', '')
    files = {f'ProjectPlanning/{compact}.planning.json': encode(source), f'ProjectShots/{compact}.shots.json': encode({
        'ProjectId':project,'Shots':[{'ShotId':shot,'ProjectId':project,'Order':0,'Name':'细节 · 衣领纹理','Status':0,'References':[]}]})}
    digest = lambda raw: hashlib.sha256(raw).hexdigest().upper()
    def call(endpoint, body=None, method='POST'):
        conn = http.client.HTTPSConnection('127.0.0.1',port,context=tls,timeout=12)
        try:
            raw = body if isinstance(body,bytes) else (encode(body) if body is not None else None)
            conn.request(method, endpoint, raw, {'Authorization':'Bearer '+token,'Content-Type':'application/octet-stream' if isinstance(body,bytes) else 'application/json'})
            response = conn.getresponse(); data = response.read()
            if not 200 <= response.status < 300: raise RuntimeError(f'QA service returned HTTP {response.status}')
            return json.loads(data) if data else None
        finally:
            conn.close()
    with (root/'server.log').open('wb') as log:
        proc=subprocess.Popen([args.dotnet,str(dll),'--data',str(root/'server'),'--lan','127.0.0.1','--port',str(port),'--cert',str(pfx),
            '--share-destination-id',destination,'--share-public-base',origin,'--share-control-secret-file',str(secret_file)],
            cwd=dll.parent,stdout=log,stderr=subprocess.STDOUT,env={**os.environ,'DOTNET_ROOT':str(Path(args.dotnet).resolve().parent)},
            creationflags=subprocess.CREATE_NO_WINDOW if os.name=='nt' else 0)
        try:
            for attempt in range(80):
                if proc.poll() is not None: raise RuntimeError('Isolated host exited; inspect its private server.log')
                try:
                    health=call('/health',method='GET'); assert health['destinationId']==destination; break
                except ConnectionRefusedError:
                    if attempt==79: raise
                    time.sleep(.15)
            begin=call('/api/share/begin',{**identity,'sourceFingerprint':digest(encode(source)),'files':[
                dict(path=k,length=len(b),sha256=digest(b)) for k,b in files.items()]})
            pub=begin['publicationId']
            for raw in files.values(): call(f'/api/share/{pub}/files/{digest(raw)}',raw,'PUT')
            ready=call(f'/api/share/{pub}/seal',{**identity,'manifestSha256':begin['manifestSha256']})
            assert ready['state']=='ready' and ready['projectId']==project and ready['documentId']==document
            data=dict(chrome=args.chrome,output=str(root),origin=origin,owner=ready['ownerUrl'],entry=ready['memberUrl'],
                      project=project,prop=prop,other=other,shot=shot,spki=spki)
            subprocess.run(['node',str(here/'accept_prop_images.cjs')],input=encode(data),check=True,env={**os.environ,'NODE_EXTRA_CA_CERTS':str(cert)})
        finally:
            if proc.poll() is None: proc.terminate(); proc.wait(timeout=15)


if __name__=='__main__':
    ap=argparse.ArgumentParser(description=__doc__)
    for arg in ('dotnet','dll','openssl','chrome','output'): ap.add_argument('--'+arg,required=True)
    run(ap.parse_args())
