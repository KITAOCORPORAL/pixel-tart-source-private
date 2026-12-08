/* Run with Node 18+; install Playwright + Chromium or set PLAYWRIGHT_PACKAGE and CHROME_PATH.
 * Opens only the adjacent local prototype in fresh headless contexts. Exports sanitized measurements and screenshots.
 * --review repeats the full task in 1920x1000 and 897x418 CSS px.
 * --out <new-or-existing-test-evidence-dir> changes the destination; does not access a company server/profile.
 */
'use strict';
const fs=require('node:fs'),path=require('node:path'),os=require('node:os'),assert=require('node:assert/strict');
const {pathToFileURL}=require('node:url');
const load=()=>{const packages=[process.env.PLAYWRIGHT_PACKAGE,'playwright','playwright-core',path.join(os.tmpdir(),'guangjing-layout-playwright-20261130/Lib/site-packages/playwright/driver/package')].filter(Boolean);for(const n of packages){try{return require(n)}catch(e){if(e.code!=='MODULE_NOT_FOUND')throw e}}throw new Error('Install Playwright or set PLAYWRIGHT_PACKAGE')};
const {chromium}=load(),html=pathToFileURL(path.join(__dirname,'index.html')).href;
const pos=process.argv.indexOf('--out'),out=pos===-1?path.join(__dirname,'evidence'):path.resolve(process.argv[pos+1]);fs.mkdirSync(out,{recursive:true});
const chrome=process.env.CHROME_PATH||['C:/Program Files/Google/Chrome/Application/chrome.exe','/usr/bin/google-chrome','/usr/bin/chromium'].find(p=>fs.existsSync(p));
const COAT='ec60e0ca-f2f3-49e1-a1dd-ae9249971872',CALL='8eae5099-9495-4334-bf9d-90cc9ccffc21';
const report={status:'IN_PROGRESS',scope:'File URL, offscreen private browser contexts; CSS equivalent scale tests do not represent physical laptop or changing Windows settings.',checks:[],windows:[],networkRequests:[],errors:[],images:[]};let stage='startup';report.sha256=Object.fromEntries(['index.html','prototype.css','prototype.js'].map(f=>[f,require('crypto').createHash('sha256').update(fs.readFileSync(path.join(__dirname,f))).digest('hex')]));
const persist=()=>fs.writeFileSync(path.join(out,'proto-verification.json'),JSON.stringify(report,null,2)+'\n');
const mark=(label,details={})=>{report.checks.push({label,...details});persist()};
const btn=(loc,name)=>loc.getByRole('button',{name,exact:typeof name==='string'});const body=p=>p.locator('#workspace');
const title=(p,rx)=>p.locator('#workspace h1').filter({hasText:rx}).waitFor();
const sleepFrame=p=>p.evaluate(()=>new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(r))));
async function snapshot(p,name){await p.locator('#workspace img').evaluateAll(imgs=>Promise.all(imgs.map(i=>i.decode())));await sleepFrame(p);const file='proto-'+name+'.png';await p.screenshot({path:path.join(out,file),animations:'disabled',scale:'css'});report.images.push(file)}
async function inside(p,width,height,dpr=1){const ctx=await p.newContext({viewport:{width,height},deviceScaleFactor:dpr,acceptDownloads:true});const page=await ctx.newPage();await ctx.route(/^https?:\/\//i,r=>{report.networkRequests.push(new URL(r.request().url()).origin);return r.abort()});page.on('pageerror',e=>report.errors.push(String(e.message)));page.setDefaultTimeout(5000);await page.goto(html);await title(page,'秋冬服装型录');return [ctx,page]}
async function nav(p,name){const rail=p.locator('#rail');if(!await rail.isVisible())await p.locator('#nav-toggle').click();await btn(rail,name).click()}
async function geometry(p,label,area){const o=await p.evaluate(()=>{const px=s=>Math.round(s.getBoundingClientRect().width),ws=document.querySelector('#workspace'),content=document.querySelector('#content'),rail=document.querySelector('#rail');return {window:[innerWidth,innerHeight],DPR:devicePixelRatio,visualViewportScale:visualViewport.scale,rootOverflow:document.documentElement.scrollWidth-document.documentElement.clientWidth,workspaceOverflow:ws.scrollWidth-ws.clientWidth,workspaceWidth:px(ws),contentWidth:px(content),railWidth:px(rail),asideWidth:px(document.querySelector('#inspector')),photos:[...ws.querySelectorAll('.photo-pair img,.shot-media img')].map(i=>({natural:[i.naturalWidth,i.naturalHeight],box:[px(i),Math.round(i.getBoundingClientRect().height)],fit:getComputedStyle(i).objectFit})),smallestCommonControl:[...ws.querySelectorAll('button:not([disabled])')].filter(v=>v.offsetWidth>0).map(v=>Math.round(v.getBoundingClientRect().height)).sort((a,b)=>a-b)[0]??null}});assert(o.rootOverflow<=1&&o.workspaceOverflow<=1,JSON.stringify(o));report.windows.push({label,area,...o});return o}
async function picker(p){await p.locator('#project-picker').click();const popup=p.locator('#modal');await popup.waitFor();const opts=popup.locator('button').filter({hasText:'秋冬服装型录'});assert.equal(await opts.count(),2);await opts.filter({hasText:'本地稿'}).click();await p.waitForFunction(()=>document.querySelector('#active-source').textContent.includes('本地稿'));await p.locator('#project-picker').click();await popup.locator('button').filter({hasText:'秋冬服装型录'}).filter({hasText:'团队稿'}).click();await p.waitForFunction(()=>document.querySelector('#active-source').textContent.includes('团队稿'));mark('Same-name picker distinguishes/selects local and team source without using a GitHub account')}
const top=p=>body(p).evaluate(n=>n.scrollTop);
async function noteFlow(p, label){let scope=body(p);await scope.locator('[data-focus="home-coat"]').click();await title(p,'服化道');const item=scope.locator(`[data-record="${COAT}"]`);assert.equal(await item.count(),1);if(label) await item.locator('.photo-pair').evaluate(n=>n.scrollIntoView({block:'center'}));await snapshot(p,label?label+'-coat':'props');const note=item.locator('#coat-note');const marker='未提交：核对翻领内侧';await note.fill(marker);const thumb=btn(item,'查看大图：整件外套');await thumb.scrollIntoViewIfNeeded();const y=await top(p);await thumb.click();const lb=p.locator('#lightbox[open]');await lb.waitFor();await lb.locator('img').evaluate(i=>i.decode());const original=await lb.locator('img').evaluate(i=>[i.naturalWidth,i.naturalHeight,i.clientWidth,i.clientHeight]);assert(original[1]>original[0]);if(!label)await snapshot(p,'original');await lb.locator('img').click();assert(await lb.isVisible());await lb.click({position:{x:3,y:3}});await lb.waitFor({state:'hidden'});assert.equal(await note.inputValue(),marker);assert(Math.abs(await top(p)-y)<2,'Image close lost workspace scroll');assert(await thumb.evaluate(t=>t===document.activeElement),'Image close did not refocus its button');const detail=btn(item,'查看大图：翻领与织纹');await detail.focus();await p.keyboard.press('Enter');await lb.waitFor();await lb.locator('img').evaluate(i=>i.decode());const side=await lb.locator('img').evaluate(i=>[i.naturalWidth,i.naturalHeight]);assert(side[0]>side[1]);if(!label)await snapshot(p,'original-detail');await p.keyboard.press('Escape');await lb.waitFor({state:'hidden'});assert(await detail.evaluate(t=>t===document.activeElement));assert.equal(await note.inputValue(),marker);const noImage=btn(scope,/查看原条目的无图状态/);await noImage.click();assert.equal(await item.locator('img').count(),0);await btn(scope,/显示审稿配图/).click();assert.equal(await item.locator('img').count(),2);mark('Portrait and landscape originals; photo click stays open; actual blank area and Esc dismiss, focus/scroll/unsubmitted note preserved; true empty state compact',{window:label,original,detail:side,scroll:y});return marker}
async function callFlow(p,opts={}){const main=body(p);if(opts.homeButton){await main.locator('[data-focus="home-call"]').click()}else await nav(p,'当天通告');await title(p,'当天通告');const search=main.locator('#call-search');await search.fill('06');assert.equal(await main.locator('[data-call]').count(),2);await search.fill('细节 · 衣领纹理');assert.equal(await main.locator('[data-call]').count(),2);await search.fill('06');const row=main.locator(`[data-call="${CALL}"]`);assert.match(await row.innerText(),/10:00/);const link=btn(row,/06.*衣领纹理/);await link.scrollIntoViewIfNeeded();await link.focus();await body(p).evaluate(n=>{if(n.scrollHeight>n.clientHeight)n.scrollTop=Math.min(n.scrollHeight-n.clientHeight,50)});const y=await top(p);if(opts.requireScroll)assert(y>0,'Expected a nonzero scroll offset in short-window simulation');await p.keyboard.press('Enter');await title(p,/06.*衣领纹理/);for(const s of ['贴近衣领保留卷边与暗部织纹','棕色翻领外套','38°','65%','摄影 A','造型 B','已有反馈'])assert((await main.innerText()).includes(s),s);const ref=btn(main,/现场参考原图/);await ref.click();const lb=p.locator('#lightbox[open]');await lb.waitFor();await lb.locator('img').evaluate(i=>i.decode());assert.deepEqual(await lb.locator('img').evaluate(i=>[i.naturalWidth,i.naturalHeight]),[960,1440]);await p.keyboard.press('Escape');await lb.waitFor({state:'hidden'});await btn(main,/定位衣领标记/).click();assert(await main.locator('.pin').isVisible());await body(p).evaluate(n=>n.scrollTop=0);if(opts.shotShot)await snapshot(p,opts.shotShot);const sg=await geometry(p,opts.label||'desktop','shot');assert(sg.photos.some(ph=>ph.fit==='contain'));if(opts.label==='desktop'||opts.full){await btn(main,'查看北窗主光').click();const aside=p.locator('#inspector');await aside.getByRole('heading',{name:'北窗主光'}).waitFor();assert.equal((await aside.innerText()).split('团队房间未提供').length-1,2);await aside.locator('summary').click();const actual=await aside.innerText();for(const t of ['柔光布','22°','38°','65%','20%','35%','06'])assert(actual.includes(t),t);if(await p.evaluate(()=>matchMedia('(max-width:1180px)').matches))await p.keyboard.press('Escape');await btn(main,'返回此分镜').click();await title(p,/06.*衣领纹理/);mark('Shot → 北窗主光 → native source → same shot: missing team fields distinct from published attachment, angles and shot reference')}await btn(main,'棕色翻领外套').click();const item=main.locator(`[data-record="${COAT}"]`);await item.waitFor();if(opts.note)assert.equal(await item.locator('textarea').inputValue(),opts.note);await body(p).locator('button.back').click();await title(p,/06.*衣领纹理/);await body(p).locator('button.back').click();await title(p,'当天通告');assert.equal(await search.inputValue(),'06');assert(await row.evaluate(n=>n.classList.contains('selected')));assert(await link.evaluate(n=>n===document.activeElement),'Did not restore focus to originating row action');assert(Math.abs(await top(p)-y)<2,'Notice return lost scroll');mark('Call → 06 → reference, annotation, same coat → shot → originally selected 10:00 call',{window:opts.label,scroll:y,restoredQuery:'06',record:COAT,call:CALL})}
async function deliver(p, label){await nav(p,'交付');const main=body(p),purpose=main.locator('#deliver-purpose'),source=main.locator('#deliver-source'),ann=main.locator('#deliver-ann');await purpose.waitFor();const opts=async v=>v.locator('option').evaluateAll(els=>els.map(e=>({label:e.textContent,value:e.value})));const purposes=await opts(purpose),sources=await opts(source);assert(purposes.length>=2&&sources.length>=2);const local=sources.find(o=>o.label.includes('本地'));const team=sources.find(o=>o.label.includes('团队'));assert(local&&team);await source.selectOption(local.value);assert.match(await main.locator('.paper').innerText(),/本地/);await source.selectOption(team.value);assert.match(await main.locator('.paper').innerText(),/团队/);const use=purposes.find(o=>/审阅|内部/.test(o.label))||purposes[1];await purpose.selectOption(use.value);assert.match(await main.locator('.paper').innerText(),/团队内部审阅/);await purpose.selectOption(purposes.find(o=>o.label.includes('现场助理')).value);let n=p.locator('#deliver-ann');const setAnn=async yes=>{const tag=await n.evaluate(e=>e.tagName);if(tag==='SELECT'){let a=await opts(n);let x=a.find(z=>yes?/^(?:包含|含|显示)|内部批注/.test(z.label)&&!/^不/.test(z.label):/不含|不包含|不显示|隐藏|干净/.test(z.label));if(!x)x=yes?a.at(-1):a[0];await n.selectOption(x.value)}else if(yes){await n.check()}else await n.uncheck()};await setAnn(false);if(label)await previewScope(p,label,'assistant');const noNotes=await main.locator('.paper').innerText();await setAnn(true);await purpose.selectOption(purposes.find(o=>o.label.includes('客户')).value);if(label)await previewScope(p,label,'client');assert(!/衣领补拍：|负责人已核对：/.test(await main.locator('.paper').innerText()),'Client-confirmation paper contains internal comments');const clientDownload=p.waitForEvent('download');await main.getByRole('button',{name:'下载演示稿'}).click();const clientFile=await clientDownload;const clientRaw=fs.readFileSync(await clientFile.path(),'utf8');assert(!/衣领补拍：|负责人已核对：/.test(clientRaw),'client download contains internal comments');await purpose.selectOption(use.value);const withNotes=await main.locator('.paper').innerText();assert.notEqual(noNotes,withNotes);assert.match(withNotes,/衣领补拍|负责人已核对/);await body(p).evaluate(n=>n.scrollTop=0);if(!label)await snapshot(p,'delivery');await main.locator('.paper .time-print').first().evaluate(n=>n.scrollIntoView({block:'start'}));if(!label)await snapshot(p,'delivery-contents');const exp=main.getByRole('button',{name:/演示导出|导出演示|下载.*HTML|导出.*HTML|下载.*演示/}).first();await exp.waitFor();const dl=p.waitForEvent('download');await exp.click();const d=await dl;assert.match(d.suggestedFilename(),/\.html?$/i);const dump=fs.readFileSync(await d.path(),'utf8');const printPage=await p.context().newPage();await printPage.setContent(dump);const downloaded=await printPage.locator('body').innerText();assert.match(downloaded,/秋冬服装型录/);assert.match(downloaded,/10:00/);assert.match(downloaded,/衣领补拍|负责人已核对/);await printPage.close();mark('Selected source/purpose and including internal notes before downloading demo HTML',{purposeCount:purposes.length,sourceCount:sources.length,clientDownloadExcludesNotes:true,includesExistingDiscussion:true,fileBytes:Buffer.byteLength(dump)});}
async function comparison(browser){const p=await browser.newPage({viewport:{width:1600,height:670},deviceScaleFactor:1});const data=name=>'data:image/png;base64,'+fs.readFileSync(path.join(out,'proto-'+name+'.png')).toString('base64');await p.setContent(`<meta charset="utf-8"><style>*{box-sizing:border-box}body{margin:0;padding:24px;background:#e6e1d8;color:#292e27;font:17px/1.5 'Microsoft YaHei',sans-serif}h1{font-size:23px;margin:0 0 12px}section{display:grid;grid-template-columns:1.406fr 1fr;gap:15px}figure{margin:0}img{width:100%;display:block;border:1px solid #c6c7bc}figcaption{margin-bottom:6px}small{color:#5d645b}</style><h1>同一件棕色翻领外套 · 正文可用空间</h1><section><figure><figcaption>宽屏 1920 × 1000 CSS px</figcaption><img src="${data('props')}"></figure><figure><figcaption>笔记本内容窗 1366 × 680 CSS px</figcaption><img src="${data('notebook-props')}"></figure></section><p><small>两侧都是实际截图，按相同倍数等比缩小。内容窗模拟，不代表已操作实体笔记本。</small></p>`);await p.locator('img').evaluateAll(xs=>Promise.all(xs.map(i=>i.decode())));await p.screenshot({path:path.join(out,'proto-comparison.png')});report.images.push('proto-comparison.png');await p.close()}
async function run(){const browser=await chromium.launch({executablePath:chrome,headless:true,args:['--disable-background-networking','--no-proxy-server']});try{const [ctx,p]=await inside(browser,1920,1000);stage='project home';await snapshot(p,'home');await picker(p);const home=await body(p).innerText();for(const t of ['12 月 02 日','衣领近景通告','开拍前核对'])assert(home.includes(t),t);await geometry(p,'desktop','home');stage='garment';const note=await noteFlow(p);await geometry(p,'desktop','props');stage='call → shot → garment → return';await nav(p,'项目首页');await callFlow(p,{homeButton:true,shotShot:'shot',label:'desktop',note});stage='delivery';await deliver(p);await ctx.close();for(const [width,height,dpr,label] of [[1366,680,1,'notebook'],[1536,800,1.25,'125%-equivalent'],[1280,667,1.5,'150%-equivalent'],[640,520,1,'narrow'],[640,290,1,'short-scroll-test']]){stage='width '+label;const [c,page]=await inside(browser,width,height,dpr);await nav(page,'拍摄准备');await title(page,'服化道');await page.locator('.photo-pair img').evaluateAll(xs=>Promise.all(xs.map(i=>i.decode())));const g=await geometry(page,label,'props');assert(g.photos.length===2&&g.photos.every(x=>x.fit==='contain'&&x.box[0]>70));if(label==='notebook'){await page.locator('#coat-record').evaluate(n=>n.scrollIntoView({block:'start'}));await snapshot(page,'notebook-props');const name=page.locator('#coat-record .record-title');const y=await top(page);await name.click();await page.locator('#inspector').getByRole('heading',{name:'棕色翻领外套'}).waitFor();await page.keyboard.press('Escape');await page.locator('#inspector').waitFor({state:'hidden'});const inspectorResult={scrollBefore:y,scrollAfter:await top(page),actualFocus:await page.evaluate(()=>document.activeElement?.dataset.focus)};mark('1366: select the coat name, read its inspector and Esc to exact entry point',inspectorResult);assert.equal(inspectorResult.scrollAfter,y);assert.equal(inspectorResult.actualFocus,'coat-name')}if(label==='short-scroll-test'){const item=page.locator('#coat-record'),memo=item.locator('#coat-note'),thumb=btn(item,'查看大图：整件外套');await memo.fill('留在同一件衣服上');await thumb.evaluate(n=>{n.scrollIntoView({block:'center'});n.focus({preventScroll:true})});const y=await top(page);assert(y>0);await page.keyboard.press('Enter');await page.locator('#lightbox[open]').waitFor();await page.keyboard.press('Escape');await page.locator('#lightbox').waitFor({state:'hidden'});assert.equal(await top(page),y);assert.equal(await memo.inputValue(),'留在同一件衣服上');assert(await thumb.evaluate(n=>n===document.activeElement));mark('Short viewport: actual nonzero scroll, keyboard focus and draft survive lightbox open/close',{scroll:y})}await callFlow(page,{label,requireScroll:label==='short-scroll-test',shotShot:label==='notebook'?'notebook-shot':null});await c.close()}stage='comparison';await comparison(browser);assert.deepEqual(report.networkRequests,[]);assert.deepEqual(report.errors,[]);report.status='PASS';persist();console.log('PASS',report.checks.length,'checks;',report.windows.length,'layouts;',report.images.length,'screenshots.');}finally{await browser.close()}}
(process.argv.includes('--review')?runReview():run()).catch(e=>{report.status='FAIL';report.failedStage=stage;report.reason=String(e.message).split('\n').slice(0,4).join(' ');persist();console.error(stage,report.reason);process.exitCode=1});
async function previewScope(page, label, purpose) {
  const main = body(page);
  await main.evaluate(n => n.scrollTop = 0);
  await sleepFrame(page);
  const controls = await main.locator('.delivery-options select').evaluateAll(elements => elements.map(el => {
    const r = el.getBoundingClientRect();
    return { label: el.labels[0].childNodes[0].textContent.trim(), selection: el.selectedOptions[0].textContent,
      fullyVisible: r.top >= 0 && r.bottom <= innerHeight && r.left >= 0 && r.right <= innerWidth,
      position: [r.left, r.top, r.right, r.bottom].map(Math.round) };
  }));
  assert.equal(controls.length, 3);
  assert(controls.every(c => c.fullyVisible), `Preview requires scrolling to identify recipient, source or notes: ${JSON.stringify(controls)}`);
  assert.match(controls[0].selection, purpose === 'client' ? /客户/ : /助理/);
  assert.match(controls[1].selection, /团队/);
  assert.match(controls[2].selection, /不包含/);
  await geometry(page, label, 'delivery-' + purpose);
  const paper = main.locator(`[data-delivery="${purpose}"]`);
  const paperText = await paper.innerText();
  const firstSection = await paper.locator('section h3').first().innerText();
  if(purpose === 'client') {
    assert.match(firstSection, /拍摄方向/);
    assert.doesNotMatch(paperText, /仅限棚内拍摄|衣领补拍：|负责人已核对：/);
  } else {
    assert.match(firstSection, /现场时间表/);
    assert.match(paperText, /10:00/);
    assert.match(paperText, /仅限棚内拍摄/);
  }
  await snapshot(page, label + (purpose === 'client' ? '-client' : '-delivery'));
  mark('Recipient, version, and notes visible in first viewport', {window: label, purpose, firstSection, controls});
}

async function checkControlWidth(page, area, label, selector) {
  const positions = await body(page).locator(selector).evaluateAll(els => els.map(el => {
    const r = el.getBoundingClientRect();
    return {name: el.getAttribute('aria-label') || el.textContent.trim(), left: Math.round(r.left), right: Math.round(r.right),
      reachable: r.width > 0 && r.left >= 0 && r.right <= innerWidth + 1};
  }));
  assert(positions.length > 0 && positions.every(p => p.reachable), `Offscreen ${area} action: ${JSON.stringify(positions)}`);
  assert.equal(await body(page).evaluate(n => n.scrollLeft), 0);
  mark('Main actions visible on horizontal axis', {window: label, area, positions});
}

async function checkVenue(page, label) {
  await nav(page, '项目首页');
  await btn(body(page), /北窗摄影棚.*许可/).click();
  const name = btn(body(page), '北窗摄影棚');
  await name.scrollIntoViewIfNeeded();
  const scroll = await top(page);
  await name.click();
  const aside = page.locator('#inspector');
  await aside.getByRole('heading', {name:'北窗摄影棚'}).waitFor();
  assert.match(await aside.innerText(), /仅限棚内拍摄/);
  await page.keyboard.press('Escape');
  await aside.waitFor({state:'hidden'});
  assert(await name.evaluate(el => el === document.activeElement));
  assert.equal(await top(page), scroll);
  mark('Venue name opens actual record details; Esc returns to same name and scroll', {window:label, scroll});
}

async function runReview() {
  const browser = await chromium.launch({executablePath:chrome, headless:true, args:['--disable-background-networking','--no-proxy-server']});
  try {
    report.browserVersion = browser.version();
    for (const [label, width, height] of [['wide',1920,1000],['compact',897,418]]) {
      stage = label + ' home';
      const [context,page] = await inside(browser,width,height);
      await snapshot(page,label + '-home');
      await geometry(page,label,'home');
      await checkControlWidth(page, 'home', label, '[data-focus="home-coat"],[data-focus="home-call"]');
      const firstActions = await body(page).locator('.home-actions button').evaluateAll(nodes => nodes.map(n => {
        const r = n.getBoundingClientRect();
        return {name:n.textContent, bottom:Math.round(r.bottom), fullyVisible:r.top>=0 && r.bottom<=innerHeight};
      }));
      assert.equal(firstActions.length, 2);
      assert.match(firstActions[0].name, /10:00.*衣领近景通告/);
      assert.match(firstActions[1].name, /棕色翻领外套/);
      assert(firstActions.every(action=>action.fullyVisible), JSON.stringify(firstActions));
      mark('Home shows the specific next call and garment task in its first viewport',{window:label,firstActions});
      await picker(page);
      await checkVenue(page,label);
      stage = label + ' coat';
      await nav(page,'项目首页');
      const note = await noteFlow(page,label);
      const layout = await geometry(page,label,'coat');
      assert.equal(layout.photos.length,2);
      assert(layout.photos.every(photo => photo.fit === 'contain'));
      await checkControlWidth(page,'coat',label,'#coat-record .record-title,.photo-pair button,#save-coat');
      await verifyQuickPhotoSwitch(page,label);
      await verifyInspectorScope(page,label);
      stage = label + ' call, shot, light, coat, return';
      await nav(page,'项目首页');
      await callFlow(page,{label,homeButton:true,full:true,requireScroll:label==='compact',note,shotShot:label+'-shot'});
      await checkControlWidth(page,'call',label,'.time-row [data-act^="call-shot"]');
      stage = label + ' reorder';
      await verifyOrder(page,label);
      stage = label + ' delivery';
      await deliver(page,label);
      stage = label + ' directory';
      await verifyDirectory(page,label);
      await context.close();
    }
    await compareViewports(browser);
    assert.deepEqual(report.errors,[]);
    assert.deepEqual(report.networkRequests,[]);
    report.status='PASS';persist();
    console.log('PASS',report.checks.length,'checks;',report.windows.length,'layouts;',report.images.length,'screenshots.');
  } finally { await browser.close(); }
}
async function verifyOrder(page, label) {
  const shotId = 'c322c3c7-19b1-486a-a4ed-8c44613e6c13';
  const main = body(page);
  await nav(page, '镜头与分镜');
  const toggle = main.locator('[data-act="order-sample"]');
  const row = main.locator(`[data-act="shot:${shotId}"]`);
  assert.match(await row.innerText(), /06[\s\S]*衣领纹理/);
  await toggle.click();
  assert.match(await row.innerText(), /03[\s\S]*衣领纹理/);
  await nav(page, '当天通告');
  const search = main.locator('#call-search');
  await search.fill('06');
  assert.equal(await main.locator('[data-call]').count(), 0);
  for(const query of ['衣领纹理', '03']) {
    await search.fill(query);
    assert.equal(await main.locator('[data-call]').count(), 2);
  }
  const call = main.locator(`[data-call="${CALL}"]`);
  await btn(call, /03.*衣领纹理/).click();
  await title(page, /03.*衣领纹理/);
  assert.equal(await page.evaluate(() => history.state.shot), shotId);
  await btn(main, /第 03 镜现场参考原图/).waitFor();
  assert.match(await main.locator('#discussion').innerText(), /衣领补拍/);
  await btn(main, '棕色翻领外套').click();
  const coat = main.locator(`[data-record="${COAT}"]`);
  assert.match(await coat.locator(`[data-act="shot:${shotId}"]`).innerText(), /03.*衣领纹理/);
  await main.locator('button.back').click();
  await title(page, /03.*衣领纹理/);
  await main.locator('button.back').click();
  await title(page, '当天通告');
  assert.equal(await search.inputValue(), '03');
  assert(await call.evaluate(n => n.classList.contains('selected')));
  await nav(page, '镜头与分镜');
  await toggle.click();
  assert.match(await row.innerText(), /06[\s\S]*衣领纹理/);
  await nav(page, '当天通告');
  await search.fill('06');
  assert.equal(await main.locator('[data-call]').count(), 2);
  mark('Move current team shot from 06 to 03 and restore: same call, coat, shot, discussion and reference', {window:label, shotId, callId:CALL, coatId:COAT});
}

async function compareViewports(browser) {
  const scale=0.56;
  const page=await browser.newPage({viewport:{width:1660,height:666},deviceScaleFactor:1});
  const makeFigure=(name,width,caption) => {
    const data=fs.readFileSync(path.join(out,'proto-'+name+'.png')).toString('base64');
    return `<figure style="width:${width * scale}px"><figcaption>${caption}</figcaption><img src="data:image/png;base64,${data}"></figure>`;
  };
  await page.setContent(`<meta charset="utf-8"><style>*{box-sizing:border-box}body{margin:0;padding:24px;color:#29372d;background:#eeebe4;font:16px/1.5 'Microsoft YaHei',sans-serif}h1{font-size:22px;margin:0 0 11px}main{display:flex;align-items:flex-start;gap:18px}figure{margin:0}figcaption{margin-bottom:6px}img{display:block;width:100%;outline:1px solid #c0c6b7}</style><h1>棕色翻领外套 · 同一条目</h1><main>${makeFigure('wide-coat',1920,'台式机宽窗 · 1920 × 1000')}${makeFigure('compact-coat',897,'笔记本内容区模拟 · 897 × 418')}</main>`);
  await page.locator('img').evaluateAll(imgs=>Promise.all(imgs.map(img=>img.decode())));
  const name='proto-coat-widths.png';
  await page.screenshot({path:path.join(out,name)});
  report.images.push(name);
  await page.close();
}
async function verifyDirectory(page, label) {
  const groups = [
    ['拍摄简报', [['创意简报','拍摄简报'],['项目资料','项目资料']]],
    ['视觉方向', [['参考图','参考图'],['情绪板','情绪板']]],
    ['镜头与分镜', [[null,'镜头与分镜']]],
    ['拍摄准备', ['服化道','设备','人员','场地','灯位图','预算','文件'].map(name=>[name,name])],
    ['当天通告', [['时间表','当天通告'],['拍摄档期','拍摄档期']]],
    ['交付', [['摄影提案','摄影提案'],['交付预览','交付预览']]]
  ];
  const visited = [];
  for(const [section, entries] of groups) {
    await nav(page,section);
    for(const [tab,heading] of entries) {
      if(tab) await btn(body(page).locator('.pill-tabs'),tab).click();
      assert.equal(await body(page).locator('h1').innerText(),heading);
      assert.equal((await page.locator('#rail [aria-current="page"]').innerText()).trim(),section);
      if(tab) assert.equal((await body(page).locator('.pill-tabs [aria-current="page"]').innerText()).trim(),tab);
      assert(!await page.locator('#inspector').isVisible());
      visited.push({section,tab,heading});
    }
  }
  assert.equal(visited.length,16);
  mark('All 15 mapped areas plus delivery preview reachable with matching sidebar, tab, heading and inspector', {window:label,visited});
}

async function verifyInspectorScope(page,label) {
  const main=body(page), inspector=page.locator('#inspector');
  await btn(main,'棕色翻领外套').click();
  await inspector.getByRole('heading',{name:'棕色翻领外套'}).waitFor();
  const search=main.locator('#prop-search');
  await search.fill('没有这个条目');
  await inspector.waitFor({state:'hidden'});
  assert.equal(await main.locator('#coat-record').count(),0);
  assert(!await page.locator('#inspector-toggle').isVisible());
  await search.fill('');
  await main.locator('#coat-record').waitFor();
  await nav(page,'镜头与分镜');
  await btn(main,/开场 · 全身轮廓/).click();
  await title(page,/全身轮廓/);
  assert(!await inspector.isVisible());
  assert(!await page.locator('#inspector-toggle').isVisible());
  assert(!await btn(main,'镜头详情').count());
  mark('Missing garment and unrelated shot cannot retain the previous inspector', {window:label});
}

async function verifyQuickPhotoSwitch(page,label) {
  const record=body(page).locator('#coat-record');
  await btn(record,'查看大图：整件外套').click();
  const box=page.locator('#lightbox');
  await box.locator('img').evaluate(img=>img.decode());
  await page.evaluate(()=>{
    document.querySelector('#lightbox button').click();
    document.querySelector('[data-focus="image-cloth"]').focus();
  });
  await sleepFrame(page);
  assert.equal(await page.evaluate(()=>document.activeElement?.dataset.focus),'image-cloth');
  await page.keyboard.press('Enter');
  await box.waitFor();
  assert.match(await box.locator('img').getAttribute('src'),/coat-detail\.jpg$/);
  await page.keyboard.press('Escape');
  await box.waitFor({state:'hidden'});
  mark('Quick focus switch opens the requested second photograph after closing the first', {window:label});
}
