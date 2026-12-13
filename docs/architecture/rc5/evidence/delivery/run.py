"""Fresh private desktop, ordinary Release, local service and HTTP-only customer."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess
import sys
import time
from urllib.request import build_opener, ProxyHandler

import psutil
sys.path.insert(0, str(Path(__file__).resolve().parents[4] / "validation/home-selection-delivery-20261212/replay"))
from customer_http import customer


def digest(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def record_mapping(case, product):
    launch = json.loads((case / 'grade-launch.json').read_bytes())
    process = psutil.Process(launch['Id'])
    from datetime import datetime
    if (abs(process.create_time() - datetime.fromisoformat(launch['creationUtc']).timestamp()) > .025
            or Path(process.exe()) != product):
        raise ValueError('Process identity changed')
    names = ('KitaoPhotoSelector.exe', 'KitaoPhotoSelector.dll', 'RAWSelectionAssistant.Core.dll', 'raw_r.dll')
    mapped = {Path(m.path) for m in process.memory_maps(grouped=False)}
    images = {}
    for name in names:
        path = product.parent / name
        if {m for m in mapped if m.name.lower() == name.lower()} != {path}:
            raise ValueError('Unexpected mapped image ' + name)
        images[name] = digest(path)
    (case / 'mapped.json').write_text(json.dumps(dict(pid=process.pid, version=launch['version'], images=images), indent=2))


def run(case, product, service, driver, observer, photo_a, photo_b, delivery, resume=False):
    if photo_a.suffix.lower() not in ('.arw', '.cr3') or photo_b.suffix.lower() != '.arw' or digest(photo_a) == digest(photo_b):
        raise ValueError('Use distinct A (ARW/CR3) and B (ARW) originals')
    if not resume:
        case.mkdir(parents=True, exist_ok=False)
        for part in ('runtime', 'runtime-local', 'runtime-temp', 'private', 'sources/A', 'sources/B'):
            (case / part).mkdir(parents=True)
        for label, src in [('A', photo_a), ('B', photo_b)]:
            target = case / 'sources' / label / ('FRAME' + src.suffix.upper())
            shutil.copyfile(src, target)
            if digest(src) != digest(target):
                raise ValueError('Source copy mismatch')
    elif not (case / 'rc5-fresh-ready.json').is_file() or (case / 'grade-launch.json').exists():
        raise ValueError('Resume is only supported after fresh/middle and before grade; case retained')
    with socket.socket() as available:
        available.bind(('127.0.0.1', 0))
        port = available.getsockname()[1]
    key = secrets.token_hex(32)
    if resume:
        sys.path.insert(0, str(Path(__file__).resolve().parents[4] / 'validation/home-selection-delivery-20261212/entry'))
        from open_candidate import owner_key
        key = owner_key(case)
        port = json.loads((case / 'private/service-profile.json').read_bytes())['port']
    endpoint = f'http://127.0.0.1:{port}'
    env = {k: v for k, v in os.environ.items()
           if not k.upper().startswith(('PIXELTART_', 'PIXEL_TART_', 'KITAO_', 'SONY_', 'DOTNET_STARTUP_HOOKS',
                                        'ASPNETCORE_', 'KESTREL_', 'DOTNET_URLS')) and k.upper() != 'URLS'}
    env.update(PIXELTART_SELECTION_LOCALDEV_ROOT=str(case / 'service-state'), PIXELTART_SELECTION_LOCALDEV_PORT=str(port),
               PIXELTART_SELECTION_OWNER_KEY=key, PIXELTART_SELECTION_PUBLIC_BASE_URL=endpoint,
               PIXELTART_SELECTION_ENDPOINT=endpoint + '/')
    with (case / 'private/server.log').open('wb') as log:
        server = subprocess.Popen([str(service)], cwd=service.parent, env=env, stdout=log, stderr=subprocess.STDOUT,
                                  creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            opener = build_opener(ProxyHandler({}))
            due = time.monotonic() + 30
            while time.monotonic() < due:
                if server.poll() is not None:
                    raise RuntimeError('Isolated service exited')
                try:
                    with opener.open(endpoint + '/health/ready', timeout=1) as resp:
                        metadata = json.load(resp)
                    if (metadata.get('ready') is True and metadata.get('mode') == 'LocalDevHttpV1' and
                            metadata['instanceId'] == (case / 'service-state/service-instance.id').read_text(encoding='utf-8-sig').strip()):
                        break
                except OSError:
                    pass
                time.sleep(.1)
            else:
                raise TimeoutError('Local service not ready')
            env.update(SONY_OBSERVER=str(observer), SONY_FLOW_PHASE='delivery' if delivery else 'selection')
            desktop = Path(os.environ['GJ_RC5_DESKTOP_DRIVER'])
            command = [sys.executable, '-B', str(desktop), '--cwd', str(driver.parent), '--',
                       str(driver), str(case), str(product)]
            if resume:
                command.append('rc5-selection')
            child = subprocess.Popen(command, env=env)
            try:
                while child.poll() is None:
                    if (case / 'private/invitation').exists():
                        try:
                            report = customer(case, endpoint, inspect_only=not delivery)
                            print(f"First customer JPEG decoded in {report['timing']['firstJpegDecodedMs']:.2f} ms", flush=True)
                        except Exception as exc:
                            (case / 'client-error.txt').write_text(type(exc).__name__)
                            raise
                        break
                    if (case / 'brightness.json').exists() and not (case / 'mapped.json').exists():
                        record_mapping(case, product)
                    time.sleep(.01)
            finally:
                code = child.wait(timeout=3500)
            if code == 0 and not delivery:
                # Review-only runs cannot use the invitation after the local server exits.
                (case / 'private/invitation').unlink(missing_ok=True)
            if code:
                raise RuntimeError(f'Native replay failed ({code}); see case/ui.log')
        finally:
            if server.poll() is None:
                server.terminate()
            server.wait(timeout=15)


if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('case', type=Path)
    keys = ('product', 'service', 'driver', 'observer', 'photo_a', 'photo_b')
    for key in keys:
        p.add_argument(key, type=Path)
    p.add_argument('--delivery', action='store_true')
    p.add_argument('--resume-after-middle', action='store_true')
    a = p.parse_args()
    run(a.case.resolve(), *(getattr(a, k).resolve(strict=True) for k in keys), a.delivery, a.resume_after_middle)
