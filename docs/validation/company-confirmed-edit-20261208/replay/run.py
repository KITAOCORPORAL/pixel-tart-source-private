"""Run the ordinary Windows app on a private desktop against its own loopback album."""
import argparse
import hashlib
import io
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import sys
import time
from urllib.request import build_opener, ProxyHandler

from PIL import Image, ImageChops, ImageDraw, ImageStat
from playwright.sync_api import expect, sync_playwright


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def prepare(root):
    root.mkdir(parents=True, exist_ok=False)
    for folder in ('A', 'B', 'private', 'runtime', 'runtime-local', 'runtime-temp', 'archive',
                   'first', 'second', 'approved-control', 'current-control'):
        (root / folder).mkdir()
    for label, background, foreground in [('A', (145, 30, 43), (215, 164, 120)), ('B', (16, 77, 137), (34, 145, 155))]:
        image = Image.new('RGB', (960, 640), background)
        draw = ImageDraw.Draw(image)
        if label == 'A':
            draw.rectangle((240, 96, 720, 544), fill=foreground)
        else:
            draw.ellipse((230, 76, 730, 576), fill=foreground)
        image.save(root / label / 'FRAME.jpg', quality=95, subsampling=0)


def rgb(path):
    with Image.open(path) as image:
        return image.convert('RGB')


def difference(a, b):
    if b.size != a.size:
        b = b.resize(a.size, Image.Resampling.LANCZOS)
    return sum(ImageStat.Stat(ImageChops.difference(a, b)).mean) / 3


def customer(root, chrome, endpoint):
    invitation = root / 'private' / 'invitation'
    link = invitation.read_text(encoding='utf-8-sig').strip()
    invitation.unlink()
    require(link.startswith(endpoint + '/'), 'Invitation belongs to a different service')
    approved, = (root / 'approved-control').glob('*.jpg')
    refs = [rgb(root / 'A' / 'FRAME.jpg'), rgb(approved)]
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=str(chrome), headless=True,
                                     args=['--no-proxy-server', '--disable-background-networking'])
        try:
            page = browser.new_page(viewport={'width': 1100, 'height': 780}, is_mobile=False, has_touch=False)
            page.set_default_timeout(20000)
            previews = {}

            def preview(response):
                if response.status == 200 and response.url.endswith('/preview'):
                    previews[response.url.split('/')[-2]] = response

            page.on('response', preview)
            page.goto(link, wait_until='domcontentloaded')
            expect(page.get_by_alt_text('选片预览')).to_have_count(2)
            page.wait_for_function("[...document.querySelectorAll('article.card img')].filter(i => i.naturalWidth > 0).length === 2")
            cards = page.locator('article.card').evaluate_all("""cards => cards.map(c => {
                const img = c.querySelector('img');
                return { id: c.querySelector('input[type=checkbox]').dataset.assetId,
                         blob: img.src.startsWith('blob:'), size: [img.naturalWidth, img.naturalHeight] };
            })""")
            checks = page.locator('article.card input[type=checkbox]')
            expect(checks).to_have_count(2)
            rows = []
            for i, card in enumerate(cards):
                expect(checks.nth(i)).not_to_be_checked()
                raw = previews[card['id']].body()
                pixels = rgb(io.BytesIO(raw))
                require(card['blob'] and list(pixels.size) == card['size'], 'Displayed preview identity or size mismatch')
                rows.append(dict(imageId=card['id'], size=card['size'], encodedSHA256=hashlib.sha256(raw).hexdigest(),
                                 decodedRGB=hashlib.sha256(pixels.tobytes()).hexdigest(),
                                 maeToA=difference(pixels, refs[0]), maeToApprovedB=difference(pixels, refs[1])))
            a, b = sorted(range(2), key=lambda i: rows[i]['maeToA'])
            require(rows[a]['maeToA'] < .20 * rows[a]['maeToApprovedB'] and
                    rows[b]['maeToApprovedB'] < .20 * rows[b]['maeToA'], 'Cannot distinguish A and approved B on the customer page')
            checks.nth(b).check()
            expect(page.locator('#status')).to_have_text('选择已保存')
            page.get_by_role('button', name='确认选择并锁定').click()
            expect(page.locator('#receipt')).to_be_visible()
            expect(checks.nth(b)).to_be_disabled()
            expect(checks.nth(b)).to_be_checked()
            expect(checks.nth(a)).not_to_be_checked()
            report = dict(browser=browser.version, realPhone=False, productUIConfirmation=True, locked=True,
                          images=rows, AImageId=rows[a]['imageId'], BImageId=rows[b]['imageId'], selectedImageIds=[rows[b]['imageId']])
            ready = root / 'private' / 'browser.tmp'
            ready.write_text(json.dumps(report, indent=2), encoding='utf-8')
            ready.rename(root / 'browser.json')
        finally:
            browser.close()


def run(args):
    root = args.run.resolve()
    app, server, driver, chrome = (p.resolve(strict=True) for p in (args.app, args.service, args.driver, args.chrome))
    prepare(root)
    with socket.socket() as available:
        available.bind(('127.0.0.1', 0))
        port = available.getsockname()[1]
    endpoint = f'http://127.0.0.1:{port}'
    environ = {k: v for k, v in os.environ.items() if not k.startswith(('PIXELTART_', 'PIXEL_TART_', 'KITAO_'))}
    environ.update(PIXELTART_SELECTION_LOCALDEV_ROOT=str(root / 'service-state'), PIXELTART_SELECTION_LOCALDEV_PORT=str(port),
                   PIXELTART_SELECTION_OWNER_KEY=secrets.token_hex(32), PIXELTART_SELECTION_PUBLIC_BASE_URL=endpoint,
                   PIXELTART_SELECTION_ENDPOINT=endpoint + '/')
    opener = build_opener(ProxyHandler({}))
    with (root / 'private/server.log').open('wb') as log:
        service = subprocess.Popen([str(server)], cwd=server.parent, env=environ, stdout=log, stderr=subprocess.STDOUT,
                                   creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            for _ in range(100):
                require(service.poll() is None, 'Fresh service exited')
                try:
                    with opener.open(endpoint + '/health/ready', timeout=1) as response:
                        identity = json.load(response)['instanceId']
                    if identity == (root / 'service-state/service-instance.id').read_text(encoding='utf-8-sig').strip():
                        break
                except OSError:
                    pass
                time.sleep(.15)
            else:
                raise RuntimeError('Isolated service did not become ready')
            native = subprocess.Popen([sys.executable, '-B', str(Path(__file__).with_name('desktop.py')), '--cwd', str(driver.parent),
                                       '--', str(driver), str(root), str(app), args.mode], env=environ)
            try:
                end = time.monotonic() + 150
                while not (root / 'private/invitation').exists() and time.monotonic() < end and native.poll() is None:
                    time.sleep(.20)
                require((root / 'private/invitation').exists(), 'No published invitation; see isolated ui.log')
                customer(root, chrome, endpoint)
            finally:
                # The driver owns the guard and performs cleanup if the browser fails.
                result = native.wait(timeout=450)
            require(result == 0, 'Ordinary replay failed; see isolated ui.log')
        finally:
            if service.poll() is None:
                service.terminate()
            service.wait(timeout=15)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for option in ('run', 'app', 'service', 'driver', 'chrome'):
        parser.add_argument('--' + option, type=Path, required=True)
    parser.add_argument('--mode', choices=['candidate', 'baseline'], default='candidate')
    run(parser.parse_args())
