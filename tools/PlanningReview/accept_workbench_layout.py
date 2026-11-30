"""Exercise the responsive workbench with real Chromium controls in a layout QA clone.

Use a separately published synthetic fixture and its independently configured HTTPS
candidate. Does not change Windows DPI, trust, or browser profiles. Baseline mode
opens the same fixture on a separate old-build clone without editing it.
"""
import argparse
import asyncio
import base64
import hashlib
import json
import os
import re
import subprocess
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import parse_qs, urlencode, urlsplit

from playwright.async_api import async_playwright, expect

from accept_share_real_web import pinned_receipt


NATIVE = {
    'overview': '项目概览', 'brief': '文字', 'shots': '镜头清单与分镜',
    'reference': '参考图', 'mood': '情绪板', 'lighting': '灯位图',
    'props': '服化道与道具', 'gear': '设备', 'crew': '人员', 'venue': '场地',
    'schedule': '档期', 'timeline': '当天时间表', 'budget': '预算',
    'files': '文件', 'document': '文档内容',
}
NOTE = '布局验收：标记衣领原图同一区域。'
QA_PAGE = '布局复核画布 · '
QA_IME_PAGE = '布局输入法复核 · '
MEMBER = '布局验收 · 浏览器 B'
TERM = '衣领'
COMPACT = (1366, 768, 1.0)


def company_viewport(value):
    found = re.fullmatch(r'(\d{3,5})x(\d{3,5})@([0-9.]+)', value)
    if not found:
        raise argparse.ArgumentTypeError('Use widthxheight@device-pixel-ratio, e.g. 2560x1400@1.5')
    w, h, ratio = int(found[1]), int(found[2]), float(found[3])
    if not 800 <= w <= 7000 or not 600 <= h <= 5000 or not .75 <= ratio <= 4:
        raise argparse.ArgumentTypeError('Invalid company display dimensions or scaling')
    return w, h, ratio


def public_spki(certificate):
    cp = subprocess.run(['pwsh', '-NoProfile', '-Command', """
$c=[Security.Cryptography.X509Certificates.X509CertificateLoader]::LoadCertificateFromFile($env:WORKBENCH_LAYOUT_QA_CERT)
try { [Convert]::ToBase64String([Security.Cryptography.SHA256]::HashData($c.PublicKey.ExportSubjectPublicKeyInfo())) } finally {$c.Dispose()}
"""], env=os.environ | {'WORKBENCH_LAYOUT_QA_CERT': str(certificate)}, capture_output=True, text=True, check=True)
    value = cp.stdout.strip()
    assert len(base64.b64decode(value, validate=True)) == 32
    return value


def page_state(state, section):
    return next(p for p in state['workbench']['pages'] if p['section'] == section)


def style_at(row, offset):
    return {k: v for mark in row.get('marks', []) if mark['start'] <= offset < mark['end']
            for k, v in mark.items() if k not in ('start', 'end')}


def redacted_error(error):
    detail = re.sub(r'(?i)(?:owner-once|invite|member)\.[a-z0-9]+\.[a-z0-9]+', '[redacted]', str(error))
    return detail[:1600]


def near(first, second, eps=3):
    return abs(first - second) <= eps


