"""Read both existing invitations at the backend, bridge, HTTPS and ordinary browser.

The operator supplies private file paths. The report contains business identifiers,
image hashes and status codes, but never a URL, credential, title, name or address.
"""
import argparse
import ctypes
from ctypes import wintypes
import os
from contextlib import closing
from datetime import datetime, timedelta, timezone
import hashlib
import http.client
import json
from pathlib import Path
import sqlite3
import sys
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright

from trusted_phone import config_from, http_get, read_link, trusted_origin


def require(value, message):
    if not value:
        raise ValueError(message)


def state_on_disk(database, booking_id):
    with closing(sqlite3.connect(database.resolve(strict=True).as_uri() + '?mode=ro', uri=True)) as db:
        record, = db.execute('SELECT StartAtUtc, EndAtUtc, TimeZoneId, Revision FROM ShootBookings WHERE Id = ? COLLATE NOCASE', (booking_id,))
    start, end, zone, revision = record
    require(zone in ('Asia/Shanghai', 'China Standard Time'), 'Unexpected original booking time zone')
    local = timezone(timedelta(hours=8))
    return {'start': datetime.fromisoformat(start).astimezone(local).isoformat(timespec='minutes'),
            'end': datetime.fromisoformat(end).astimezone(local).isoformat(timespec='minutes'), 'revision': revision}


def layer(name, cfg, origin, sel, booking, choices):
    def get(kind, path, token=None):
        if name == 'trustedHttps':
            url = urlsplit(origin)
            connection = http.client.HTTPSConnection(url.hostname, url.port, timeout=8)
        else:
            port = cfg[kind + 'Port'] if name == 'backend' else cfg['listenPort']
            connection = http.client.HTTPConnection('127.0.0.1', port, timeout=8)
        return http_get(connection, path, token, limit=16 * 1024 * 1024)

    require(get('selection', sel['page'])[0] == get('schedule', booking['page'])[0] == 200,
            name + ': customer page shells unavailable')
    sbase = '/v1/client/selection/' + sel['id']
    status, data = get('selection', sbase, sel['token'])
    require(status == 200, name + ': selection invitation rejected')
    album = json.loads(data)
    proof = album['confirmation']
    require(album['project']['publicId'] == sel['id'] and proof['projectId'] == album['project']['id'] and
            album['isLocked'] is True and proof['isLocked'] is True and
            proof['revision'] == album['project']['revision'] == 5 and
            proof['selectionVersion'] == album['project']['selectionVersion'] == 1, name + ': unexpected locked album')
    require(len(proof['items']) == len(choices) and {i['imageId']: i['selected'] for i in proof['items']} == choices,
            name + ': original confirmed items differ')
    status, data = get('selection', sbase + '/assets', sel['token'])
    require(status == 200, name + ': assets unavailable')
    items = json.loads(data)['items']
    require(len(items) == len(choices) and {i['selectionAssetId']: i['selected'] for i in items} == choices,
            name + ': original image choices differ')
    previews = {}
    for item in items:
        asset = item['selectionAssetId']
        preview = sbase + '/assets/' + asset + '/preview'
        require(item['previewUrl'] == preview, name + ': unexpected preview path')
        status, data = get('selection', preview, sel['token'])
        require(status == 200 and data.startswith(b'\xff\xd8'), name + ': original preview missing')
        previews[asset] = hashlib.sha256(data).hexdigest()

    statuses = {}
    for role, path in [('session', '/v1/schedule/session'), ('booking', '/v1/schedule/bookings/' + booking['id'])]:
        code, data = get('schedule', path, booking['token'])
        value = json.loads(data)
        statuses[role] = {'http': code}
        if code != 200:
            require(code == 401 and value.get('code') == 'DeviceExpired', name + ': unexpected calendar response')
            statuses[role]['error'] = 'DeviceExpired'
        elif role == 'booking':
            require(value['id'].lower() == booking['id'], name + ': unexpected booking')
            statuses[role].update(revision=value['revision'], start=value['startAtUtc'], end=value['endAtUtc'])
    require(statuses['session']['http'] == statuses['booking']['http'], name + ': inconsistent calendar session')
    return {'selection': {'http': 200, 'locked': True, 'albumId': proof['projectId'], 'version': 1, 'revision': 5,
                          'confirmedAtUtc': proof['confirmedAtUtc'], 'choices': choices, 'jpegSha256': previews},
            'schedule': statuses}


