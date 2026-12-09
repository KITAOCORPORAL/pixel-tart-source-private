import argparse
import base64
import ctypes
import http.client
import json
import os
from pathlib import Path
import ssl
import subprocess
import time
from urllib.parse import urlsplit
from uuid import UUID

def confirmed_entry(config, receipt, role):
    expected = config['expected']
    if (receipt.get('state') != 'ready' or receipt.get('destinationId') != config['identity']['destinationId']
        or receipt.get('projectId') != expected['projectId'] or receipt.get('documentId') != expected['documentId']
        or receipt.get('publicationId') != config['manifestRoom']):
        raise RuntimeError('隔离项目、文档或房间不符。')
    origin = urlsplit(config['baseUrl'])
    target = urlsplit(receipt['ownerUrl'] if role == 'owner' else config['memberUrl'])
    required_path = '/r/' + UUID(config['manifestRoom']).hex + '/workbench.html'
    if (target.scheme,target.netloc) != (origin.scheme,origin.netloc) or target.path != required_path:
        raise RuntimeError('候选入口不属于这份本机项目和房间。')
    return target.geturl()

parser = argparse.ArgumentParser()
parser.add_argument('--role', choices=['owner', 'member'], default='owner')
parser.add_argument('--refresh-only', action='store_true')
args = parser.parse_args()
private = Path(__file__).resolve().parent
root = private.parent
runtime = json.loads((private / 'service-private.json').read_text('utf-8-sig'))
config_path = private / 'field-browser-input.json'
config = json.loads(config_path.read_text('utf-8-sig'))
origin = urlsplit(config['baseUrl'])
assert config.get('purpose') == 'planning-field-route-isolated'
assert origin.scheme == 'https' and origin.hostname == '127.0.0.1' and origin.path in ('','/')
assert len(base64.b64decode(config['spki'], validate=True)) == 32
assert Path(runtime['service']).resolve().is_relative_to(root.resolve())
assert Path(runtime['snapshot']).resolve().is_relative_to(private.resolve())
assert Path(runtime['controlSecretFile']).resolve().is_relative_to(private.resolve())
assert Path(runtime['certificate']).resolve().is_relative_to(private.resolve())
tls = ssl.create_default_context(cafile=runtime['publicCertificate'])
control = Path(runtime['controlSecretFile']).read_text('ascii').strip()

def call(endpoint, body=None):
    connection = http.client.HTTPSConnection(origin.hostname, origin.port, context=tls, timeout=3)
    try:
        raw = json.dumps(body).encode() if body is not None else None
        connection.request('POST' if raw else 'GET', endpoint, raw, {'Authorization':'Bearer '+control,'Content-Type':'application/json'})
        response = connection.getresponse()
        data = response.read()
        if response.status != 200:
            raise RuntimeError('候选服务未返回有效结果。')
        return json.loads(data)
    finally:
        connection.close()

try:
    try:
        health = call('/health')
    except ConnectionRefusedError:
        with (private / 'service-restart.log').open('ab') as log:
            environment = {**os.environ,'DOTNET_ROOT':str(Path(runtime['dotnet']).parent),'DOTNET_ROOT_X64':str(Path(runtime['dotnet']).parent)}
            process = subprocess.Popen([runtime['dotnet'], *runtime['arguments']], cwd=Path(runtime['service']).parent, env=environment,
                                       stdout=log, stderr=subprocess.STDOUT, creationflags=subprocess.CREATE_NO_WINDOW)
        runtime['pid'] = process.pid
        (private / 'service-private.json').write_text(json.dumps(runtime,indent=2),encoding='utf-8')
        for attempt in range(60):
            if process.poll() is not None:
                raise RuntimeError('隔离候选启动失败，请保留 qa-private/service-restart.log 交给 Codex。')
            try:
                health = call('/health')
                break
            except ConnectionRefusedError:
                time.sleep(.15)
        else:
            raise RuntimeError('隔离候选启动超时。')
    if health.get('destinationId') != runtime['destinationId'] or health.get('mode') != 'planning-share-candidate':
        raise RuntimeError('当前端口不是这份隔离候选，没有继续打开。')
    receipt = call('/api/share/status',config['identity'])
    entry = confirmed_entry(config,receipt,args.role)
    if args.role == 'owner':
        config['ownerUrl'] = entry.split('&route=')[0] + '&route=timeline'
        config_path.write_text(json.dumps(config,ensure_ascii=False,indent=2),encoding='utf-8')
    if args.refresh_only:
        print('PASS: isolated candidate healthy; owner entry refreshed')
    else:
        profile = private / ('owner-browser' if args.role == 'owner' else 'member-browser')
        launch = [config['browser'], '--user-data-dir='+str(profile), '--no-first-run', '--no-default-browser-check',
                  '--no-proxy-server', '--ignore-certificate-errors-spki-list='+config['spki'], '--new-window',
                  config['ownerUrl' if args.role == 'owner' else 'memberUrl']]
        subprocess.Popen(launch, creationflags=subprocess.CREATE_NO_WINDOW)
        print('已打开光镜现场操作独立候选。')
except Exception as error:
    if args.refresh_only:
        raise
    ctypes.windll.user32.MessageBoxW(None,str(error),'光镜独立候选',0x10)
    raise SystemExit(1)
