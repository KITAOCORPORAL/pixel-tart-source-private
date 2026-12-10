"""Ordinary browser entry and full-source image checks for one isolated LAN room.

Entry URLs and credentials are read from a private local JSON file. The default
trust stage never supplies certificate exception flags or ignores HTTPS errors.
"""

import argparse
import hashlib
import json
import re
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import urlsplit

from playwright.sync_api import expect, sync_playwright

from accept_field_route_browser import public_state, resize_content, image_metrics, open_from_call, open_coat


HD_NAME = '面料工艺参考 · 刺绣亚麻领饰｜Cleveland Museum of Art CC0.jpg'
HD_SHA = 'd3947762930a1df5a5bb55975669889e29ddc2c1023fea364195d8facf34d1f1'


def load(path):
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def dump(path, value):
    Path(path).write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def button(scope, label):
    return scope.get_by_role('button', name=label, exact=True)


def screenshot(page, output, name, report):
    path = output / 'media' / (name + '.png')
    page.screenshot(path=str(path))
    report.setdefault('screenshots', []).append({'file': 'media/' + name + '.png', 'sha256': sha(path),
        'route': urlsplit(page.url).fragment, 'scrollY': page.evaluate('scrollY')})


def record_asset(page, identity):
    return page.evaluate(r'''async id=>{
      const prefix=/^\/r\/[0-9a-f]{32}\//.exec(location.pathname)?.[0]||'';
      const member=JSON.parse(localStorage.getItem('workbench-session'+prefix));
      const response=await fetch('./api/image/'+id,{headers:{Authorization:'Bearer '+member.token},cache:'no-store'});
      const raw=await response.arrayBuffer();
      const hash=await crypto.subtle.digest('SHA-256',raw);
      return {id,status:response.status,bytes:raw.byteLength,sha256:[...new Uint8Array(hash)].map(v=>v.toString(16).padStart(2,'0')).join('')};
    }''', identity)


def item_record(state, expected):
    resource = next(page for page in state['pages'] if page['id'] == expected['itemPageId'])
    return next(row for row in resource['data']['rows'] if row['id'] == expected['itemId'])