def private_window_check():
    """Bind a headed run to the QA desktop and a visible window owned by this Chrome."""
    user32 = ctypes.WinDLL('user32', use_last_error=True)
    kernel32 = ctypes.WinDLL('kernel32', use_last_error=True)
    user32.GetThreadDesktop.argtypes = [wintypes.DWORD]
    user32.GetThreadDesktop.restype = wintypes.HANDLE
    user32.GetUserObjectInformationW.argtypes = [wintypes.HANDLE, ctypes.c_int, wintypes.LPVOID, wintypes.DWORD, ctypes.POINTER(wintypes.DWORD)]
    user32.OpenInputDesktop.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
    user32.OpenInputDesktop.restype = wintypes.HANDLE
    user32.CloseDesktop.argtypes = [wintypes.HANDLE]
    user32.GetWindowThreadProcessId.argtypes = [wintypes.HWND, ctypes.POINTER(wintypes.DWORD)]
    user32.GetClassNameW.argtypes = [wintypes.HWND, wintypes.LPWSTR, ctypes.c_int]
    user32.IsWindowVisible.argtypes = [wintypes.HWND]
    visitor = ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    user32.EnumDesktopWindows.argtypes = [wintypes.HANDLE, visitor, wintypes.LPARAM]

    def name(handle):
        buf, size = ctypes.create_unicode_buffer(256), wintypes.DWORD()
        require(handle and user32.GetUserObjectInformationW(handle, 2, buf, ctypes.sizeof(buf), ctypes.byref(size)), 'desktop identity unavailable')
        return buf.value

    desktop = user32.GetThreadDesktop(kernel32.GetCurrentThreadId())
    private_name = name(desktop)
    require(private_name.startswith('KitaoQA_') and private_name == os.environ.get('KITAO_QA_CREATED_DESKTOP'), 'headed run requires the private QA desktop launcher')
    input_desktop = user32.OpenInputDesktop(0, False, 1)
    try:
        require(name(input_desktop) != private_name, 'desktop is visible to the operator')
    finally:
        if input_desktop:
            user32.CloseDesktop(input_desktop)

    def assert_window(pid):
        observed = False

        @visitor
        def check(hwnd, unused):
            nonlocal observed
            owner, klass = wintypes.DWORD(), ctypes.create_unicode_buffer(128)
            user32.GetWindowThreadProcessId(hwnd, ctypes.byref(owner))
            if owner.value == pid and user32.IsWindowVisible(hwnd):
                user32.GetClassNameW(hwnd, klass, len(klass))
                observed |= klass.value == 'Chrome_WidgetWin_1'
            return True

        require(user32.EnumDesktopWindows(desktop, check, 0) and observed, 'visible browser window missing from private desktop')

    return assert_window


def ordinary_browser(chrome, urls, api, appointment, *, headed=False):
    result = {}
    check_window = private_window_check() if headed else None
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=str(chrome), headless=not headed,
                                     args=['--no-proxy-server', '--disable-background-networking'])
        try:
            if headed:
                session = browser.new_browser_cdp_session()
                processes = session.send('SystemInfo.getProcessInfo')['processInfo']
                browser_pid, = [p['id'] for p in processes if p['type'] == 'browser']
                session.detach()
            for kind, original in urls.items():
                context = browser.new_context(viewport={'width': 1152, 'height': 820}, service_workers='block')
                try:
                    page = context.new_page()
                    page.set_default_timeout(20000)
                    origin = urlsplit(original)
                    require(origin.scheme == 'https' or (origin.scheme == 'http' and origin.hostname == '127.0.0.1'),
                            'Unexpected browser origin')
                    requests = {'reads': 0, 'blockedWrites': 0}

                    def readonly(route):
                        req = route.request
                        if req.method not in ('GET', 'HEAD'):
                            requests['blockedWrites'] += 1
                            route.abort()
                        elif (urlsplit(req.url).scheme, urlsplit(req.url).netloc) != (origin.scheme, origin.netloc):
                            route.abort()
                        else:
                            requests['reads'] += 1
                            route.continue_()

                    context.route('**/*', readonly)
                    response = page.goto(original, wait_until='domcontentloaded')
                    require(response and response.status == 200, kind + ': browser could not load original page')
                    if kind == 'selection':
                        expect(page.locator('#receipt')).to_be_visible()
                        expect(page.locator('#receipt')).to_contain_text('v1 / r5')
                        expect(page.locator('#status')).to_contain_text('确认并锁定')
                        expect(page.locator('#confirm')).to_be_disabled()
                        page.wait_for_function("[...document.querySelectorAll('article.card img')].filter(i => i.complete && i.naturalWidth > 0).length === 2")
                        cards = page.locator('article.card input[type=checkbox]').evaluate_all(
                            'els => els.map(e => ({ id: e.dataset.assetId, checked: e.checked, disabled: e.disabled }))')
                        require(len(cards) == 2 and {c['id']: c['checked'] for c in cards} == api['selection']['choices'] and
                                all(c['disabled'] for c in cards), 'browser: wrong or unlocked selection')
                        result[kind] = {'pageHttp': 200, 'visibleReceipt': 'v1 / r5', 'locked': True,
                                        'decodedPictures': len(cards), 'checkedPictures': sum(c['checked'] for c in cards)}
                    elif api['schedule']['booking']['http'] == 401:
                        expect(page.locator('#message')).to_have_text('手机档期授权已过期，请重新授权。')
                        expect(page.locator('#detail')).to_be_hidden()
                        result[kind] = {'pageHttp': 200, 'businessHttp': 401, 'message': page.locator('#message').inner_text(),
                                        'bookingDetailsVisible': False}
                    else:
                        expect(page.locator('#detail')).to_be_visible()
                        expect(page.locator('#version')).to_contain_text('v' + str(appointment['revision']))
                        for field in ('start', 'end'):
                            expect(page.locator('#' + field)).to_have_value(appointment[field][:16])
                        result[kind] = {'pageHttp': 200, 'businessHttp': 200, 'bookingDetailsVisible': True, **appointment}
                    require(requests['blockedWrites'] == 0, kind + ': unexpected business mutation attempted')
                    result[kind]['requests'] = requests
                    if check_window:
                        check_window(browser_pid)
                        result[kind]['visibleWindowOnPrivateDesktop'] = True
                finally:
                    context.close()
            result['browserVersion'] = browser.version
            result['browserMode'] = 'headed' if headed else 'headless'
            result['profile'] = 'temporary Playwright browser profile, fresh non-persistent context per page'
        finally:
            browser.close()
    return result