async def run(args):
    delivery = Path(args.delivery).resolve(strict=True)
    private = (delivery/'_private').resolve(strict=True)
    assert 'layout' in delivery.name.lower() and private.parent == delivery, 'Use a separate layout QA delivery'
    assert delivery.name.lower() not in ('planning-share-to-team-20261127', 'planning-workbench-pilot-20261127')
    out = Path(args.output).resolve()
    assert out.is_relative_to(private) and out != private, 'Screenshots and profiles must stay within the QA candidate private directory'
    config = json.loads((private/'host.json').read_text(encoding='utf-8-sig'))
    port = urlsplit(config['controlBase']).port
    assert port not in (None, 443, 45731, 45732, 45751, 45752, 45761, 45763), 'Existing planning listeners are excluded'
    fixture = next(p for p in json.loads((private/'fixture.json').read_text(encoding='utf-8-sig'))['projects'] if not p['control'])
    assert len(fixture['assets']) == 3
    receipt = pinned_receipt(private, fixture)
    spki = public_spki(delivery/'团队协作候选证书.cer')
    args.chromium = str(Path(args.chromium).resolve(strict=True))
    out.mkdir(parents=True, exist_ok=False)
    assert not args.resume or args.mode in ('candidate','extra','input')
    phase = 'open candidate'
    actions, js_errors, contexts = [], [], []
    result = dict(status='RUNNING', mode=args.mode, resume=args.resume, physicalMachines=1,
                  recordedAt=datetime.now(timezone.utc).isoformat(), checks=actions)

    def persist():
        (out/'LAYOUT-BROWSER.json').write_text(json.dumps(result, ensure_ascii=False, indent=2)+'\n', encoding='utf-8')

    def mark(check, **evidence):
        actions.append(dict(check=check, **evidence))
        persist()
        print('PASS', check, flush=True)

    async def shot(p, stem):
        file = out/(stem+'.png')
        await p.screenshot(path=file, animations='disabled')
        return dict(file=file.name, sha256=hashlib.sha256(file.read_bytes()).hexdigest())

    async def get_state(p):
        s = await p.evaluate("""async()=>{
            const key='workbench-session'+location.pathname.replace(/workbench\\.html$/,'');
            const identity=JSON.parse(localStorage.getItem(key)||'null');
            if(!identity)return null;
            const r=await fetch(new URL('./api/state',location.href),{headers:{Authorization:'Bearer '+identity.token},cache:'no-store'});
            return r.ok?await r.json():null;
        }""")
        if s:
            assert s['project'] == fixture['projectId'] and s['document'] == fixture['documentId']
        return s

    async def until(p, predicate):
        for _ in range(80):
            s = await get_state(p)
            if s and predicate(s):
                return s
            await asyncio.sleep(.125)
        raise AssertionError('Committed state did not satisfy the current stage')

    async def button(p, label):
        await p.get_by_role('button', name=label, exact=True).click()

    async def inspect(p, label):
        await p.locator('#asideTabs').get_by_role('button', name=label, exact=True).click()

    async def nav(p, section):
        if await p.locator('#directoryTab').count():
            if not await p.locator('#sections').is_visible():
                await p.locator('#directoryTab').click()
        await p.locator('#sections button').filter(has_text=re.compile(NATIVE[section]+'$')).click()
        await expect(p.locator('#pageHead h1')).to_contain_text(NATIVE[section])

    async def web_bundle_hashes(p):
        return await p.evaluate("""async()=>{
            const paths=['workbench.html','workbench.js','workbench.css','workbench-editors.js','workbench-editors.css'];
            return Object.fromEntries(await Promise.all(paths.map(async path=>{
                const r=await fetch(path,{cache:'no-store'});if(!r.ok)throw Error('Missing web bundle part');
                const hash=await crypto.subtle.digest('SHA-256',await r.arrayBuffer());
                return [path,[...new Uint8Array(hash)].map(b=>b.toString(16).padStart(2,'0')).join('')];
            })));
        }""")

    async def save(p):
        await p.locator('#save').click()
        # The global badge may report a previous unresolved synthetic conflict
        # even after successfully saving the current page.
        await expect(p.locator('#sync')).to_have_text(re.compile(r'^(已保存|\d+ 条待处理冲突)$'))

    async def geometry(p):
        return await p.evaluate("""()=>{
            const box=(selector)=>{
                const e=document.querySelector(selector),r=e?.getBoundingClientRect();
                return r?{x:r.x,y:r.y,width:r.width,height:r.height,right:r.right,bottom:r.bottom}:null
            };
            return {inner:[innerWidth,innerHeight], deviceScaleFactor:devicePixelRatio,
                availableScreen:[screen.availWidth,screen.availHeight],
                scrollWidth:document.documentElement.scrollWidth,
                work:box('#work'), nav:box('.wb-nav'), main:box('.wb-main'), inspector:box('#aside'),
                board:box('.we-viewport'), density:document.querySelector('#work').dataset.density||null};
        }""")

    async def no_horizontal_overflow(p):
        g = await geometry(p)
        assert g['scrollWidth'] <= g['inner'][0] + 2, 'The top-level workspace overflows horizontally'
        assert g['main']['width'] > 0 and g['main']['right'] <= g['inner'][0] + 2
        return g

    async def drag_separator(p, selector, moving, still, first_delta):
        sep = p.locator(selector)
        await expect(sep).to_have_attribute('role', 'separator')
        await expect(sep).to_have_attribute('aria-orientation', 'vertical')
        before = await geometry(p)
        for dx in (first_delta, -first_delta):
            handle = await sep.bounding_box()
            assert handle and handle['width'] > 0 and handle['height'] > 0
            x = handle['x']+handle['width']/2
            y = handle['y']+min(handle['height']/2, 140)
            await p.mouse.move(x, y)
            await p.mouse.down()
            await p.mouse.move(x+dx, y, steps=12)
            await p.mouse.up()
            now = await no_horizontal_overflow(p)
            change = now[moving]['width']-before[moving]['width']
            if abs(change) < 15:
                continue
            assert change*(dx if moving=='nav' else -dx) > 0
            assert near(now[still]['width'], before[still]['width']), 'Resizing one side changed the other side'
            assert (now['main']['width']-before['main']['width'])*change < 0, 'Center did not regain or yield space'
            return before, now
        raise AssertionError('Pointer drag did not resize its sidebar in either direction')

    async def toggle(p, control, panel, collapse=True):
        action = p.locator(control)
        before = await action.get_attribute('aria-label') or await action.inner_text()
        start = await geometry(p)
        await action.click()
        if collapse:
            await expect(p.locator(panel)).to_be_hidden()
        else:
            await expect(p.locator(panel)).to_be_visible()
        after = await action.get_attribute('aria-label') or await action.inner_text()
        assert before != after and before and after, 'Collapse control must announce its current action'
        end = await no_horizontal_overflow(p)
        change = end['main']['width'] - start['main']['width']
        assert (change if collapse else -change) > 30, 'Center should gain space on collapse and yield it on reopening'
        return end

    async def drag_assets(p):
        await p.locator('#pagesTab').click()
        await button(p, '＋ 新建')
        title = QA_PAGE+hashlib.sha256(out.name.encode()).hexdigest()[:8]
        await p.get_by_label('页面名称').fill(title)
        await p.get_by_label('页面类型').select_option('canvas')
        await button(p, '创建页面')
        s = await until(p, lambda x: any(k['title']==title for k in x['workbench']['pages']))
        canvas_id = next(k['id'] for k in s['workbench']['pages'] if k['title']==title)
        await expect(p.locator('#pageHead h1')).to_contain_text(title)
        await inspect(p, '素材')
        board = p.locator('.we-board')
        assets = p.locator('#asideBody .wb-asset[data-asset]')
        assert await assets.count() >= 3  # three owned JPGs; fixed PNG may have its own group
        assert await board.locator('[data-kind=image]').count() == 0
        start = await geometry(p)
        for i, a in enumerate(fixture['assets']):
            src = p.locator(f'#asideBody .wb-asset[data-asset="{a["id"]}"]')
            await expect(src.locator('img')).to_be_visible()
            bb = await board.bounding_box()
            assert bb and bb['width'] > 100 and bb['height'] > 100
            await src.drag_to(board, target_position={'x':bb['width']*(.22+.22*i), 'y':bb['height']*.32})
            await expect(board.locator('[data-kind=image]')).to_have_count(i+1)
            await expect(p.locator('#aside')).to_be_visible()
            await expect(src).to_be_visible()
            assert near((await geometry(p))['inspector']['width'],start['inspector']['width']), 'Inspector changed during a drop'
        await save(p)
        s = await until(p, lambda x: len(next(k for k in x['workbench']['pages'] if k['id']==canvas_id)['data']['objects'])==3)
        objects = next(k for k in s['workbench']['pages'] if k['id']==canvas_id)['data']['objects']
        assert {o['assetId'] for o in objects} == {a['id'] for a in fixture['assets']}
        assert all(o['w'] > 0 and o['h'] > 0 for o in objects)
        await expect(board.locator('[data-kind=image] img')).to_have_count(3)
        mark('THREE_ASSET_DROPS_WITH_INSPECTOR_OPEN', viewport=(await geometry(p))['inner'],
             savedAssets=3, inspectorHeld=True, screenshot=await shot(p,'compact-assets-remain-open'))

    async def canvas_title(p):
        await p.locator('#pagesTab').click()
        s=await get_state(p)
        canvas=next(q for q in reversed(s['workbench']['pages']) if q['title'].startswith(QA_PAGE))
        await p.locator(f'#pages [data-page="{canvas["id"]}"]').click()
        await expect(p.locator('.we-board')).to_be_visible()
        assert len(canvas['data']['objects'])==3 and all(x['kind']=='image' for x in canvas['data']['objects'])
        await p.locator('.we-editbar').get_by_role('button',name=re.compile('^T\\s+标题$')).click()
        title=p.locator('.we-title[contenteditable=true]')
        await expect(title).to_be_visible()
        field='衣领织纹留样'
        await title.fill(field)
        await title.press('Home')
        for _ in TERM:
            await title.press('Shift+ArrowRight')
        assert await p.evaluate('getSelection().toString()')==TERM
        await expect(p.locator('#asideTabs').get_by_role('button',name='格式',exact=True)).to_have_attribute('aria-pressed','true')
        size=p.locator('#inspectorTools').get_by_label('选中文字字号')
        await size.focus()
        await expect(p.locator(args.selection_highlight).first).to_be_visible()
        highlight=await shot(p,'compact-canvas-title-retained-selection')
        await size.select_option('32')
        assert await p.evaluate('getSelection().toString()')==TERM
        await p.locator('#inspectorTools').get_by_role('button',name='选中文字下划线',exact=True).click()
        assert await p.evaluate('getSelection().toString()')==TERM
        await save(p)
        committed=await until(p,lambda state:any(z['kind']=='text' and z['text']==field for z in next(q for q in state['workbench']['pages'] if q['id']==canvas['id'])['data']['objects']))
        row=next(z for z in next(q for q in committed['workbench']['pages'] if q['id']==canvas['id'])['data']['objects'] if z['kind']=='text')
        assert all(style_at(row,i).get('size')==32 and style_at(row,i).get('underline') for i in range(len(TERM)))
        assert all(style_at(row,i).get('size')!=32 and not style_at(row,i).get('underline') for i in range(len(TERM),len(field)))
        await p.reload()
        await expect(p.locator('.we-board [data-kind=image]')).to_have_count(3)
        formatted=p.locator('.we-board .we-title span').filter(has_text=re.compile('^衣领$'))
        await expect(formatted).to_have_css('font-size','32px')
        await expect(formatted).to_have_css('text-decoration-line','underline')
        mark('CANVAS_TITLE_EXACT_COLLAR_RANGE', quote=TERM, retained=True, priorImages=3,
             focusScreenshot=highlight,screenshot=await shot(p,'compact-canvas-title-reloaded'))

    async def polling_saw_revision(page, revision):
        # Observe the workbench's usual polling, without initiating a state request here.
        deadline=asyncio.get_running_loop().time()+12
        while asyncio.get_running_loop().time()<deadline:
            async with page.expect_response(lambda response: response.request.method=='GET' and urlsplit(response.url).path.endswith('/api/state'),timeout=7500) as response:
                pass
            observed=await (await response.value).json()
            if observed['revision']>=revision:
                await page.evaluate('new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r)))')
                return
        raise AssertionError('The workbench polling loop did not observe the expected revision')

    async def create_input_page(a, label):
        title=QA_IME_PAGE+hashlib.sha256((out.name+'-'+label).encode()).hexdigest()[:8]
        await nav(a,'overview')
        await a.locator('#pagesTab').click()
        await button(a,'＋ 新建')
        await a.get_by_label('页面名称').fill(title)
        await a.get_by_label('页面类型').select_option('doc')
        await button(a,'创建页面')
        created=await until(a,lambda x:any(q['title']==title for q in x['workbench']['pages']))
        page=next(q for q in created['workbench']['pages'] if q['title']==title)
        await expect(a.locator('#pageHead h1')).to_contain_text(title)
        return page,created['revision']

    async def new_input_page(a, b, label):
        page,revision=await create_input_page(a,label)
        await polling_saw_revision(b,revision)
        await b.goto(b.url.split('#')[0]+'#p/'+page['id'])
        await expect(b.locator('#pageHead h1')).to_have_text(page['title'])
        return page

    async def delayed_deep_link(a,b):
        # B remains on the same document with its existing state while one
        # real state request waits for A to publish the target page.
        await nav(b,'overview')
        original_document=await b.evaluate('performance.timeOrigin')
        route_pattern='**/api/state'
        intercepted, release=asyncio.Event(), asyncio.Event()

        async def hold_state(route):
            if route.request.method=='GET':
                intercepted.set()
                await release.wait()
            await route.continue_()

        await b.route(route_pattern,hold_state)
        try:
            await asyncio.wait_for(intercepted.wait(),timeout=7.5)
            page,revision=await create_input_page(a,'deep-link')
            await b.evaluate("id=>{location.hash='#p/'+id}",page['id'])
            placeholder=b.locator('#canvasHost > .wb-hint').filter(has_text='暂未读到这张页面')
            await expect(placeholder).to_be_visible()
            await expect(b.locator('.we-paratext[contenteditable=true]')).to_have_count(0)
            pending=await shot(b,'company-deep-link-before-sync')
            async with b.expect_response(lambda response: response.request.method=='GET' and urlsplit(response.url).path.endswith('/api/state'),timeout=7500) as response:
                release.set()
            observed=await (await response.value).json()
            assert observed['revision']>=revision and any(q['id']==page['id'] for q in observed['workbench']['pages'])
            await expect(b.locator('#pageHead h1')).to_have_text(page['title'])
            await expect(b.locator('.we-paratext[contenteditable=true]').first).to_be_visible()
            await expect(placeholder).to_have_count(0)
            assert await b.evaluate('performance.timeOrigin')==original_document
            mark('NEW_PAGE_DEEP_LINK_OPENS_AFTER_STATE_SYNC', waitingPlaceholderVisible=True,
                 originalDocumentRetained=True, openedAutomatically=True, beforeSync=pending,
                 screenshot=await shot(b,'company-deep-link-after-sync'))
        finally:
            release.set()
            await b.unroute(route_pattern,hold_state)

    async def input_composition(a, b):
        # Browser-native Chromium composition events, no Windows language/settings changes.
        page=await new_input_page(a,b,'composition')
        local=a.locator('.we-paratext[contenteditable=true]').first
        remote=b.locator('.we-paratext[contenteditable=true]').first
        await local.focus()
        await local.evaluate("""node=>{
            window.__layoutQAInput={node,starts:0,ends:0};
            node.addEventListener('compositionstart',()=>window.__layoutQAInput.starts++);
            node.addEventListener('compositionend',()=>window.__layoutQAInput.ends++);
        }""")
        cdp=await a.context.new_cdp_session(a)
        partial='衣领输入法待确认'
        finished='衣领输入法已确认'
        remote_text='另一浏览器先保存'
        await cdp.send('Input.imeSetComposition',dict(text=partial,selectionStart=len(partial),selectionEnd=len(partial)))
        await expect(local).to_have_text(partial)
        assert (await a.evaluate('window.__layoutQAInput.starts'))==1
        assert not any(c['target']==page['id'] for c in (await get_state(a))['conflicts'])
        await remote.fill(remote_text)
        await save(b)
        remote_state=await until(b,lambda x:next(q for q in x['workbench']['pages'] if q['id']==page['id'])['version']>page['version'])
        remote_rev=remote_state['revision']
        await polling_saw_revision(a,remote_rev)
        intact=await a.evaluate("""()=>{
            const p=window.__layoutQAInput;
            return p.node.isConnected && p.node===document.activeElement && p.starts===1 && p.ends===0;
        }""")
        assert intact and await local.inner_text()==partial, 'Remote refresh replaced the focused composing node'
        await cdp.send('Input.insertText',dict(text=finished))
        await expect(local).to_have_text(finished)
        assert (await a.evaluate('window.__layoutQAInput.ends'))==1
        await expect(a.locator('#sync')).to_have_text('本机有改动')
        await a.locator('#save').click()
        confirmed=await until(b,lambda x:any(c['target']==page['id'] and not c['closed'] for c in x['conflicts']))
        conflict=next(c for c in confirmed['conflicts'] if c['target']==page['id'] and not c['closed'])
        card=a.locator('#asideBody .wb-thread').filter(has_text=page['title'])
        await expect(card).to_be_visible()
        assert json.loads(conflict['current'])['data']['paragraphs'][0]['text']==remote_text
        assert json.loads(conflict['submitted'])['data']['paragraphs'][0]['text']==finished
        assert [json.loads(value)['data']['paragraphs'][0]['text'] for value in await card.locator('pre').all_text_contents()]==[remote_text,finished]
        await expect(card.locator('pre').nth(0)).to_contain_text(remote_text)
        await expect(card.locator('pre').nth(1)).to_contain_text(finished)
        online=next(q for q in confirmed['workbench']['pages'] if q['id']==page['id'])
        assert online['data']['paragraphs'][0]['text']==remote_text
        await expect(local).to_have_text(finished)
        mark('BROWSER_COMPOSITION_SURVIVES_REMOTE_REVISION', composingNodeRetained=True, localTextRetained=True,
             remoteTextRetained=True, conflictVisible=True, conflictPayloadDecodesBoth=True, plainChineseVisible=True,
             screenshot=await shot(a,'compact-composition-conflict-preserves-both'))

    async def modal_refresh(a,b):
        page=await new_input_page(a,b,'modal')
        local=a.locator('.we-paratext[contenteditable=true]').first
        remote=b.locator('.we-paratext[contenteditable=true]').first
        original=await local.inner_text()
        await a.locator('#people').click()
        await expect(a.locator('#panel')).to_be_visible()
        remote_value='关闭面板后补齐干净页面刷新'
        await remote.fill(remote_value)
        await save(b)
        changed=await until(b,lambda x:next(q for q in x['workbench']['pages'] if q['id']==page['id'])['version']>page['version'])
        await polling_saw_revision(a,changed['revision'])
        await expect(a.locator('#panel')).to_be_visible()
        await expect(local).to_have_text(original)
        await a.get_by_label('关闭对话框').click()
        await expect(local).to_have_text(remote_value, timeout=7500)
        mark('CLEAN_PAGE_REFRESHES_AFTER_MODAL_CLOSE', observedBeforeClose=True, refreshedWithoutReload=True,
             screenshot=await shot(a,'compact-clean-refresh-after-modal'))

    async def narrow_drawers(p):
        # Change only this private QA tab; this is a browser viewport check, not a phone claim.
        await p.set_viewport_size(dict(width=780,height=760))
        await expect(p.locator('#work')).to_be_visible()
        await expect(p.locator('.wb-nav')).to_be_hidden()
        await expect(p.locator('#aside')).to_be_hidden()
        await expect(p.locator('#navResize')).to_be_hidden()
        await expect(p.locator('#inspectorResize')).to_be_hidden()
        no_drawer=await no_horizontal_overflow(p)
        await p.locator('#toggleNav').click()
        await expect(p.locator('.wb-nav')).to_be_visible()
        await p.locator('#directoryTab').click()
        await expect(p.locator('#sections button')).to_have_count(15)
        assert near((await no_horizontal_overflow(p))['main']['width'],no_drawer['main']['width'])
        nav_shot=await shot(p,'narrow-directory-drawer')
        await p.locator('#toggleInspector').click()
        await expect(p.locator('.wb-nav')).to_be_hidden()
        await expect(p.locator('#aside')).to_be_visible()
        assert near((await no_horizontal_overflow(p))['main']['width'],no_drawer['main']['width'])
        aside_shot=await shot(p,'narrow-inspector-drawer')
        await p.keyboard.press('Escape')
        await expect(p.locator('#aside')).to_be_hidden()
        await expect(p.locator('#toggleInspector')).to_be_focused()
        await p.locator('#toggleNav').click()
        await nav(p,'overview')
        await expect(p.locator('.wb-nav')).to_be_hidden()
        closed=await no_horizontal_overflow(p)
        assert near(closed['main']['width'],no_drawer['main']['width'])
        mark('NARROW_DRAWERS_CLOSE_AND_NO_OVERFLOW', viewport=closed['inner'], widthHeld=closed['main']['width'],
             directory=nav_shot, inspector=aside_shot, escape=True, navigationClosedDrawer=True)

    async def format_selection(p):
        await nav(p, 'brief')
        before = await get_state(p)
        old = next(row for row in page_state(before,'brief')['data']['paragraphs'] if '衣领织纹' in row.get('text',''))
        index = old['text'].index('衣领织纹')
        old_styles=[style_at(old,i) for i in range(index,index+len(TERM))]
        assert args.resume or not any(m.get('underline') for m in old_styles), 'Use an unformatted synthetic selection fixture'
        next_size=36 if any(m.get('size')==32 for m in old_styles) else 32
        next_underline=not all(m.get('underline') for m in old_styles)
        await inspect(p, '素材')
        paragraph = p.locator(f'.we-paratext[data-paragraph="{old["id"]}"]')
        await paragraph.focus()
        await paragraph.press('Control+Home')
        for _ in range(index):
            await paragraph.press('ArrowRight')
        for _ in TERM:
            await paragraph.press('Shift+ArrowRight')
        await expect(p.locator('#inspectorTools')).to_be_visible()
        await expect(p.locator('#asideTabs').get_by_role('button',name='格式',exact=True)).to_have_attribute('aria-pressed','true')
        selection = await p.evaluate("""()=>{
            const selection=getSelection();
            const rects=[...selection.getRangeAt(0).getClientRects()].filter(r=>r.width>0&&r.height>0);
            return {text:selection.toString(), rects:rects.map(r=>({left:r.left,top:r.top,right:r.right,bottom:r.bottom}))};
        }""")
        assert selection['text'] == TERM and selection['rects']
        size_control = p.locator('#inspectorTools').get_by_label('选中文字字号')
        await size_control.focus()
        await expect(size_control).to_be_focused()
        retained = await p.evaluate("""(selector)=>[...document.querySelectorAll(selector)].flatMap(el=>{
            const r=el.getBoundingClientRect(),s=getComputedStyle(el);
            return r.width>1&&r.height>1&&s.visibility!=='hidden'&&s.display!=='none'&&s.opacity!=='0'&&
                s.backgroundColor!=='rgba(0, 0, 0, 0)'&&s.backgroundColor!=='transparent'
                ?[{left:r.left,top:r.top,right:r.right,bottom:r.bottom}]:[];
        })""",args.selection_highlight)
        def same_area(a,b):
            return all(near(a[key],b[key],6) for key in ('left','top','right','bottom'))
        assert retained and all(any(same_area(orig,highlighted) for highlighted in retained) for orig in selection['rects']), \
            'A visible retained selection must cover the original text range during toolbar focus'
        highlight = await shot(p,'compact-format-retained-selection')
        await size_control.select_option(str(next_size))
        assert await p.evaluate('getSelection().toString()') == TERM, 'A format operation did not restore the real range'
        underline = p.locator('#inspectorTools').get_by_role('button',name='选中文字下划线',exact=True)
        await underline.click()
        assert await p.evaluate('getSelection().toString()') == TERM
        await save(p)
        s = await until(p, lambda x: page_state(x,'brief')['version']>page_state(before,'brief')['version'])
        new = next(row for row in page_state(s,'brief')['data']['paragraphs'] if row['id']==old['id'])
        assert new['text']==old['text']
        for i in range(len(old['text'])):
            expected = style_at(old,i)
            if index<=i<index+len(TERM):
                expected['size']=next_size
                if next_underline:
                    expected['underline']=True
                else:
                    expected.pop('underline',None)
            assert style_at(new,i)==expected, 'Formatting changed characters outside the selection or lost an existing style'
        await p.reload()
        await expect(p.locator('#work')).to_be_visible()
        edited = paragraph.locator('span').filter(has_text=re.compile('^衣领$'))
        await expect(edited).to_have_css('font-size',f'{next_size}px')
        await expect(edited).to_have_css('text-decoration-line','underline' if next_underline else 'none')
        mark('FORMAT_EXACT_COLLAR_RANGE', selection=TERM, realRangeRestored=True, neighborsPreserved=True,
             autoRevealedFormatTab=True, persistedAfterReload=True, toolbarFocusScreenshot=highlight, screenshot=await shot(p,'compact-format-reloaded'))

    async def seed_annotation(member):
        await nav(member,'shots')
        existing = await get_state(member)
        present = [t for t in existing['threads'] if t['notes'] and t['notes'][0]['text']==NOTE and t['anchor']['target']==fixture['collar']]
        if present:
            assert len(present)==1
            return present[0]
        card = member.locator(f'[data-shot="{fixture["originalThirdShot"]}"]')
        await card.get_by_role('button',name='打开现场参考',exact=True).click()
        await button(member,'框选图片批注')
        img = member.locator('.wb-review-figure img')
        await img.scroll_into_view_if_needed()
        await member.wait_for_function("document.querySelector('.wb-review-figure img')?.naturalWidth>0")
        b = await img.bounding_box()
        assert b and b['width'] > 50 and b['height'] > 50
        await member.mouse.move(b['x']+.43*b['width'],b['y']+.64*b['height'])
        await member.mouse.down()
        await member.mouse.move(b['x']+.67*b['width'],b['y']+.79*b['height'],steps=8)
        await member.mouse.up()
        await button(member,'添加区域批注')
        await member.get_by_label('批注内容').fill(NOTE)
        await button(member,'发布批注')
        s = await until(member,lambda x:any(t['notes'] and t['notes'][0]['text']==NOTE for t in x['threads']))
        return next(t for t in s['threads'] if t['notes'] and t['notes'][0]['text']==NOTE)

    async def locate_annotation(p, thread, name):
        await expect(p.locator('#work')).to_be_visible()
        await inspect(p,'讨论')
        card = p.locator(f'.wb-thread[data-thread="{thread["id"]}"]')
        await expect(card).to_contain_text(NOTE)
        await card.get_by_role('button', name='定位', exact=True).click()
        await expect(p.locator('#pageHead h1')).to_contain_text(NATIVE['shots'])
        await expect(p.locator('.wb-review-figure i')).to_be_visible()
        await p.wait_for_function("document.querySelector('.wb-review-figure img')?.naturalWidth>0")
        mapped = await p.locator('.wb-review-figure').evaluate("""e=>{
            const im=e.querySelector('img').getBoundingClientRect(),r=e.querySelector('i').getBoundingClientRect();
            return [(r.x-im.x)/im.width,(r.y-im.y)/im.height,r.width/im.width,r.height/im.height];
        }""")
        known = thread['anchor']
        assert known['objectId']==fixture['originalThirdShot'] and known['target']==fixture['collar'] and not known['detached']
        assert all(near(a,b,.015) for a,b in zip(mapped, known['rect'])), 'Discussion marker changed its normalized image area'
        after = next(t for t in (await get_state(p))['threads'] if t['id']==thread['id'])
        assert after['anchor']==known
        screenshot = await shot(p,name)
        await p.get_by_label('关闭对话框').click()
        return dict(normalizedOverlay=[round(x,4) for x in mapped], screenshot=screenshot)

    async with async_playwright() as pw:
        async def launch(profile, url, viewport, headed=False):
            w,h,dpr=viewport
            context=await pw.chromium.launch_persistent_context(str(out/profile), executable_path=args.chromium,
                headless=not headed, no_viewport=headed,
                viewport=None if headed else dict(width=w,height=h), device_scale_factor=None if headed else dpr,
                args=['--no-proxy-server','--no-first-run','--disable-background-networking',
                      '--ignore-certificate-errors-spki-list='+spki]+(['--start-maximized'] if headed else []))
            contexts.append(context)
            p=context.pages[0]
            p.set_default_timeout(9000)
            p.on('pageerror',lambda error:js_errors.append(type(error).__name__))
            await p.goto(url)
            await expect(p.locator('#work')).to_be_visible()
            return p

        try:
            a=await launch('A-compact',receipt['ownerUrl'],COMPACT)
            s=await until(a,lambda x:x['me']['owner'] and x['team'])
            initial_pages=s['workbench']['pages']
            native=[p for p in initial_pages if p['section']]
            assert len(native)==15 and {p['section'] for p in native}==set(NATIVE)
            assert all(p['section'] or args.resume and p['title'].startswith((QA_PAGE,QA_IME_PAGE)) for p in initial_pages), 'Use an untouched layout QA fixture or explicitly resume its test'
            assert s['order']==fixture['shotOrder']
            result['browserVersion']=(await a.evaluate('navigator.userAgent')).split('Chrome/')[-1].split()[0]
            result['servedAssetSha256']=await web_bundle_hashes(a)
            if args.mode=='extra':
                phase='exact canvas title formatting on retained QA canvas'
                await canvas_title(a)
                phase='narrow overlay behavior and navigation'
                await narrow_drawers(a)
                assert not js_errors
                result['status']='PASS';persist();return
            fresh=pinned_receipt(private,fixture)
            company=await launch('C-company-display',fresh['ownerUrl'],args.company,headed=args.headed_company)
            assert (await until(company,lambda x:x['me']['owner']))['me']['id']==s['me']['id']
            ga,gc=await geometry(a),await geometry(company)
            assert ga['inner']==list(COMPACT[:2]) and near(ga['deviceScaleFactor'],COMPACT[2],.01)
            if not args.headed_company:
                assert gc['inner']==list(args.company[:2]) and near(gc['deviceScaleFactor'],args.company[2],.01)
            else:
                assert gc['inner'][0] > COMPACT[0] and near(gc['deviceScaleFactor'], args.company[2], .01)
            result['viewports']=dict(compact=ga,company=gc,companyWindow='standard headed' if args.headed_company else 'headless emulation')

            if args.mode=='input':
                phase='delayed state sync after a direct new-page link'
                await delayed_deep_link(a,company)
                phase='delayed clean refresh after dismissing modal'
                await modal_refresh(a,company)
                phase='live browser composition with a remote document revision'
                await input_composition(a,company)
                assert not js_errors
                result['status']='PASS';persist();return

            if args.mode=='baseline':
                phase='baseline captures on old build'
                for p,label in ((a,'compact'),(company,'company')):
                    assert await p.locator('#directoryTab').count()==0, 'Baseline must run on the prior workbench build'
                    assert await p.locator('#sections button').count()==15 and await p.locator('#pages [data-page]').count()==15
                    for key in ('overview','brief','mood'):
                        await nav(p,key)
                        mark('BASELINE_'+label.upper()+'_'+key.upper(), layout=await geometry(p), screenshot=await shot(p,'before-'+label+'-'+key))
                result['status']='PASS';persist();return

            phase='independent directory and page rail'
            for p,label in ((a,'compact'),(company,'company')):
                await p.locator('#directoryTab').click()
                await expect(p.locator('#sections')).to_be_visible()
                await expect(p.locator('#pages')).to_be_hidden()
                await expect(p.locator('#sections button')).to_have_count(15)
                for section in NATIVE.values():
                    await expect(p.locator('#sections button').filter(has_text=re.compile(section+'$'))).to_have_count(1)
                before = await shot(p,'after-'+label+'-overview')
                await p.locator('#pagesTab').click()
                await expect(p.locator('#sections')).to_be_hidden()
                await expect(p.locator('#pages')).to_be_visible()
                await expect(p.locator('#pages [data-page]')).to_have_count(len(initial_pages))
                await p.locator('#pages [data-page]').filter(has_text='策划正文').click()
                await expect(p.locator('#pageHead h1')).to_contain_text('文字')
                mark('SEPARATE_DIRECTORY_AND_PAGES_'+label.upper(), nativeSections=15, nativePages=15,
                     overviewScreenshot=before, screenshot=await shot(p,'after-'+label+'-pages'))
                await nav(p,'brief')
                brief_capture=await shot(p,'after-'+label+'-brief')
                await nav(p,'mood')
                mark('NATIVE_VIEWS_'+label.upper(), briefing=brief_capture, mood=await shot(p,'after-'+label+'-mood'))

            phase='independent pointer widths and each collapsed toggle'
            _, a1=await drag_separator(a,'#navResize','nav','inspector',-90)
            _, a2=await drag_separator(a,'#inspectorResize','inspector','nav',95)
            assert near(a2['nav']['width'],a1['nav']['width'])
            await toggle(a,'#toggleNav','.wb-nav')
            reopened=await toggle(a,'#toggleNav','.wb-nav',False)
            assert near(reopened['nav']['width'],a1['nav']['width'])
            await toggle(a,'#toggleInspector','#aside')
            reopened=await toggle(a,'#toggleInspector','#aside',False)
            assert near(reopened['inspector']['width'],a2['inspector']['width'])
            k=await geometry(a)
            await a.locator('#navResize').focus()
            for key in ('ArrowRight','ArrowLeft'):
                await a.locator('#navResize').press(key)
                kg=await geometry(a)
                if not near(k['nav']['width'],kg['nav']['width']):
                    assert near(k['inspector']['width'],kg['inspector']['width'])
                    break
            else:
                raise AssertionError('Left resize handle did not respond to its keyboard arrows')
            _, large_left=await drag_separator(company,'#navResize','nav','inspector',-98)
            _, large_right=await drag_separator(company,'#inspectorResize','inspector','nav',101)
            assert near(large_left['nav']['width'],large_right['nav']['width'])
            mark('INDEPENDENT_RESIZE_AND_COLLAPSE', navigationPx=kg['nav']['width'], inspectorPx=kg['inspector']['width'],
                 companyNavigationPx=large_right['nav']['width'], companyInspectorPx=large_right['inspector']['width'],
                 keyboard=True,screenshot=await shot(a,'after-compact-panels-resized'),
                 companyScreenshot=await shot(company,'after-company-panels-resized'))

            phase='density and widths persist only in original profile'
            default=gc['density']; assert default in ('compact','comfortable')
            compact_default=(await geometry(a))['density']; assert compact_default in ('compact','comfortable')
            nondefault='comfortable' if compact_default=='compact' else 'compact'
            await a.locator('#densityMode').select_option(nondefault)
            await expect(a.locator('#work')).to_have_attribute('data-density',nondefault)
            saved_geometry=await geometry(a)
            await a.reload()
            await expect(a.locator('#work')).to_have_attribute('data-density',nondefault)
            again=await no_horizontal_overflow(a)
            assert near(again['nav']['width'],saved_geometry['nav']['width']) and near(again['inspector']['width'],saved_geometry['inspector']['width'])
            await company.reload()
            await expect(company.locator('#work')).to_have_attribute('data-density',default)
            mark('DENSITY_AND_WIDTH_PERSIST_WITH_PROFILE_ISOLATION', firstDensity=nondefault, freshProfileDensity=default,
                 widthPersistence=True, screenshot=await shot(a,'after-compact-preferences-reloaded'))

            phase='three owned asset drops on a new canvas'
            await drag_assets(a)
            phase='selection and run formatting in responsive inspector'
            await format_selection(a)
            phase='join a browser member using a room invite'
            member_label=MEMBER + (' · '+hashlib.sha256(out.name.encode()).hexdigest()[:5] if args.resume else '')
            await a.locator('#people').click()
            if args.resume:
                for person in (await get_state(a))['people']:
                    if person['active'] and not person['owner'] and person['name'].startswith(MEMBER):
                        await a.locator('#panelBody .wb-actions').filter(has_text=person['name']).get_by_role('button',name='移除成员',exact=True).click()
                        await button(a,'确认移除')
                for invite in (await get_state(a))['invitations']:
                    if invite['label'].startswith(MEMBER):
                        await a.locator('#panelBody .wb-actions').filter(has_text=invite['label']).get_by_role('button',name='撤销邀请',exact=True).click()
            await a.get_by_label('受邀成员署名').fill(member_label)
            await button(a,'生成成员邀请')
            invited=await until(a,lambda x:any(i['label']==member_label for i in x['invitations']))
            one=next(i['code'] for i in invited['invitations'] if i['label']==member_label)
            assert one.startswith('invite.')
            member_link=receipt['memberUrl']+'#'+urlencode(dict(code=one,route='overview'))
            await a.get_by_label('关闭对话框').click()
            member=await launch('B-member',member_link,COMPACT)
            m=await until(member,lambda x:x['me']['name']==member_label and not x['me']['owner'])
            assert m['me']['id']!=s['me']['id'] and not parse_qs(urlsplit(member.url).fragment)
            phase='annotate once then reopen the exact area in both profiles'
            thread=await seed_annotation(member)
            for p in (company,member):
                await nav(p,'overview')
                await p.reload()
                await until(p,lambda x:any(t['id']==thread['id'] for t in x['threads']))
            proof_a=await locate_annotation(company,thread,'company-owner-locates-collar')
            proof_b=await locate_annotation(member,thread,'compact-member-locates-collar')
            mark('DISCUSSION_REOPENS_SAME_IMAGE_REGION', owner=proof_a,member=proof_b, stableAnchor=True, independentMember=True)
            assert not js_errors, 'Browser emitted uncaught JavaScript errors'
            result['status']='PASS';persist()
        except Exception as error:
            result.update(status='PARTIAL',failedStage=phase,errorType=type(error).__name__,pageErrors=js_errors)
            persist()
            message='Layout browser acceptance stopped at '+phase
            if args.debug:
                message+='\n'+redacted_error(error)
            raise RuntimeError(message) from None
        finally:
            for ctx in reversed(contexts):
                await ctx.close()


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    for option in ('delivery','output','chromium'):
        parser.add_argument('--'+option,required=True)
    parser.add_argument('--mode',choices=('candidate','baseline','extra','input'),default='candidate')
    parser.add_argument('--company',type=company_viewport,default=(2560,1400,1.5))
    parser.add_argument('--headed-company',action='store_true')
    parser.add_argument('--selection-highlight',default='.we-retained-selection')
    parser.add_argument('--resume',action='store_true',help='Allow a fresh run on the same dedicated synthetic fixture after partial checks')
    parser.add_argument('--debug',action='store_true',help='Show full failure for private local diagnosis')
    asyncio.run(run(parser.parse_args()))