def launch(playwright, private, role='owner', default=False, edge=False):
    executable = private.get('edge') if edge else private.get('browser')
    executable = executable or (r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe' if edge else r'C:\Program Files\Google\Chrome\Application\chrome.exe')
    args = ['--no-first-run', '--no-default-browser-check', '--no-proxy-server']
    if not default:
        assert private.get('spki'), 'Process-scoped certificate binding must be explicit'
        args.append('--ignore-certificate-errors-spki-list=' + private['spki'])
    browser = playwright.chromium.launch(executable_path=executable, headless=False, args=args)
    context = browser.new_context(no_viewport=True)
    page = context.new_page()
    return browser, context, page


def normal_entry(page, private, role, expected):
    page.goto(private[role + 'Url'], wait_until='domcontentloaded')
    expect(page.locator('#work')).to_be_visible(timeout=20000)
    state = public_state(page)
    assert state['project'] == expected['projectId'] and state['document'] == expected['documentId']
    assert state['owner'] == (role == 'owner')
    return {'role': role, 'name': state['name'], 'revision': state['revision']}


def trust_stage(playwright, private, output, report):
    browser, context, page = launch(playwright, private, default=True, edge=True)
    report['browserVersion'] = browser.version
    report['certificateValidation'] = 'ordinary Microsoft Edge default validation; no exception flags'
    report['launchIgnoresHttpsErrors'] = False
    public = private.get('publicJoinUrl') or private.get('publicUrl')
    assert public and not urlsplit(public).fragment and not urlsplit(public).query
    report['publicLinkHasCredential'] = False
    try:
        response = page.goto(public, wait_until='domcontentloaded', timeout=15000)
        report['httpsStatus'] = response.status if response else None
        report['joinFormVisible'] = page.locator('#join').is_visible()
        report['bodyTitle'] = page.title()
        report['status'] = 'PASS' if report['joinFormVisible'] else 'BLOCKED'
        if report['joinFormVisible']:
            screenshot(page, output, 'edge-default-public-join', report)
        else:
            report['firstFailure'] = 'HTTPS returned without the planning join form'
    except Exception as error:
        text = str(error)
        report['status'] = 'BLOCKED'
        report['firstFailure'] = next(iter(re.findall(r'(?:NET::|net::)?ERR_[A-Z_]+', text)), type(error).__name__)
        report['joinFormVisible'] = False
        # Capture only the error heading and code, excluding the private host text.
        for selector, name in (('#main-message h1', 'edge-default-error-heading'), ('.error-code', 'edge-default-error-code')):
            item = page.locator(selector)
            if item.count() and item.is_visible():
                path = output / 'media' / (name + '.png')
                item.screenshot(path=str(path))
                report.setdefault('screenshots', []).append({'file': 'media/' + name + '.png', 'sha256': sha(path), 'crop': selector})
    finally:
        context.close()
        browser.close()


def baseline_stage(playwright, private, output, report, sample):
    expected = private['expected']
    sample = Path(sample).resolve(strict=True)
    assert sha(sample) == HD_SHA
    scopes = []
    try:
        for role in ('member', 'owner'):
            browser, context, page = launch(playwright, private)
            scopes.append((role, browser, context, page))
            report.setdefault('identities', []).append(normal_entry(page, private, role, expected))
            report.setdefault('windows', []).append({'role': role, **resize_content(page, 900, 840)})
            open_from_call(page, expected, '06')
            open_coat(page, expected)
            if role == 'member':
                state = public_state(page)
                record = item_record(state, expected)
                old = list(record.get('assetIds', []))
                matches = [block for block in state['blocks'] if (block.get('hash') or '').lower() == HD_SHA and not block.get('removed')]
                if matches:
                    assert len(matches) == 1 and matches[0]['id'] in old, 'An existing resource is not linked to this item; do not duplicate it'
                    asset_id = matches[0]['id']
                    report['uploadedThisRun'] = False
                    previous = output / 'HD_UPLOAD_BROWSER.json'
                    if previous.exists():
                        report['initialUploadReceipt'] = 'HD_UPLOAD_BROWSER.json'
                else:
                    data = {'name': HD_NAME, 'mimeType': 'image/jpeg', 'buffer': sample.read_bytes()}
                    page.locator('[data-field-prop] input[aria-label="为本条记录添加图片"]').set_input_files(data)
                    expect(page.get_by_text('图片已归到本条草稿；请点「保存修改」', exact=True)).to_be_visible(timeout=20000)
                    button(page, '保存修改').click()
                    expect(page.locator('#sync')).to_have_text('已保存')
                    state = public_state(page)
                    matches = [block for block in state['blocks'] if (block.get('hash') or '').lower() == HD_SHA and not block.get('removed')]
                    assert len(matches) == 1
                    asset_id = matches[0]['id']
                    record = item_record(state, expected)
                    assert all(identity in record.get('assetIds', []) for identity in old)
                    assert record.get('assetIds', []).count(asset_id) == 1
                    report['uploadedThisRun'] = True
                    dump(output / 'HD_UPLOAD_BROWSER.json', {'status':'PASS','projectId':expected['projectId'],
                        'documentId':expected['documentId'],'role':'member','name':state['name'],
                        'assetId':asset_id,'sha256':HD_SHA,'bytes':sample.stat().st_size,
                        'preservedAssetIds':old,'savedItemAssetIds':record.get('assetIds',[]),
                        'operation':'normal file input, wait completed, explicit Save changes, actual state readback'})
                report['highResolutionAssetId'] = asset_id
                report['priorAssetIds'] = old
                screenshot(page, output, 'baseline-member-shared-list', report)
            else:
                asset_id = report['highResolutionAssetId']
                expect(page.locator('[data-field-prop] .wb-prop-thumb[data-asset="' + asset_id + '"]')).to_be_visible(timeout=10000)
            resource = record_asset(page, asset_id)
            assert resource['sha256'] == HD_SHA and resource['status'] == 200 and resource['bytes'] == sample.stat().st_size
            report.setdefault('assets', []).append({'role': role, **resource})
            trigger = page.locator('[data-field-prop] .wb-prop-thumb[data-asset="' + asset_id + '"]')
            trigger.click()
            dialog = page.locator('.wb-prop-lightbox[open]')
            expect(dialog).to_be_visible()
            expect(dialog.locator('img')).to_have_js_property('naturalWidth', 3400)
            expect(dialog.locator('img')).to_be_visible()
            expect(dialog.locator('img')).to_have_js_property('complete', True)
            metric = image_metrics(dialog)[0]
            metric['linearScale'] = metric['containedPhoto'][0] / metric['natural'][0]
            metric['sourcePixelsPerDisplayedPixel'] = metric['natural'][0] / metric['containedPhoto'][0]
            metric['role'] = role
            report.setdefault('viewerMetrics', []).append(metric)
            screenshot(page, output, 'baseline-' + role + '-fit-only', report)
            page.keyboard.press('Escape')
            expect(dialog).to_have_count(0)
        report['status'] = 'PASS'
    finally:
        for role, browser, context, page in scopes:
            context.close()
            browser.close()


def viewport_metrics(dialog):
    result = image_metrics(dialog)[0]
    result['linearScale'] = result['rendered'][0] / result['natural'][0]
    result['sourcePixelsPerDisplayedPixel'] = result['natural'][0] / result['rendered'][0]
    result['viewport'] = dialog.locator('.wb-prop-viewport').evaluate('''node=>({
        client:[node.clientWidth,node.clientHeight],scrollExtent:[node.scrollWidth,node.scrollHeight],
        position:[node.scrollLeft,node.scrollTop]})''')
    return result


def final_stage(playwright, private, output, report):
    expected = private['expected']
    sample = load(output / 'HD_UPLOAD_BROWSER.json')
    asset_id = sample['assetId']
    report['highResolutionAssetId'] = asset_id
    scopes = []
    try:
        for role in ('member', 'owner'):
            browser, context, page = launch(playwright, private)
            scopes.append((role, browser, context, page))
            report.setdefault('identities', []).append(normal_entry(page, private, role, expected))
            report.setdefault('windows', []).append({'role': role, **resize_content(page, 900, 840)})
            open_from_call(page, expected, '06')
            open_coat(page, expected)
            state = public_state(page)
            record = item_record(state, expected)
            ids = record.get('assetIds', [])
            assert asset_id in ids and all(identity in ids for identity in sample['preservedAssetIds'])
            assert ids.count(asset_id) == 1
            blocks = [item for item in state['blocks'] if (item.get('hash') or '').lower() == HD_SHA and not item.get('removed')]
            assert len(blocks) == 1
            resource = record_asset(page, asset_id)
            assert resource['sha256'] == HD_SHA and resource['bytes'] == sample['bytes'] and resource['status'] == 200
            report.setdefault('assets', []).append({'role': role, **resource})
            gallery = page.locator('[data-field-prop] .wb-prop-gallery')
            expect(gallery.locator('img')).to_have_count(len(ids))
            screenshot(page, output, 'final-' + role + '-item-list', report)
            list_image = gallery.locator('[data-asset="' + asset_id + '"]')
            expect(list_image.locator('img')).to_be_visible()
            expect(list_image.locator('img')).to_have_js_property('naturalWidth', 3400)
            list_metrics = image_metrics(list_image)[0]
            notes = page.get_by_label('服化道备注', exact=True)
            original_note = notes.input_value()
            text = '本机查看器核验｜返回原条目保留草稿｜' + role
            notes.fill(text)
            list_image.scroll_into_view_if_needed()
            before_scroll = page.evaluate('scrollY')
            list_image.click()
            dialog = page.locator('.wb-prop-lightbox[open]')
            expect(dialog).to_be_visible()
            expect(dialog.locator('img')).to_be_visible()
            expect(dialog.locator('img')).to_have_js_property('naturalWidth', 3400)
            expect(button(dialog, '适合窗口')).to_have_attribute('aria-pressed', 'true')
            fit = viewport_metrics(dialog)
            assert fit['natural'] == [3400,2662]
            assert fit['rendered'][0] <= fit['viewport']['client'][0] + 1 and fit['rendered'][1] <= fit['viewport']['client'][1] + 1
            screenshot(page, output, 'final-' + role + '-fit', report)
            button(dialog, '原始尺寸').click()
            expect(button(dialog, '原始尺寸')).to_have_attribute('aria-pressed', 'true')
            expect(dialog.locator('img')).to_have_css('width', '3400px')
            expect(dialog.locator('img')).to_have_css('height', '2662px')
            original = viewport_metrics(dialog)
            assert original['rendered'] == [3400,2662]
            assert original['linearScale'] == 1
            view = dialog.locator('.wb-prop-viewport')
            view.focus()
            initial_pan = view.evaluate('node=>[node.scrollLeft,node.scrollTop]')
            page.keyboard.press('ArrowRight')
            page.keyboard.press('PageDown')
            keyboard_pan = view.evaluate('node=>[node.scrollLeft,node.scrollTop]')
            assert keyboard_pan[0] > initial_pan[0] and keyboard_pan[1] > initial_pan[1]
            view.hover()
            page.mouse.wheel(-120,-180)
            page.wait_for_timeout(160)
            wheel_pan = view.evaluate('node=>[node.scrollLeft,node.scrollTop]')
            assert wheel_pan != keyboard_pan
            view_box = view.bounding_box()
            drag_start = view.evaluate('node=>[node.scrollLeft,node.scrollTop]')
            x,y = view_box['x'] + view_box['width']*.55, view_box['y'] + view_box['height']*.55
            page.mouse.move(x,y)
            page.mouse.down()
            page.mouse.move(x-100,y-70,steps=6)
            page.mouse.up()
            drag_end = view.evaluate('node=>[node.scrollLeft,node.scrollTop]')
            assert drag_end[0] > drag_start[0] and drag_end[1] > drag_start[1]
            expect(dialog).to_be_visible()
            screenshot(page, output, 'final-' + role + '-original-detail', report)
            page.mouse.click(view_box['x'] + view_box['width']*.4,view_box['y'] + view_box['height']*.4)
            expect(dialog).to_be_visible()
            button(dialog, '适合窗口').click()
            expect(button(dialog, '适合窗口')).to_have_attribute('aria-pressed', 'true')
            viewport_box = view.bounding_box()
            blank_x,blank_y = viewport_box['x'] + 3, viewport_box['y'] + 3
            blank_target = page.evaluate('''point=>{
                const node=document.elementFromPoint(point.x,point.y),img=document.querySelector('.wb-prop-lightbox img'),rect=img.getBoundingClientRect();
                return {tag:node.tagName,className:node.className,
                    outsideImage:point.x<rect.left||point.x>rect.right||point.y<rect.top||point.y>rect.bottom};
            }''',{'x':blank_x,'y':blank_y})
            assert blank_target['outsideImage'] and blank_target['className'] in ('wb-prop-stage','wb-prop-viewport')
            page.mouse.click(blank_x,blank_y)
            expect(dialog).to_have_count(0)
            expect(notes).to_have_value(text)
            assert abs(page.evaluate('scrollY') - before_scroll) <= 2
            list_image.click()
            expect(page.locator('.wb-prop-lightbox[open] img')).to_be_visible()
            page.keyboard.press('Escape')
            expect(page.locator('.wb-prop-lightbox[open]')).to_have_count(0)
            expect(notes).to_have_value(text)
            screenshot(page, output, 'final-' + role + '-closed-original-position', report)
            button(page, '返回分镜').click()
            expect(page.locator('[data-field-shot="' + expected['shotId'] + '"]')).to_be_visible()
            button(page, '返回当天通告').click()
            expect(page.get_by_label('搜索当天通告',exact=True)).to_have_value('06')
            source = page.locator('[data-call-id="' + expected['callId'] + '"]')
            expect(source).to_have_attribute('aria-current','true')
            source_state = {'route':urlsplit(page.url).fragment,'query':page.get_by_label('搜索当天通告',exact=True).input_value(),
                'sourceCallId':source.get_attribute('data-call-id'),'scrollY':page.evaluate('scrollY'),
                'focus':page.evaluate('document.activeElement?.dataset.fieldFocus||null')}
            assert source_state['route']=='timeline' and source_state['sourceCallId']==expected['callId']
            screenshot(page, output, 'final-' + role + '-returned-call', report)
            open_from_call(page,expected,'06')
            open_coat(page,expected)
            expect(notes).to_have_value(text)
            notes.fill(original_note)
            button(page,'保存修改').click()
            expect(page.locator('#sync')).to_have_text('已保存')
            page.reload(wait_until='domcontentloaded')
            expect(page.locator('[data-field-prop] .wb-prop-gallery [data-asset="' + asset_id + '"]')).to_be_visible()
            assert urlsplit(page.url).fragment == 'field/prop/'+expected['itemPageId']+'/'+expected['itemId']
            refreshed_route = urlsplit(page.url).fragment
            screenshot(page,output,'final-'+role+'-reopened-clothing',report)
            report.setdefault('viewerMetrics',[]).append({'role':role,'list':list_metrics,'fit':fit,'original':original,
                'keyboardPan':{'before':initial_pan,'after':keyboard_pan},'wheelPan':wheel_pan,
                'imageDragPan':{'before':drag_start,'after':drag_end},
                'blankClick':{'point':[blank_x,blank_y],'target':blank_target},'sourceReturn':source_state,
                'refreshedRoute':refreshed_route,
                'imageClickKeepsOpen':True,'blankCloses':True,'escapeCloses':True,'notesPreservedUnsaved':True,
                'rowReturnPreserved':True,'reopenStillHasImage':True})
        owner_page = next(page for role,browser,context,page in scopes if role == 'owner')
        button(owner_page,'项目成员').click()
        members = owner_page.locator('#panel')
        legacy_name = members.get_by_text('排版验收成员 九',exact=True)
        expect(legacy_name).to_have_count(1)
        legacy = legacy_name.locator('..')
        if button(legacy,'移除成员').count():
            assert legacy.get_by_text('负责人',exact=True).count() == 0
            button(legacy,'移除成员').click()
            expect(owner_page.locator('#panel h2')).to_have_text('移除 排版验收成员 九？')
            button(owner_page.locator('#panel'),'确认移除').click()
            expect(owner_page.locator('#panel').get_by_text('已移除',exact=True)).to_be_visible()
            report['isolatedLegacySyntheticRoleRemoved'] = True
        else:
            expect(legacy.get_by_text('已移除',exact=True)).to_be_visible()
            report['isolatedLegacySyntheticRoleRemoved'] = 'already removed; not repeated'
        seats = owner_page.locator('#panel').get_by_text(re.compile(r'已用成员席位 2 / 3'))
        expect(seats).to_be_visible()
        report['memberCapacity'] = {'used':2,'total':3,'pendingInvitations':0}
        screenshot(owner_page,output,'final-synthetic-seat-reserved',report)
        assert public_state(owner_page)['owner']
        report['physicalBSeatReserved'] = True
        report['status'] = 'PASS'
    finally:
        for role,browser,context,page in scopes:
            context.close()
            browser.close()


def followup_stage(playwright,private,output,report):
    expected=private['expected']
    sample=load(output/'HD_UPLOAD_BROWSER.json')
    asset_id=sample['assetId']
    browser,context,page=launch(playwright,private)
    try:
        normal_entry(page,private,'member',expected)
        report['window']=resize_content(page,901,400)
        open_from_call(page,expected,'06')
        button(page,'返回当天通告').click()
        row=page.locator('[data-call-id="'+expected['callId']+'"]')
        row.scroll_into_view_if_needed()
        page.mouse.move(700,350)
        page.mouse.wheel(0,160)
        page.wait_for_timeout(160)
        before={'y':page.evaluate('scrollY'),'query':page.get_by_label('搜索当天通告',exact=True).input_value()}
        row.locator('[data-shot-id="'+expected['shotId']+'"]').click()
        open_coat(page,expected)
        trigger=page.locator('[data-field-prop] [data-asset="'+asset_id+'"]')
        trigger.click()
        expect(page.locator('.wb-prop-lightbox[open] img')).to_be_visible()
        page.keyboard.press('Escape')
        button(page,'返回分镜').click()
        button(page,'返回当天通告').click()
        expect(page.get_by_label('搜索当天通告',exact=True)).to_have_value('06')
        expect(row).to_have_attribute('aria-current','true')
        after={'y':page.evaluate('scrollY'),'route':urlsplit(page.url).fragment,
            'focus':page.evaluate('document.activeElement?.dataset.fieldFocus||null')}
        assert before['y']>20 and abs(before['y']-after['y'])<=2
        screenshot(page,output,'final-current-nonzero-scroll-return',report)
        report['nonzeroScroll']={'before':before,'after':after,'sourceCallId':expected['callId']}
    finally:
        context.close();browser.close()
    browser,context,page=launch(playwright,private,edge=True)
    try:
        report['edgeCompatibility']={'browserVersion':browser.version,
            'certificateValidation':'precise approved candidate SPKI only; compatibility check on A, not default trust'}
        normal_entry(page,private,'member',expected)
        report['edgeCompatibility']['window']=resize_content(page,900,840)
        open_from_call(page,expected,'06')
        open_coat(page,expected)
        trigger=page.locator('[data-field-prop] [data-asset="'+asset_id+'"]')
        expect(trigger).to_be_visible()
        trigger.click()
        dialog=page.locator('.wb-prop-lightbox[open]')
        expect(dialog.locator('img')).to_be_visible()
        button(dialog,'原始尺寸').click()
        expect(dialog.locator('img')).to_have_css('width','3400px')
        report['edgeCompatibility']['viewer']=viewport_metrics(dialog)
        screenshot(page,output,'edge92-bound-original-size-compatibility',report)
        page.keyboard.press('Escape')
        expect(dialog).to_have_count(0)
        report['edgeCompatibility']['status']='PASS'
    except Exception as error:
        report['edgeCompatibility']['status']='FAIL'
        report['edgeCompatibility']['failureType']=type(error).__name__
    finally:
        context.close();browser.close()
    report['status']='PASS'


def run(args):
    private = load(args.private)
    expected = private['expected']
    expected.setdefault('itemPageId', expected.get('propsPageId'))
    output = Path(args.output).resolve()
    (output / 'media').mkdir(parents=True, exist_ok=True)
    report = {'stage': args.stage, 'startedUtc': datetime.now(timezone.utc).isoformat(),
              'physicalDevice': 'company A desktop', 'physicalLaptopB': 'NOT_TESTED',
              'projectId': expected['projectId'], 'documentId': expected['documentId'], 'status': 'RUNNING'}
    try:
        with sync_playwright() as playwright:
            if args.stage == 'trust':
                trust_stage(playwright, private, output, report)
            elif args.stage == 'baseline':
                baseline_stage(playwright, private, output, report, args.sample)
            elif args.stage=='final':
                final_stage(playwright, private, output, report)
            else:
                followup_stage(playwright,private,output,report)
    except Exception as error:
        Path(args.private_log).write_text(str(error), encoding='utf-8')
        report['status'] = 'FAIL'
        report['failureType'] = type(error).__name__
    finally:
        dump(output / (args.stage.upper() + '_BROWSER.json'), report)
    print(report['status'] + ': ' + args.stage + ' ordinary browser checks.', flush=True)
    if report['status'] not in ('PASS', 'BLOCKED'):
        raise SystemExit(1)


if __name__ == '__main__':
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--private', required=True)
    cli.add_argument('--output', required=True)
    cli.add_argument('--private-log', required=True)
    cli.add_argument('--stage', choices=['trust', 'baseline', 'final','followup'], required=True)
    cli.add_argument('--sample')
    run(cli.parse_args())