def main(args):
    cfg = config_from(args.config)
    origin = trusted_origin(cfg, True)
    verified = args.config.parent / 'verified-links'
    urls, invites = {}, {}
    for kind in ('selection', 'schedule'):
        original = read_link(cfg[kind + 'InviteFile'], kind)
        link_file = verified / (kind + '.txt')
        urls[kind] = link_file.read_text(encoding='utf-8-sig').strip()
        require(urls[kind] == origin + original['suffix'] and read_link(link_file, kind) == original,
                kind + ': original invitation changed')
        invites[kind] = original
    receipt = json.loads(args.confirmation.read_bytes())
    choices = receipt['clientImageChoices']
    require(len(choices) == 2 and sum(choices.values()) == 1, 'expected original single confirmation')
    appointment = state_on_disk(args.database, invites['schedule']['id'])
    require(appointment == {'start': '2026-12-02T14:15+08:00', 'end': '2026-12-02T15:00+08:00', 'revision': 2},
            'original stored appointment changed')
    states = {name: layer(name, cfg, origin, invites['selection'], invites['schedule'], choices)
              for name in ('backend', 'loopbackBridge', 'trustedHttps')}
    require(states['backend'] == states['loopbackBridge'] == states['trustedHttps'] and
            receipt['albumId'] == states['backend']['selection']['albumId'], 'business identity differs by layer')
    displayed = ordinary_browser(args.chrome, urls, states['trustedHttps'], appointment, headed=args.headed)
    require(layer('backend', cfg, origin, invites['selection'], invites['schedule'], choices) == states['backend'] and
            state_on_disk(args.database, invites['schedule']['id']) == appointment, 'original business data changed')
    result = {'checkedUtc': datetime.now(timezone.utc).isoformat(timespec='seconds'), 'source': 'original invitations, isolated desktop Chrome contexts',
              'layers': states, 'browser': displayed, 'preservedBookingOnDisk': appointment, 'unchangedAfterRead': True}
    with args.output.open('x', encoding='utf-8') as out:
        json.dump(result, out, ensure_ascii=False, indent=2)
        out.write('\n')
    print('Verified both original page responses and stored business records.')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--headed', action='store_true', help='use a visible installed Chrome window on a separate Windows QA desktop')
    for field in ('config', 'database', 'confirmation', 'chrome', 'output'):
        parser.add_argument('--' + field, type=Path, required=True)
    try:
        main(parser.parse_args())
    except Exception as error:
        # Browser diagnostics can include the complete navigation URL. Never print it.
        label = 'verification did not complete (' + type(error).__name__ + ')'
        if isinstance(error, ValueError) and len(str(error)) < 100 and not any(c in str(error) for c in '/#='):
            label = str(error)
        sys.exit(label)
