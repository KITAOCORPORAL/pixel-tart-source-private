"""Exercise the candidate field route through installed, headed Chrome.

Read entry links from a local private JSON file; never print them or persist browser
storage in the repository. The test only writes the isolated room named by that file.
"""

import argparse
import hashlib
import json
import re
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write_json(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')


def click_button(page, label):
    page.get_by_role('button', name=label, exact=True).click()


def resize_content(page, width, height):
    cdp = page.context.new_cdp_session(page)
    window = cdp.send('Browser.getWindowForTarget')['windowId']
    cdp.send('Browser.setWindowBounds', {'windowId': window, 'bounds': {'windowState': 'normal'}})
    for attempt in range(3):
        delta = page.evaluate('({width:outerWidth-innerWidth,height:outerHeight-innerHeight})')
        cdp.send('Browser.setWindowBounds', {'windowId': window, 'bounds': {
            'width': width + delta['width'], 'height': height + delta['height']}})
        page.wait_for_timeout(150)
        actual = page.evaluate('({width:innerWidth,height:innerHeight})')
        if abs(actual['width'] - width) <= 1 and abs(actual['height'] - height) <= 1:
            break
    cdp.detach()
    return page.evaluate('''() => ({inner:[innerWidth,innerHeight],outer:[outerWidth,outerHeight],
        screen:[screen.width,screen.height],available:[screen.availWidth,screen.availHeight],
        devicePixelRatio,visualViewportScale:visualViewport?.scale,
        documentScrollWidth:document.documentElement.scrollWidth})''')


def public_state(page):
    return page.evaluate(r'''async () => {
        const prefix=/^\/r\/[0-9a-f]{32}\//.exec(location.pathname)?.[0]||'';
        const identity=JSON.parse(localStorage.getItem('workbench-session'+prefix));
        if(!identity)throw Error('No member identity');
        const response=await fetch('./api/state',{cache:'no-store',headers:{Authorization:'Bearer '+identity.token}});
        if(!response.ok)throw Error('Project state unavailable');
        const book=await response.json();
        return {project:book.project,document:book.document,revision:book.revision,
            owner:book.me.owner,name:book.me.name,order:book.order,blocks:book.blocks,
            pages:book.workbench.pages,details:book.workbench.shotDetails,threads:book.threads};
    }''')


def note_in_saved_state(page, page_id, record_id):
    state = public_state(page)
    resource = next(item for item in state['pages'] if item['id'] == page_id)
    return next(item for item in resource['data']['rows'] if item['id'] == record_id)['cells'].get('notes', '')


def image_metrics(scope):
    return scope.locator('img').evaluate_all('''images => images.map(image=>{
        const box=image.getBoundingClientRect(),style=getComputedStyle(image);
        const scale=Math.min(box.width/image.naturalWidth,box.height/image.naturalHeight);
        return {alt:image.alt,natural:[image.naturalWidth,image.naturalHeight],
            rendered:[box.width,box.height],objectFit:style.objectFit,
            containedPhoto:[image.naturalWidth*scale,image.naturalHeight*scale],
            complete:image.complete,visible:box.width>0&&box.height>0};
    })''')


def route_fragment(page):
    return urlsplit(page.url).fragment


def open_timeline(page):
    if route_fragment(page) == 'timeline' and page.get_by_label('搜索当天通告', exact=True).is_visible():
        return
    navigation = page.locator('#sections')
    if not navigation.is_visible():
        click_button(page, '展开导航')
    navigation.get_by_role('button').filter(has_text=re.compile('当天通告|当天时间表')).click()
    expect(page.get_by_label('搜索当天通告', exact=True)).to_be_visible()


def screenshot(page, output, label, shots):
    page.screenshot(path=str(output / (label + '.png')))
    shots.append({'file': 'media/' + label + '.png', 'sha256': sha(output / (label + '.png')),
                  'route': route_fragment(page), 'scrollY': page.evaluate('scrollY')})


def check_no_page_overflow(page):
    geometry = page.evaluate('''() => ({width:innerWidth,
        document:document.documentElement.scrollWidth,body:document.body.scrollWidth})''')
    assert geometry['document'] <= geometry['width'] + 1, 'Page requires horizontal scrolling'
    return geometry


def open_from_call(page, expected, query_value=None):
    open_timeline(page)
    if query_value is not None:
        page.get_by_label('搜索当天通告', exact=True).fill(query_value)
    row = page.locator('[data-call-id="' + expected['callId'] + '"]')
    expect(row).to_be_visible()
    row.locator('[data-shot-id="' + expected['shotId'] + '"]').click()
    expect(page.locator('[data-field-shot="' + expected['shotId'] + '"]')).to_be_visible()


def open_coat(page, expected):
    page.locator('[data-field-shot]').get_by_role('button', name=expected['itemTitle'], exact=True).click()
    expect(page.locator('[data-field-prop="' + expected['itemId'] + '"]')).to_be_visible()


def open_directory(page, label):
    if not page.locator('#sections').is_visible():
        click_button(page, '展开导航')
    page.locator('#sections').get_by_role('button').filter(has_text=label).click()


def verify_served_files(page, source):
    names = ('workbench.js', 'workbench.css', 'workbench.html', 'workbench-field-details.js',
             'workbench-field-details.css', 'workbench-field-timeline.js')
    records = []
    for name in names:
        digest = page.evaluate('''async name=>{
            const response=await fetch('./'+name,{cache:'no-store'});
            if(!response.ok)throw Error('Candidate resource unavailable');
            const raw=await response.arrayBuffer();
            const hash=new Uint8Array(await crypto.subtle.digest('SHA-256',raw));
            return [...hash].map(value=>value.toString(16).padStart(2,'0')).join('');
        }''', name)
        assert digest == sha(source / 'wwwroot' / name), 'Served candidate differs from the checked source: ' + name
        records.append({'file': name, 'sha256': digest})
    return records


def verify_asset_bytes(page, expected):
    records = []
    for identity in expected['photoIds']:
        record = page.evaluate(r'''async id=>{
            const prefix=/^\/r\/[0-9a-f]{32}\//.exec(location.pathname)?.[0]||'';
            const identity=JSON.parse(localStorage.getItem('workbench-session'+prefix));
            const book=await (await fetch('./api/state',{cache:'no-store',headers:{Authorization:'Bearer '+identity.token}})).json();
            const item=book.blocks.find(record=>record.id===id);
            const response=await fetch('./api/image/'+id,{headers:{Authorization:'Bearer '+identity.token}});
            const raw=await response.arrayBuffer();
            const hash=new Uint8Array(await crypto.subtle.digest('SHA-256',raw));
            return {id,status:response.status,bytes:raw.byteLength,name:item.text,savedSha256:item.hash,
                downloadedSha256:[...hash].map(value=>value.toString(16).padStart(2,'0')).join('')};
        }''', identity)
        assert record['status'] == 200 and record['downloadedSha256'].lower() == record['savedSha256'].lower()
        records.append(record)
    return records


def advanced_checks(owner, member, expected, output, report):
    results = {}
    open_from_call(member, expected, expected['callTitle'])
    open_coat(member, expected)
    notes = member.get_by_label('服化道备注', exact=True)
    original = note_in_saved_state(member, expected['itemPageId'], expected['itemId'])
    saved = '现场路径验收｜成员 B 已核衣领与外套图片，台式机可读'
    notes.fill(saved)
    click_button(member, '保存修改')
    expect(member.locator('#sync')).to_have_text('已保存')
    assert note_in_saved_state(member, expected['itemPageId'], expected['itemId']) == saved
    open_from_call(owner, expected, expected['callTitle'])
    open_coat(owner, expected)
    owner.wait_for_function(r'''expected=>{
        const input=document.querySelector('[aria-label="服化道备注"]');return input?.value===expected;
    }''', arg=saved, timeout=10000)
    screenshot(owner, output, 'owner-member-note-readback', report['screenshots'])
    results['memberSavedOwnerReadback'] = True
    for role, page in (('owner', owner), ('member', member)):
        page.reload(wait_until='domcontentloaded')
        expect(page.get_by_label('服化道备注', exact=True)).to_have_value(saved)
        results[role + 'ReloadReadback'] = True
    member.get_by_label('服化道备注', exact=True).fill(original)
    click_button(member, '保存修改')
    expect(member.locator('#sync')).to_have_text('已保存')
    assert note_in_saved_state(member, expected['itemPageId'], expected['itemId']) == original

    open_directory(owner, re.compile('镜头清单与分镜'))
    cards = owner.locator('[data-shot]')
    target = owner.locator('[data-shot="' + expected['shotId'] + '"]')
    click_button(target, '换序 / 更多')
    owner.locator('#panel').get_by_label('移动到指定镜头后', exact=True).select_option('00000000-0000-0000-0000-000000000000')
    click_button(owner.locator('#panel'), '移动分镜')
    expect(target.locator('.wb-num')).to_have_text('01')
    open_timeline(member)
    member.get_by_label('搜索当天通告', exact=True).fill('01')
    changed = member.locator('[data-call-id="' + expected['callId'] + '"] [data-shot-id="' + expected['shotId'] + '"]')
    expect(changed).to_have_text('01 · ' + expected['shotTitle'], timeout=10000)
    changed.click()
    expect(member.locator('[data-field-shot="' + expected['shotId'] + '"]')).to_be_visible()
    expect(member.locator('#pageHead h1')).to_have_text('01 · ' + expected['shotTitle'])
    screenshot(member, output, 'member-reordered-same-shot', report['screenshots'])
    results['reorderIdentity'] = {'shotId': expected['shotId'], 'before': '06', 'after': '01'}
    click_button(owner.locator('[data-shot="' + expected['shotId'] + '"]'), '换序 / 更多')
    original_order = public_state(owner)['order']
    after = [identity for identity in original_order if identity != expected['shotId']][-1]
    owner.locator('#panel').get_by_label('移动到指定镜头后', exact=True).select_option(after)
    click_button(owner.locator('#panel'), '移动分镜')
    expect(owner.locator('[data-shot="' + expected['shotId'] + '"] .wb-num')).to_have_text('06')
    click_button(member, '返回当天通告')
    member.get_by_label('搜索当天通告', exact=True).fill('06')
    expect(member.locator('[data-call-id="' + expected['callId'] + '"] [data-shot-id="' + expected['shotId'] + '"]')).to_have_text('06 · ' + expected['shotTitle'], timeout=10000)
    results['orderRestored'] = True
    open_from_call(member, expected, expected['callTitle'])
    open_coat(member, expected)
    member.get_by_label('服化道备注', exact=True).fill('')
    click_button(member, '保存修改')
    expect(member.locator('#sync')).to_have_text('已保存')
    assert note_in_saved_state(member, expected['itemPageId'], expected['itemId']) == ''
    results['originalEmptyNoteRestored'] = True

    open_directory(member, re.compile('服化道与道具'))
    empty_record = member.locator('[data-record="' + expected['emptyItemId'] + '"]')
    expect(empty_record).to_be_visible()
    assert empty_record.locator('img').count() == 0
    assert empty_record.locator('.wb-prop-thumb').count() == 0
    screenshot(member, output, 'member-empty-clothing-record', report['screenshots'])
    results['emptyItem'] = {'id': expected['emptyItemId'], 'photoCount': 0,
                            'text': empty_record.inner_text()}

    short_window = resize_content(member, 900, 400)
    open_timeline(member)
    member.get_by_label('搜索当天通告', exact=True).fill('06')
    source = member.locator('[data-call-id="' + expected['callId'] + '"]')
    source.scroll_into_view_if_needed()
    member.mouse.move(700, 350)
    member.mouse.wheel(0, 160)
    member.wait_for_timeout(150)
    before_y = member.evaluate('scrollY')
    assert before_y > 20, 'Source row did not produce nonzero scroll; do not claim it was tested'
    before_query = member.get_by_label('搜索当天通告', exact=True).input_value()
    source.locator('[data-shot-id="' + expected['shotId'] + '"]').click()
    expect(member.locator('[data-field-shot]')).to_be_visible()
    open_coat(member, expected)
    member.go_back(wait_until='domcontentloaded')
    expect(member.locator('[data-field-shot="' + expected['shotId'] + '"]')).to_be_visible()
    member.go_back(wait_until='domcontentloaded')
    expect(member.get_by_label('搜索当天通告', exact=True)).to_have_value(before_query)
    expect(source).to_have_attribute('aria-current', 'true')
    assert abs(member.evaluate('scrollY') - before_y) <= 2
    restored_focus = member.evaluate('document.activeElement?.dataset.fieldFocus||null')
    assert restored_focus == f"call:{expected['callId']}:{expected['shotId']}"
    screenshot(member, output, 'member-short-window-source-return', report['screenshots'])
    results['nonzeroScrollBrowserBack'] = {'window': short_window,
        'beforeScrollY': before_y, 'afterScrollY': member.evaluate('scrollY'),
        'query': before_query, 'focus': restored_focus, 'sourceCallId': expected['callId']}
    return results


def follow_path(page, role, size_name, expected, output, report, capture=False):
    open_timeline(page)
    query = page.get_by_label('搜索当天通告', exact=True)
    source = page.locator('[data-call-id]').filter(has_text=expected['callTitle']).first
    shot_label = f"{expected.get('shotNumber', '06')} · {expected['shotTitle']}"
    searches = {}
    for search in (expected.get('shotNumber', '06'), expected['shotTitle'], expected['callTitle']):
        query.fill(search)
        expect(source).to_be_visible()
        expect(source.locator('[data-shot-id="' + expected['shotId'] + '"]')).to_have_text(shot_label)
        searches[search] = page.locator('[data-call-id]').count()
    query.fill(expected['callTitle'])
    source.scroll_into_view_if_needed()
    before = {'query': query.input_value(), 'scrollY': page.evaluate('scrollY'),
              'callId': source.get_attribute('data-call-id')}
    source_text = source.inner_text()
    assert expected['callStart'] in source_text
    if capture:
        screenshot(page, output, f'{role}-{size_name}-01-call', report['screenshots'])
    source.locator('[data-shot-id="' + expected['shotId'] + '"]').click()
    expect(page.locator('[data-field-shot="' + expected['shotId'] + '"]')).to_be_visible()
    expect(page.locator('#pageHead h1')).to_have_text(shot_label)
    check_no_page_overflow(page)
    shot_text = page.locator('[data-field-shot]').inner_text()
    if capture:
        screenshot(page, output, f'{role}-{size_name}-02-shot', report['screenshots'])
    coat = page.locator('[data-field-shot]').get_by_role('button', name=expected['itemTitle'], exact=True)
    coat.click()
    prop = page.locator('[data-field-prop="' + expected['itemId'] + '"]')
    expect(prop).to_be_visible()
    expect(page.locator('#pageHead h1')).to_have_text(expected['itemTitle'])
    expect(prop.get_by_text('条目配图', exact=True)).to_be_visible()
    check_no_page_overflow(page)
    if capture:
        expect(page.locator('#toast')).not_to_be_visible(timeout=5500)
        screenshot(page, output, f'{role}-{size_name}-03-clothing', report['screenshots'])
    photos = prop.locator('.wb-prop-thumb')
    expect(photos).to_have_count(2)
    for image in photos.locator('img').all():
        expect(image).to_have_js_property('complete', True)
        expect(image).not_to_have_js_property('naturalWidth', 0)
    own_photos = image_metrics(photos)
    assert any(image['natural'][1] > image['natural'][0] for image in own_photos)
    assert any(image['natural'][0] > image['natural'][1] for image in own_photos)
    assert all(image['objectFit'] == 'contain' for image in own_photos)
    notes = page.get_by_label('服化道备注', exact=True)
    original = notes.input_value()
    unsaved = f'现场路径核对｜{role}｜{size_name}｜原位返回仍保留'
    notes.fill(unsaved)
    saved_before = note_in_saved_state(page, expected['itemPageId'], expected['itemId'])
    assert saved_before != unsaved, 'Input unexpectedly saved before explicit save'
    landscape = photos.filter(has=page.locator('img')).locator('img').evaluate_all(
        'images=>images.findIndex(image=>image.naturalWidth>image.naturalHeight)')
    assert landscape >= 0
    trigger = photos.nth(landscape)
    trigger.scroll_into_view_if_needed()
    prop_scroll = page.evaluate('scrollY')
    trigger.click()
    lightbox = page.locator('.wb-prop-lightbox[open]')
    expect(lightbox).to_be_visible()
    expect(lightbox.locator('img')).to_have_js_property('complete', True)
    zoom = image_metrics(lightbox)[0]
    assert zoom['natural'] == own_photos[landscape]['natural'] and zoom['objectFit'] == 'contain'
    if capture:
        screenshot(page, output, f'{role}-{size_name}-04-original', report['screenshots'])
    lightbox.locator('img').click()
    expect(lightbox).to_be_visible()
    bounds = lightbox.bounding_box()
    page.mouse.click(bounds['x'] + 3, bounds['y'] + 3)
    expect(lightbox).to_have_count(0)
    expect(notes).to_have_value(unsaved)
    assert abs(page.evaluate('scrollY') - prop_scroll) <= 2
    trigger.click()
    expect(page.locator('.wb-prop-lightbox[open]')).to_be_visible()
    page.keyboard.press('Escape')
    expect(page.locator('.wb-prop-lightbox[open]')).to_have_count(0)
    expect(notes).to_have_value(unsaved)
    if capture:
        screenshot(page, output, f'{role}-{size_name}-05-clothing-return', report['screenshots'])
    click_button(page, '返回分镜')
    expect(page.locator('[data-field-shot="' + expected['shotId'] + '"]')).to_be_visible()
    clothing_focus = page.evaluate('document.activeElement?.dataset.fieldFocus||null')
    assert clothing_focus == f"prop:{expected['itemPageId']}:{expected['itemId']}"
    if capture:
        screenshot(page, output, f'{role}-{size_name}-06-shot-return', report['screenshots'])
    click_button(page, '返回当天通告')
    expect(query).to_have_value(before['query'])
    restored = page.locator('[data-call-id="' + before['callId'] + '"]')
    expect(restored).to_have_attribute('aria-current', 'true')
    assert abs(page.evaluate('scrollY') - before['scrollY']) <= 2
    source_focus = page.evaluate('document.activeElement?.dataset.fieldFocus||null')
    assert source_focus == f"call:{before['callId']}:{expected['shotId']}", 'Return lost the original shot link keyboard focus'
    if capture:
        screenshot(page, output, f'{role}-{size_name}-07-call-return', report['screenshots'])
    restored.locator('[data-shot-id="' + expected['shotId'] + '"]').click()
    page.locator('[data-field-shot]').get_by_role('button', name=expected['itemTitle'], exact=True).click()
    expect(notes).to_have_value(unsaved)
    assert note_in_saved_state(page, expected['itemPageId'], expected['itemId']) == saved_before
    notes.fill(original)
    click_button(page, '保存修改')
    expect(page.locator('#sync')).to_have_text('已保存')
    click_button(page, '返回分镜')
    click_button(page, '返回当天通告')
    return {'role': role, 'size': size_name, 'searches': searches, 'source': before,
            'shotId': expected['shotId'], 'shotLabel': shot_label, 'shotContent': shot_text,
            'photos': own_photos, 'zoom': zoom, 'notesPreservedUnsaved': True,
            'imageClickKeepsOpen': True, 'blankCloses': True, 'escapeCloses': True,
            'returnedToSource': True, 'restoredQuery': query.input_value(),
            'scrollRestored': True, 'restoredFocus': source_focus, 'restoredClothingFocus': clothing_focus,
            'pageGeometry': check_no_page_overflow(page)}


def run(args):
    private = Path(args.private).resolve(strict=True)
    config = json.loads(private.read_text(encoding='utf-8-sig'))
    expected = config['expected']
    destination = Path(args.output).resolve()
    media = destination / 'media'
    media.mkdir(parents=True, exist_ok=True)
    report = {'startedUtc': datetime.now(timezone.utc).isoformat(), 'status': 'RUNNING',
              'physicalDevices': ['Company desktop A'], 'physicalLaptopB': 'NOT_TESTED',
              'browserKind': 'Installed Chrome, headed, fresh isolated browser contexts',
              'certificateValidation': 'default', 'project': expected['projectId'],
              'document': expected['documentId'], 'screenshots': [], 'paths': [], 'windows': [],
              'pageErrors': []}
    stage = 'browser launch'
    try:
        with sync_playwright() as playwright:
            launch = {'executable_path': config.get('browser', r'C:\Program Files\Google\Chrome\Application\chrome.exe'),
                      'headless': False, 'args': ['--no-first-run', '--no-default-browser-check', '--no-proxy-server']}
            if config.get('spki'):
                launch['args'].append('--ignore-certificate-errors-spki-list=' + config['spki'])
                report['certificateValidation'] = 'isolated candidate certificate SPKI pin'
            browser = playwright.chromium.launch(**launch)
            report['browserVersion'] = browser.version
            scopes = []
            for role in ('owner', 'member'):
                stage = role + ' normal entry'
                context = browser.new_context(no_viewport=True)
                page = context.new_page()
                page.on('pageerror', lambda error: report['pageErrors'].append(type(error).__name__))
                page.goto(config[role + 'Url'], wait_until='domcontentloaded')
                expect(page.locator('#work')).to_be_visible(timeout=20000)
                actual = public_state(page)
                assert actual['project'] == expected['projectId'] and actual['document'] == expected['documentId']
                assert actual['owner'] == (role == 'owner')
                report.setdefault('identities', []).append({'role': role, 'name': actual['name'], 'revision': actual['revision']})
                source = Path(__file__).resolve().parent
                report.setdefault('servedSource', {})[role] = verify_served_files(page, source)
                report.setdefault('imageBytes', {})[role] = verify_asset_bytes(page, expected)
                scopes.append((role, context, page))
                for size_name, width, height in [('wide', 1600, 950), ('narrow', 900, 840)]:
                    stage = role + ' ' + size_name + ' route'
                    report['windows'].append({'role': role, 'size': size_name, **resize_content(page, width, height)})
                    report['paths'].append(follow_path(page, role, size_name, expected, media, report,
                                                       capture=role == 'owner' or size_name == 'narrow'))
            stage = 'owner and member sync and reorder'
            report['advanced'] = advanced_checks(scopes[0][2], scopes[1][2], expected, media, report)
            assert report['pageErrors'] == []
            report['status'] = 'PASS'
            for role, context, page in scopes:
                context.close()
            browser.close()
    except Exception as error:
        report['status'] = 'FAIL'
        report['failedStage'] = stage
        report['failureType'] = type(error).__name__
        Path(args.private_log).write_text(str(error), encoding='utf-8')
        print('FAIL at ' + stage + ' (' + type(error).__name__ + ')', flush=True)
    finally:
        write_json(destination / 'FIELD_ROUTE_BROWSER.json', report)
    if report['status'] != 'PASS':
        raise SystemExit(1)
    print('PASS: ordinary owner/member field route at wide and narrow window widths.', flush=True)


if __name__ == '__main__':
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--private', required=True)
    cli.add_argument('--output', required=True)
    cli.add_argument('--private-log', required=True)
    run(cli.parse_args())
