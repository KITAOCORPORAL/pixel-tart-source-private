'use strict';
const el=id=>document.getElementById(id);
const root=el('workspace'), content=el('content'), rail=el('rail'), aside=el('inspector'), layout=el('layout'), modal=el('modal'), lightbox=el('lightbox');
const clean=value=>String(value??'').replace(/[&<>"']/g,s=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'})[s]);
const mark={home:'<path d="m3 11 9-7 9 7M5 10v10h14V10M10 20v-6h4v6"/>',brief:'<path d="M6 3h9l4 4v14H6zM14 3v5h5M9 12h7m-7 4h7"/>',visual:'<rect x="3" y="4.5" width="18" height="15" rx="2"/><circle cx="9" cy="9" r="1.4"/><path d="m3 16 6-4 4 3 3-4 5 5"/>',shots:'<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M3 9h18m-14-4v4m9-4v4m-9 5h4m-4 2h7"/>',prep:'<path d="M5 8h14l2 4v8H3v-8zM3 12h18M9 8V5h6v3m-6 7h6"/>',timeline:'<rect x="4" y="5" width="16" height="16" rx="2"/><path d="M8 3v5m8-5v5M4 10h16m-12 5h8"/>',deliver:'<path d="m12 4 4 4m-4-4L8 8m4-4v11m-7-3v7h14v-7"/>',people:'<circle cx="9" cy="8" r="3"/><path d="M3 20v-2a6 6 0 0 1 12 0v2m1-15a3 3 0 0 1 0 6m5 9v-2a5 5 0 0 0-3.5-4.8"/>',detail:'<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M15 5v14m3-10h.1m-.1 3h.1m-.1 3h.1"/>',menu:'<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M9 5v14M6 9h.1M6 12h.1M6 15h.1"/>',next:'<path d="m9 6 6 6-6 6"/>',back:'<path d="M19 12H5m0 0 5 5m-5-5 5-5"/>',close:'<path d="m6 6 12 12M18 6 6 18"/>',pin:'<path d="M20 10c0 5-8 10-8 10S4 15 4 10a8 8 0 1 1 16 0z"/><circle cx="12" cy="10" r="2.5"/>',light:'<path d="M9 18h6m-5 3h4m0-7c.5-1.6 3-2.8 3-6a5 5 0 0 0-10 0c0 3 2.5 4.4 3 6"/>',arrow:'<path d="M5 12h14m-5-5 5 5-5 5"/>',chat:'<path d="M4 5h16v12H9l-5 3zM8 9h8m-8 4h6"/>',clock:'<circle cx="12" cy="12" r="8"/><path d="M12 7v5l3 2"/>',expand:'<path d="M4 10V4h6m4 0h6v6m0 4v6h-6m-4 0H4v-6"/>',check:'<path d="m5 12 4 4 9-9"/>',budget:'<rect x="4" y="5" width="16" height="15" rx="2"/><path d="M7 9h10M8 13h2m4 0h2m-8 3h2m4 0h2"/>',files:'<path d="M3 7h7l2 2h9v10H3z"/>',save:'<path d="M4 4h13l3 3v13H4zM8 4v6h8V4m-8 16v-6h8v6"/>'};
function icon(name){return `<svg class="ico" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${mark[name]||mark.next}</svg>`}
const SHOT='c322c3c7-19b1-486a-a4ed-8c44613e6c13', COAT='ec60e0ca-f2f3-49e1-a1dd-ae9249971872', FIRST='ecec2607-e373-424a-a052-ed9df5cdfb5d', CALL='8eae5099-9495-4334-bf9d-90cc9ccffc21';
const app={title:'秋冬服装型录',subtitle:'首轮样例｜北窗衣领',date:'2026-12-02',studio:'北窗摄影棚',permit:'合成场地验收｜仅限棚内拍摄｜摄影通告试用'};
const callRows=[{id:FIRST,title:'试装与校灯',start:'09:30',end:'10:00',where:'A 棚',who:'造型 B',shot:SHOT},{id:CALL,title:'衣领近景通告',start:'10:00',end:'10:45',where:'A 棚北窗',who:'摄影 A',shot:SHOT}];
const shots=[['82d28cb7-4188-40f2-84dd-418785fd4cbf','开场 · 全身轮廓'],['2e609b82-6044-4ff7-8b6f-624f2a6b016b','步行 · 正面动态'],['92257d75-4145-4526-80bb-447178acf5d5','侧身 · 剪裁线条'],['fdeafe62-7873-4ede-9849-b23ff9d77bc4','半身 · 面料叠穿'],['b65aa363-02b3-4056-8ae7-d4569535e7b4','收尾 · 背面轮廓'],[SHOT,'细节 · 衣领纹理']];
const teamShotOrder=shots.map(([id])=>id);
const originalShotOrder=teamShotOrder.filter(id=>id!==SHOT);
originalShotOrder.splice(2,0,SHOT);
let teamOrderPreview=false;
const notes=[['成员','衣领补拍：请复核翻领外沿与暗部织纹。'],['负责人','负责人已核对：补拍时保留同一衣领卷边和暗部织纹。']];
const images={collar:{src:'media/collar-reference.jpg',label:'秋冬衣领 · 造型参考',owner:'项目参考图 · 第 06 镜主参考'},look:{src:'media/project-silhouette.jpg',label:'白底样张 · 外套轮廓',owner:'项目参考图 · 整体氛围'},motion:{src:'media/project-motion.jpg',label:'风中发丝 · 姿态参考',owner:'项目参考图 · 整体氛围'},coat:{src:'media/coat-full.jpg',label:'整件外套',owner:'服装条目 · 馆藏演示图'},cloth:{src:'media/coat-detail.jpg',label:'翻领与织纹',owner:'服装条目 · 同一馆藏照片的横幅细节'}};
const areas=[['home','项目首页','home'],['brief','拍摄简报','brief'],['visual','视觉方向','visual'],['shots','镜头与分镜','shots'],['props','拍摄准备','prep'],['timeline','当天通告','timeline'],['deliver','交付','deliver']];
const groups={overview:'brief',brief:'brief',visual:'visual',mood:'visual',shots:'shots',shot:'shots',props:'props',gear:'props',crew:'props',venue:'props',lighting:'props',budget:'props',files:'props',timeline:'timeline',schedule:'timeline',document:'deliver',deliver:'deliver',home:'home'};
const tabs={brief:[['brief','创意简报'],['overview','项目资料']],visual:[['visual','参考图'],['mood','情绪板']],props:[['props','服化道'],['gear','设备'],['crew','人员'],['venue','场地'],['lighting','灯位图'],['budget','预算'],['files','文件']],timeline:[['timeline','时间表'],['schedule','拍摄档期']],deliver:[['deliver','交付预览'],['document','摄影提案']]};
const profiles={team:{label:'团队稿',desc:'项目 #f5770f0c · 北窗摄影棚 · 12 月 2 日 · 团队版本 r10',copy:'团队稿 · 审稿副本'},local:{label:'本地稿',desc:'项目 #f5770f0c · 北窗摄影棚 · 12 月 2 日 · 桌面保存稿',copy:'本地稿 · 审稿副本'}};
const memory=new Map();let sequence=Date.now(); let current=null, source='team', inspect=null, paneOrigin=null, navOpen=false, lightReturn=null, lightPointer=false, modalReturn=null, resizePin=null;
const filters={timeline:'',props:''}; const selections={time:null,prop:null};
const documentStore={team:null,local:null};const provisional={team:[],local:[]};let showExample=true, showAnnotation=false;
const delivery={format:'assistant',annotation:false,source:null};
function sampleStorage(key,def){try{return JSON.parse(localStorage.getItem('guangjing-center-review-20261207:'+key)||'null')??def}catch{return def}}
function setSampleStorage(key,val){try{localStorage.setItem('guangjing-center-review-20261207:'+key,JSON.stringify(val));return true}catch{return false}}
const saved=sampleStorage('notes',{});const drafts={team:saved.team??'',local:saved.local??''};
const savedPaper=sampleStorage('paper',{});const paperDraft={team:savedPaper.team??'',local:savedPaper.local??''};
function checkRole(){return source==='team'}
function reply(msg){el('announce').textContent=msg}
function shotNo(id,src=source){const order=src==='local'||teamOrderPreview?originalShotOrder:teamShotOrder;const i=order.indexOf(id);return i<0?'—':String(i+1).padStart(2,'0')}
function shotLink(id,src=source){const title=shots.find(x=>x[0]===id)?.[1];return title?`${shotNo(id,src)} · ${title}`:'未关联镜头'}
function sourceLabel(){return source==='team'&&teamOrderPreview?'团队稿 · 镜序试排':profiles[source].copy}
function routeHash(s=current){const q=new URLSearchParams();if(s.source==='local')q.set('source','local');if(s.view==='shot'&&s.shot&&s.shot!==SHOT)q.set('shot',s.shot);return '#'+s.view+(q.size?'?'+q:'')}
function routeFromHash(){const [view,q]=location.hash.slice(1).split('?'),query=new URLSearchParams(q),id=query.get('shot');return {key:++sequence,view:groups[view]?view:'home',source:query.get('source')==='local'?'local':'team',label:null,shot:shots.some(x=>x[0]===id)?id:SHOT}}
function remember(){if(!current)return;const view=current.view,focus=document.activeElement?.closest?.('[data-focus]')?.dataset.focus??null;memory.set(current.key,{top:root.scrollTop,focus,inspect,paneOrigin,showAnnotation,query:filters[view],time:selections.time,prop:selections.prop})}
function viewState(s,{restore=false,entryFocus=null}={}){
 const info=restore?memory.get(s.key):null;
 current=s;source=s.source;if(s.view==='shot')selectedShot=s.shot||SHOT;
 if(info&&s.view==='timeline'){filters.timeline=info.query;selections.time=info.time}
 if(info&&s.view==='props'){filters.props=info.query;selections.prop=info.prop}
 inspect=info?.inspect??null;paneOrigin=info?.paneOrigin??null;showAnnotation=info?.showAnnotation??false;navOpen=false;
 render();
 root.scrollTop=info?.top??0;
 if(info?.focus)focusKey(info.focus);else if(entryFocus){focusKey(entryFocus);document.activeElement?.scrollIntoView?.({block:'nearest',inline:'nearest'})}else focusKey('view-title');
}
function focusKey(key){const item=[...document.querySelectorAll('[data-focus]')].find(x=>x.dataset.focus===key);item?.focus({preventScroll:true})}
function goto(view,{label=null,focus=null,src=source}={}){if(!groups[view])return;if(current?.view===view&&source===src&&!label){setNav(false);return}remember();const s={key:++sequence,view,source:src,label,...(view==='shot'?{shot:selectedShot}:{})};history.pushState(s,'',routeHash(s));viewState(s,{entryFocus:focus});}
function back(fallback){if(current.label)history.back();else goto(fallback||'home')}
function setNav(value){navOpen=value;layout.classList.toggle('with-nav',value);el('nav-toggle').setAttribute('aria-expanded',String(value));el('veil').hidden=!value}
function escHtmlLabel(parts){return parts.filter(Boolean).map(clean).join(' · ')}
function b(label,action,{icon:ico,primary=false,focus,cls='btn',tip,disabled=false,extra=''}={}){return `<button type="button" class="${cls}${primary?' primary':''}" data-act="${clean(action)}"${focus?` data-focus="${clean(focus)}"`:''}${tip?` title="${clean(tip)}"`:''}${disabled?' disabled':''}${extra}>${ico?icon(ico):''}${clean(label)}</button>`}
function badge(t,kind=''){return `<span class="badge ${kind}">${clean(t)}</span>`}
function facts(entries){return `<dl class="facts">${entries.map(([key,val])=>`<div class="fact"><dt>${clean(key)}</dt><dd>${val}</dd></div>`).join('')}</dl>`}
function h1(eyebrow,title,tools='',fallback=null){return `<header class="page-top"><div>${current.label||fallback?b(current.label??'返回分镜清单','back:'+ (fallback||'home'),{icon:'back',cls:'back',focus:'back'}):''}<div class="eyebrow">${clean(eyebrow)}</div><h1 data-focus="view-title" tabindex="-1">${clean(title)}</h1></div>${tools?`<div class="bar top-controls">${tools}</div>`:''}</header>`}
function groupTabs(group){return `<nav class="pill-tabs" aria-label="${clean(areas.find(x=>x[0]===group)?.[1])}分区">${tabs[group].map(([key,title])=>b(title,`go:${key}`,{cls:'',focus:`tab-${key}`,extra:key===current.view?' aria-current="page"':''})).join('')}</nav>`}
function richLabel(title,text){return `<div class="small-stack"><h3>${clean(title)}</h3><div class="doc-text">${clean(text)}</div></div>`}
function imageOwner(image){return image.owner.replace('第 06 镜','第 '+shotNo(SHOT)+' 镜')}
function picture(id,cls='photo-frame'){const x=images[id];return `<button type="button" class="${cls}" data-act="photo:${id}" data-focus="image-${id}" aria-label="查看大图：${clean(x.label)}"><span class="${cls==='photo-frame'?'image-box':''}"><img src="${x.src}" alt="${clean(x.label)}"></span><span class="cap">${clean(x.label)}<small class="photo-owner">${clean(imageOwner(x))}</small></span></button>`}
function ruled(label,sub,action,{ico,lead}={}){return `<button type="button" class="ruled-item" data-act="${clean(action)}">${lead?`<span class="home-time">${clean(lead)}</span>`:icon(ico||'brief')}<span><b>${clean(label)}</b><small>${clean(sub)}</small></span><span class="navarrow">${icon('next')}</span></button>`}
function renderHome(){return `<section class="hero"><div class="hero-copy"><div class="eyebrow">项目首页 <span aria-hidden="true">/</span> <span>${clean(app.subtitle)}</span></div><h1 data-focus="view-title" tabindex="-1">${app.title}</h1><p class="hero-date"><time datetime="2026-12-02">2026 年 12 月 02 日</time> · 北窗摄影棚<br><span class="small">现场通告使用 UTC</span></p><div class="bar">${badge(sourceLabel(),source==='local'?'local':'')}${badge('草稿','neutral')}</div><div class="bar home-actions">${b('下一场 10:00 · 衣领近景通告','call:'+CALL,{primary:true,icon:'timeline',focus:'home-call'})}${b('核对服化道 · 棕色翻领外套','open-coat',{icon:'prep',focus:'home-coat'})}</div></div><figure class="hero-photo"><img src="${images.collar.src}" alt="秋冬衣领造型参考"><figcaption>项目参考图 · 衣领造型</figcaption></figure></section>
 <div class="home-sections"><section><div class="record-top"><h2>当天通告</h2><span class="small muted">审稿情境：试装与校灯后</span></div>${ruled('衣领近景通告','下一场 · 10:00–10:45 · A 棚北窗 · 摄影 A','call:'+CALL,{lead:'10:00'})}${ruled('试装与校灯','前一时段 · 09:30–10:00 · A 棚 · 造型 B','call:'+FIRST,{lead:'09:30'})}</section><section><h2>开拍前核对</h2>${ruled('棕色翻领外套','已确认 · 原条目未附实物照片','open-coat',{ico:'prep'})}${ruled('北窗主光',source==='team'?'朝向 38° · 核对附件与镜头':'原生来源 · 朝向 22°','light',{ico:'light'})}${ruled('北窗摄影棚',source==='team'?'棚内拍摄许可已记录':'本地稿许可未填写','open-venue',{ico:'pin'})}</section></div>`}
function renderBrief(){return `${h1('筹备 / 拍摄简报',current.view==='overview'?'项目资料':'拍摄简报')}${groupTabs('brief')}<section class="sheet vertical">${current.view==='overview'?facts([['拍摄日期','2026-12-02'],['项目','秋冬服装型录'],['拍摄地','北窗摄影棚'],['协作对象','摄影 A、造型 B'],['项目状态','草稿'],['日历预约','未绑定']]):`${richLabel('拍摄目标','为秋冬外套拍出衣领和织纹')}${richLabel('画面关键词','侧逆光、深棕、留白')}${richLabel('客户要求','织纹要可见')}${richLabel('必拍','衣领近景')}${richLabel('交付用途','摄影型录')}`}</section>`}
function renderVisual(){return `${h1('筹备 / 视觉方向',current.view==='mood'?'情绪板':'参考图')}${groupTabs('visual')}${current.view==='mood'?`<section class="canvas-mood"><figure><img src="${images.collar.src}" alt="侧光下的衣领参考"><figcaption class="small muted">项目参考图 · 同一图片，情绪板呈现</figcaption></figure><div><h2>秋冬 · 侧光色组</h2><div class="palette" aria-label="审稿版色板"><span style="background:#2f3028"></span><span style="background:#664d37"></span><span style="background:#9c7354"></span><span style="background:#c9b792"></span></div><p class="muted">侧逆光、深棕、留白</p></div></section>`:`<div class="photo-grid">${['look','collar','motion'].map(id=>picture(id,'photo-tile')).join('')}</div>`}`}
function renderProps(){
 const cleanDraft=drafts[source]===(saved[source]??'');const showCoat=!filters.props||'棕色翻领外套 服装 已确认 自有 衣领'.includes(filters.props.trim());const showEmpty=showExample&&(!filters.props||'无图条目示例 服装'.includes(filters.props.trim()));
 return `${h1('筹备 / 拍摄准备','服化道',b('服装详情','inspect:coat',{icon:'detail',focus:'coat-detail'}))}${groupTabs('props')}
 <div class="filters"><label class="sr" for="prop-search">筛选服化道</label><input id="prop-search" type="search" value="${clean(filters.props)}" placeholder="筛选服装或状态" data-focus="prop-search"><div class="grow"></div><button type="button" class="link" data-act="example" aria-pressed="${showExample}">${showExample?'查看原条目的无图状态':'显示审稿配图'}</button></div>
 <div id="prop-results">${showCoat?`<article id="coat-record" data-record="${COAT}" class="record${selections.prop===COAT?' selected':''}"><div class="record-top"><div><button type="button" class="record-title" data-act="inspect:coat" data-focus="coat-name">棕色翻领外套</button><div class="small muted">服装 · 2 件 · 自有</div></div>${badge('已确认')}</div>${showExample?`<div class="photo-pair">${picture('coat')}${picture('cloth')}</div><div class="small muted">馆藏演示图 · Finnish Aviation Museum · <a href="media/COAT_PHOTOS.md" target="_blank" rel="noopener">CC BY 4.0／来源</a></div>`:'<p class="small muted">原条目暂无实物照片。</p>'}<div class="record-actions">${b(shotLink(SHOT),'shot:'+SHOT,{cls:'link',icon:'shots',focus:'coat-shot'})}</div><div class="inline-draft"><label class="draft-label">条目备注<textarea id="coat-note" rows="2" placeholder="暂无备注。可在此试填准备事项。" data-focus="coat-note">${clean(drafts[source])}</textarea></label><div class="bar"><button class="btn primary" type="button" data-act="save-coat" id="save-coat"${cleanDraft?' disabled':''}>保存到审稿副本</button><span class="small muted" id="draft-status">${cleanDraft?(drafts[source]?'已保存到本机审稿副本':''):'有未提交备注'}</span></div></div></article>`:''}
 ${showEmpty?`<div class="record compact-record"><div><b>无图条目示例</b><div class="small muted">仅展示无图排版 · 原项目无此记录</div></div>${badge('暂无配图','neutral')}</div>`:''}${!showCoat&&!showEmpty?'<p class="empty">没有符合的服化道条目。</p>':''}</div>`
}
function renderTimeline(){const q=filters.timeline.trim().toLowerCase();const found=callRows.filter(r=>!q||[r.title,r.who,r.where,r.start,r.end,shotLink(r.shot),shotLink(r.shot).replace(/\s/g,''),'衣领纹理'].join(' ').toLowerCase().includes(q)||q.replace(/\s/g,'')===shotLink(r.shot).replace(/\s/g,'').toLowerCase());return `${h1('执行 / 当天通告',current.view==='schedule'?'拍摄档期':'当天通告')}${groupTabs('timeline')}${current.view==='schedule'?`<section class="sheet vertical">${facts([['拍摄日期','2026-12-02'],['场地','北窗摄影棚'],['工作日历','未绑定预约']])}${b('查看当天各时段','go:timeline',{icon:'timeline'})}</section>`:`<div class="filters"><span class="badge neutral">12 月 02 日 · UTC</span><div class="grow"></div><label class="sr" for="call-search">搜索镜号、镜名或通告</label><input id="call-search" type="search" placeholder="搜索镜号、镜名或通告" value="${clean(filters.timeline)}" data-focus="call-search"></div><div class="timeline" id="time-results">${found.map(r=>`<article class="time-row${selections.time===r.id?' selected':''}" data-call="${r.id}"><div class="slot">${r.start}<small>至 ${r.end}</small></div><div><strong>${r.title}</strong><span class="meta">${r.where}</span></div><div class="time-person"><span class="meta">负责人</span> ${r.who}</div>${b(shotLink(r.shot),`call-shot:${r.id}`,{cls:'link',icon:'next',focus:'from-'+r.id})}</article>`).join('')||'<p class="empty">未找到通告；可按镜号、镜名或通告名搜索。</p>'}</div><p class="small muted" style="margin-top:13px">当天时间表 · ${found.length} 条</p>`}`}
function renderShots(){const trial=source==='team'?b(teamOrderPreview?'恢复镜序 06':'试换镜序为 03','order-sample',{focus:'order-sample',tip:'只在本标签演示镜序变化',extra:` aria-pressed="${teamOrderPreview}"`}):'';
 return `${h1('筹备 / 执行','镜头与分镜',trial)}
 <div class="shot-grid">${[...shots].sort((a,b)=>shotNo(a[0]).localeCompare(shotNo(b[0]))).map(([id,title])=>`<button type="button" class="shot-row" data-act="shot:${id}" data-focus="shot-${id}"><span class="shot-num">${shotNo(id)}</span><span><b>${clean(title)}</b>${id===SHOT?'<small class="muted" style="display:block">待拍 · 有主参考</small>':''}</span>${icon('next')}</button>`).join('')}</div>`}
let selectedShot=SHOT;
function renderDiscussion(){return `<div class="discussion" id="discussion">${[...(checkRole()?notes:[]),...provisional[source].map(m=>['我的审稿回复',m])].map(([name,value])=>`<div class="message"><b>${clean(name)}</b><p>${clean(value)}</p></div>`).join('')||'<p class="small muted">本地稿没有团队讨论。</p>'}</div>`}
function renderShot(){const target=shots.find(s=>s[0]===selectedShot)||shots[5];const full=target[0]===SHOT;const label=shotLink(target[0]);
 return `${h1('执行 / 镜头与分镜',label,full?b('镜头详情','inspect:shot',{icon:'detail',focus:'shot-detail'}):'',current.label?null:'shots')}
 ${!full?'<p class="empty">本次审稿未收录此镜的现场资料。</p>':`<div class="shot-detail"><div><figure class="shot-media"><button type="button" data-act="photo:collar" data-focus="image-collar" aria-label="查看第 ${shotNo(SHOT)} 镜现场参考原图"><span class="anchor-wrap" id="shot-anchor"><img src="${images.collar.src}" alt="秋冬衣领造型参考原图"><i class="pin" hidden></i></span></button><figcaption><span>秋冬衣领 · 造型参考</span><span>此镜的主参考</span></figcaption></figure>
 ${checkRole()?`<section class="sheet" style="margin-top:15px"><div class="record-top"><h2>已有反馈</h2>${b(showAnnotation?'隐藏衣领标记':'定位衣领标记','anchor',{icon:'pin',cls:'link',focus:'anchor-link'})}</div>${renderDiscussion()}<form id="reply-form" class="small-stack" style="margin-top:11px"><label class="draft-label">试写回复<textarea rows="2" placeholder="回复只保存到此审稿页" required></textarea></label><div>${b('在审稿页回复','reply',{icon:'chat'})}</div></form></section>`:''}</div>
 <div class="shot-context"><section class="sheet"><h2 class="shot-context-title">贴近衣领保留卷边与暗部织纹</h2><div class="meta-row small muted" style="margin-top:6px"><span>特写 · 85 mm · 约 12 分钟</span>${badge('待拍','neutral')}</div></section>
 <section class="sheet"><h2>现场怎么拍</h2><div class="shot-context-row"><span class="section-label">服装</span>${b('棕色翻领外套','open-coat',{icon:'prep',cls:'link',focus:'shot-coat'})}</div><div class="shot-context-row"><span class="section-label">布光 · 侧逆光</span>${b('查看北窗主光','light',{icon:'light',cls:'link',focus:'shot-light'})}<span class="muted small">${checkRole()?'团队图 38° / 65% · 附件与关联未同步':'本地灯具 22° / 65% · 柔光布'}</span></div><div class="shot-context-row"><span class="section-label">人员</span><span><b>摄影 A</b> · 10:00 通告负责人</span><span>造型 B · 此镜关联人员，09:30 到场</span><span class="small muted">镜头负责人未单独填写</span></div><div class="shot-context-row"><span class="section-label">设备</span>${b('全画幅 A · 85 mm','go:gear',{cls:'link',icon:'prep',focus:'shot-gear'})}</div></section></div></div>`}`
}
function genericTable(headers,body){return `<div class="table-scroller" tabindex="0" aria-label="可横向滚动的项目表格"><table><thead><tr>${headers.map(([t,c])=>`<th scope="col"${c?' class="'+c+'"':''}>${clean(t)}</th>`).join('')}</tr></thead><tbody>${body.map(r=>`<tr>${r.map((v,i)=>`<td${headers[i][1]?' class="'+headers[i][1]+'"':''}>${v}</td>`).join('')}</tr>`).join('')}</tbody></table></div>`}
const tips={gear:'设备',crew:'人员',venue:'场地',lighting:'灯位图',budget:'预算',files:'文件'};
function renderPrep(){const v=current.view;let body='';if(v==='gear')body=genericTable([['设备'],['型号'],['数量','num'],['关联分镜'],['来源']],[[b('全画幅 A','inspect:gear',{cls:'link',focus:'gear-name'}),'85 mm','1',b(shotLink(SHOT),'shot:'+SHOT,{cls:'link'}),'手工登记']]);
 if(v==='crew')body=genericTable([['人员'],['角色'],['到场'],['关联分镜'],['联系']],[[b('造型 B','inspect:crew',{cls:'link',focus:'crew-name'}),'造型','09:30',b(shotLink(SHOT),'shot:'+SHOT,{cls:'link'}),'未填写']]);
 if(v==='venue')body=`<section class="sheet vertical"><div class="record-top"><div>${b('北窗摄影棚','inspect:venue',{cls:'record-title',focus:'venue-name'})}<p class="small muted">演示 A 棚 · 09:00–17:00 · UTC</p></div>${badge(source==='team'?'已记录许可':'本地许可未填写',source==='team'?'':'warn')}</div>${facts([['拍摄许可',source==='team'?clean(app.permit):'未填写'],['联系方式','未填写']])}</section>`;
 if(v==='budget')body=`<div class="bar" style="margin-bottom:10px">${badge('计划预算','neutral')}<span class="small muted">团队页无实际支出数据</span></div>${genericTable([['预算项'],['计划金额','num'],['币种'],['备注']],[[b('摄影棚','inspect:budget',{cls:'link',focus:'budget-name'}),'450.00','CNY','—']])}`;
 if(v==='files')body=`<section class="sheet"><h2>暂无文件记录</h2><p class="muted small" style="margin-top:8px">团队只共享文件清单；受管照片可在参考图中打开。</p>${b('查看参考图','go:visual',{icon:'visual',cls:'link'})}</section>`;
 if(v==='lighting')body=`<div class="board" aria-label="布光画布，只表达相对坐标"><div class="relative-stage"></div><button type="button" class="lamp" style="--lamp-angle:${source==='team'?'38deg':'22deg'}" data-act="inspect:light" data-focus="lamp" aria-label="北窗主光，打开灯具详情">${icon('arrow')}</button><button type="button" class="lamp-label" data-act="inspect:light" data-focus="lamp-label">北窗主光</button><span class="stage-label">相对位置 · 非布灯距离</span></div><div class="bar" style="margin-top:11px">${badge(source==='team'?'团队灯位图':'原生来源',source==='local'?'local':'')}${b('查看当前灯具','inspect:light',{icon:'detail',focus:'lamp-view'})}</div>`;
 return h1('筹备 / 拍摄准备',tips[v])+groupTabs('props')+body;
}
const deliveryNames={assistant:'现场助理通告',client:'客户提案',internal:'团队内部审阅'};
const deliveryRecipients={assistant:'给现场助理与摄制组',client:'给客户确认拍摄方向',internal:'给项目团队核对'};
function localClock(src){return src==='local'?'本地保存稿 · 桌面镜序':`团队保存稿 · r10${teamOrderPreview?' · 镜序试排':''}`}
function includesDiscussion(dest,purpose){return dest==='team'&&(purpose==='internal'||(purpose==='assistant'&&delivery.annotation))}
function docPaper(isPreview=true){
 const dest=isPreview?(delivery.source??source):source,purpose=isPreview?delivery.format:'document';
 const isClient=purpose==='client',withDiscussion=isPreview&&includesDiscussion(dest,purpose),number=shotNo(SHOT,dest);
 const custom=isPreview?documentStore[dest]:paperDraft[source];
 const details='<section><h3>必拍画面</h3><p>'+clean(shotLink(SHOT,dest))+'</p><p class="small muted">贴近衣领保留卷边与暗部织纹</p></section>';
 const calendar=`<section class="table-flow"><h3>${isPreview?'现场时间表':'插入的当天时间表 · 文档呈现'}</h3>${callRows.map(r=>`<div class="time-print"><b>${r.start}–${r.end}</b><span>${clean(r.title)} · ${clean(r.where)} · ${clean(r.who)}</span><small>${clean(shotLink(r.shot,dest))}</small></div>`).join('')}</section>`;
 const permit=`<section><h3>场地许可</h3><p>${dest==='team'?clean(app.permit):'本地稿未填写'}</p></section>`;
 const cover=isClient?'<section><h3>拍摄方向</h3><p>秋冬外套型录，突出衣领与面料织纹。</p><p class="small muted">侧逆光 · 深棕 · 留白</p></section>':calendar;
 return `<article class="paper" id="preview-paper" data-delivery="${purpose}"><header><p class="notice-watermark">光镜策划中心 · 审稿件</p><h2>${app.title}</h2><p>${isPreview?deliveryNames[purpose]:'摄影提案'} <span class="muted small">／${isPreview?deliveryRecipients[purpose]:'当前文稿'}</span></p><p class="small muted">${clean(localClock(dest))}${isPreview?`／${withDiscussion?'含内部批注':'不含内部批注'}`:''}</p><p class="small muted">2026-12-02 · 北窗摄影棚${isClient?'':' · UTC'}</p></header>
 ${cover}${details}${isClient?'':permit}
 ${custom&&['client','document'].includes(purpose)?`<section><h3>文档补充说明</h3><p class="doc-text">${clean(custom)}</p></section>`:''}
 ${withDiscussion?`<section><h3>内部批注 · 第 ${clean(number)} 镜</h3>${notes.map(([role,msg])=>`<p class="message"><b>${clean(role)}</b>${clean(msg)}</p>`).join('')}</section>`:''}</article>`;
}
function renderDeliver(){
 const isDoc=current.view==='document',dest=delivery.source??source,isTeam=dest==='team',canChooseComment=isTeam&&delivery.format==='assistant';
 return `${h1('编排 / 交付',isDoc?'摄影提案':'交付预览',isDoc?b('保存文档内容','save-paper',{icon:'save',primary:true}):b('下载演示稿','export',{icon:'deliver',primary:true,focus:'preview-download'}))}${groupTabs('deliver')}
 ${isDoc?`<div class="document-tools">${badge(profiles[source].label,source==='local'?'local':'')}<span class="small">文档补充说明和版式只影响本稿；日期与通告请在当天通告维护。</span></div><div class="sheet" style="margin-bottom:15px"><label class="draft-label">文档补充说明<textarea id="paper-note" data-focus="paper-note" rows="3" placeholder="只影响当前摄影提案">${clean(paperDraft[source])}</textarea></label><div class="bar" style="margin-top:7px">${b('打开当天通告','go:timeline',{cls:'link',icon:'timeline'})}<span id="paper-status" class="small muted"></span></div></div><div class="paper-bay">${docPaper(false)}</div>`:`
 <section class="delivery-options" aria-label="预览范围"><label>稿件用途<select id="deliver-purpose" data-focus="deliver-purpose">${Object.entries(deliveryNames).map(([id,name])=>`<option value="${id}"${delivery.format===id?' selected':''}>${name}</option>`).join('')}</select><span class="muted">${deliveryRecipients[delivery.format]}</span></label>
 <label>内容版本<select id="deliver-source" data-focus="deliver-source"><option value="team"${isTeam?' selected':''}>团队稿 · r10${teamOrderPreview?' · 镜序试排':''}</option><option value="local"${isTeam?'':' selected'}>本地稿 · 桌面保存稿</option></select></label>
 <label>内部批注<select id="deliver-ann" data-focus="deliver-ann"${canChooseComment?'':' disabled'}><option value="no"${includesDiscussion(dest,delivery.format)?'':' selected'}>不包含</option><option value="yes"${includesDiscussion(dest,delivery.format)?' selected':''}>包含</option></select></label></section>
 <div class="document-tools" id="preview-boundary">${badge('文件预览，不改项目','neutral')}<span class="small muted">${isTeam?'采用团队已保存内容。':'采用桌面本地稿；团队修改与讨论不在此预览。'} 下载为离线 HTML 样稿。</span></div><div class="paper-bay">${docPaper(true)}</div>`}`;
}
function updatePin(){
 const frame=el('shot-anchor'),img=frame?.querySelector('img'),pin=frame?.querySelector('.pin');if(!img||!pin)return;
 pin.hidden=!showAnnotation;if(!showAnnotation||!img.naturalWidth)return;
 const dx=img.clientWidth,dy=img.clientHeight,k=Math.min(dx/img.naturalWidth,dy/img.naturalHeight),w=img.naturalWidth*k,h=img.naturalHeight*k;
 const [x,y,a,b]=[.465,.738,.276,.095];Object.assign(pin.style,{left:(dx-w)/2+w*x+'px',top:(dy-h)/2+h*y+'px',width:w*a+'px',height:h*b+'px'});
}
function inspectDetails(){
 const definitions={coat:['棕色翻领外套',[['准备状态','已确认'],['服装','2 件 · 自有'],['关联分镜',b(shotLink(SHOT),'shot:'+SHOT,{cls:'link'})],['照片归属',showExample?'仅审稿补入，同一外套示例':'原条目暂无实物图']]],shot:[shotLink(SHOT),[['状态','待拍'],['景别','特写'],['镜头','85 mm'],['画面','保留衣领卷边和暗部织纹'],['主参考',b('秋冬衣领 · 造型参考','photo:collar',{cls:'link'})]]],venue:['北窗摄影棚',[['地址','演示 A 棚'],['可用时间','09:00–17:00 · UTC'],['许可',source==='team'?clean(app.permit):'未填写']]],gear:['全画幅 A',[['型号','85 mm'],['数量','1'],['关联镜头',b(shotLink(SHOT),'shot:'+SHOT,{cls:'link'})],['准备状态','未单独填写']]],crew:['造型 B',[['角色','造型'],['到场','09:30'],['关联镜头',b(shotLink(SHOT),'shot:'+SHOT,{cls:'link'})],['联系方式','未填写']]],budget:['摄影棚',[['计划金额','CNY 450.00'],['实际支出','团队页未接入']]],light:['北窗主光',[['相对位置','X 20% / Y 35%'],['当前朝向',source==='team'?'38°':'22°'],['标注功率','65%'],['附件',source==='team'?'团队房间未提供':'柔光布'],['关联镜头',source==='team'?'团队房间未提供':b(shotLink(SHOT),'shot:'+SHOT,{cls:'link'})]]]};
 const d=definitions[inspect]; if(!d)return '';
 return `<header class="aside-top"><div><div class="eyebrow">当前对象</div><h2>${clean(d[0])}</h2></div><button type="button" class="icon-btn" data-act="close-aside" data-focus="close-aside" aria-label="关闭对象详情">${icon('close')}</button></header><section class="aside-section">${facts(d[1])}</section>${inspect==='light'&&source==='team'?`<details class="aside-section"><summary>原生发布来源（待补入团队）</summary>${facts([['发布方向','22°'],['附件','柔光布'],['发布时关联',clean(shotLink(SHOT,'local'))],['团队当前镜号',clean(shotLink(SHOT,'team'))],['关系','同一 ShotId；团队灯箭头未保存此关联']])}</details>`:''}`;
}
const allowed={props:'coat',shot:'shot',venue:'venue',lighting:'light',gear:'gear',crew:'crew',budget:'budget'};
function inspectable(){if(current.view==='shot'&&selectedShot!==SHOT)return null;if(current.view==='props'&&!el('coat-record'))return null;return allowed[current.view]??null}
const paneMedia=matchMedia('(max-width:1180px)'), noRail=matchMedia('(max-width:860px)');
function renderAside(){
 const available=inspectable(),ok=!!available&&inspect===available;aside.hidden=!ok;layout.classList.toggle('with-detail',ok);aside.innerHTML=ok?inspectDetails():'';
 const side=el('inspector-toggle'); side.hidden=!available;side.setAttribute('aria-expanded',String(ok));side.title=ok?'收起详情':'显示详情';side.setAttribute('aria-label',side.title);
 if(paneMedia.matches&&ok){setNav(false);side.setAttribute('aria-controls','inspector')}
}
function setInspect(value,{focus=true,opener=document.activeElement}={}){if(value!==inspectable())value=null;if(value&&!inspect)paneOrigin={focus:opener?.dataset.focus??null,top:root.scrollTop};inspect=value;if(value==='coat'){selections.prop=COAT;el('coat-record')?.classList.add('selected')}renderAside();if(value&&focus)focusKey('close-aside')}
function hideInspect(){const item=inspect,origin=paneOrigin;paneOrigin=null;setInspect(null);if(origin)root.scrollTop=origin.top;const focus=origin?.focus??{coat:'coat-name',shot:'shot-detail',venue:'venue-name',light:'lamp',gear:'gear-name',crew:'crew-name',budget:'budget-name'}[item];if(focus)focusKey(focus)}
function renderRail(){rail.innerHTML=`<div><div class="rail-name">项目工作区</div><div class="rail-links">${areas.map(([name,label,ico])=>b(label,'go:'+name,{icon:ico,cls:'nav-button',focus:'nav-'+name,extra:groups[current.view]===name?' aria-current="page"':''})).join('')}</div></div><div class="rail-footer">${b('项目与成员','people',{icon:'people',cls:'nav-button',focus:'nav-people'})}<p class="rail-meta">审稿副本 · 不连接团队</p></div>`;}
function render(){
 el('active-source').textContent=sourceLabel();el('active-source').classList.toggle('local',source==='local');
 const v=current.view;const j=v==='home'?renderHome():['brief','overview'].includes(v)?renderBrief():['visual','mood'].includes(v)?renderVisual():v==='props'?renderProps():['timeline','schedule'].includes(v)?renderTimeline():v==='shots'?renderShots():v==='shot'?renderShot():['document','deliver'].includes(v)?renderDeliver():renderPrep();
 content.innerHTML=j;renderRail();renderAside();setNav(navOpen);document.title=`光镜 · ${app.title} · 策划中心审稿`;
 resizePin?.disconnect();resizePin=null;
 if(el('shot-anchor')){const canvas=el('shot-anchor'),img=canvas.querySelector('img');img.addEventListener('load',updatePin,{once:true});updatePin();resizePin=new ResizeObserver(updatePin);resizePin.observe(canvas)}
}
function saveNote(){saved[source]=drafts[source];const ok=setSampleStorage('notes',saved);const status=el('draft-status');if(status)status.textContent=ok?'已保存到本机审稿副本':'已保留在此标签，浏览器禁用了本地储存';if(el('save-coat'))el('save-coat').disabled=true;reply(status?.textContent||'已保存')}
function savePaper(){documentStore[source]=paperDraft[source];const ok=setSampleStorage('paper',paperDraft);const preview=el('preview-paper');if(preview)preview.outerHTML=docPaper(false);const st=el('paper-status');if(st)st.textContent=ok?'已保存到当前摄影提案':'已保留在此页面';reply(st?.textContent||'文档已保存')}
function modalShell(title,body){if(modal.open)modal.close();modalReturn=document.activeElement;modal.setAttribute('aria-label',title);modal.innerHTML=`<div class="modal-top"><h2>${clean(title)}</h2><button class="icon-btn" type="button" data-act="close-modal" aria-label="关闭对话框">${icon('close')}</button></div>${body}`;modal.showModal()}
function projects(){modalShell('切换项目',`<p class="small muted">这是同一个项目的两份稿。副标题、日期与场地用于辨认同名策划。</p><div class="picks">${Object.entries(profiles).map(([id,obj])=>`<button class="pick" type="button" data-act="project:${id}"${source===id?' aria-current="true"':''}><img src="${images.collar.src}" alt=""><span><b>秋冬服装型录 ${badge(obj.label,id==='local'?'local':'')}</b><small>${clean(app.subtitle)} · ${clean(obj.desc)}</small><small>${id==='team'?'成员保存与反馈在这里':'原生进阶排版与本地保存'}</small></span>${icon('next')}</button>`).join('')}</div>`)}
function roster(){modalShell('项目与成员',`<div class="vertical">${facts([['当前稿件',clean(profiles[source].copy)],['项目','秋冬服装型录 · #f5770f0c'],['房间','原试点 · b7d577c0'],['负责人',source==='team'?'发布电脑上的团队负责人':'本地桌面用户'],['编辑范围',source==='team'?'保留已授权成员编辑权限':'只编辑本机项目']])}<p class="note">审稿不发邀请、不登录真实房间。</p><div>${b('切换本地稿／团队稿','projects',{icon:'people'})}</div></div>`)}
function openPhoto(id,trigger){const x=images[id];if(!x||lightbox.open)return;lightReturn={node:trigger,top:root.scrollTop};const img=lightbox.querySelector('img');img.src=x.src;img.alt=x.label;lightbox.querySelector('.light-label').textContent=x.label+' · '+imageOwner(x);lightbox.showModal();lightbox.querySelector('button').focus({preventScroll:true});lightPointer=false}
function closePhoto(){
 if(!lightbox.open)return;
 const returnTo=lightReturn;
 lightReturn=null;
 lightbox.close();
 if(returnTo){root.scrollTop=returnTo.top;returnTo.node?.focus({preventScroll:true})}
}
function exportSample(){
 const selected=delivery.source??source,format=delivery.format;
 const html=`<!DOCTYPE html><html lang="zh"><head><meta charset="utf-8"><title>光镜 · 离线演示稿</title><style>body{font:16px/1.6 system-ui,sans-serif;max-width:760px;margin:2.5rem auto;padding:0 1.5rem;color:#262720}section{border-bottom:1px solid #ddd7ce;padding:0.6em 0}h2,h3,p{margin:0.4em 0}.time-print{padding:3px 0}.time-print span,.time-print small{margin-left:1em}.notice-watermark,small{color:#665b50}</style></head><body>${docPaper(true)}<footer><p>离线审稿演示 · 非正式光镜导出</p></footer></body></html>`;
 const blob=URL.createObjectURL(new Blob([html],{type:'text/html;charset=utf-8'}));const a=document.createElement('a');a.href=blob;a.download=`秋冬服装型录-${profiles[selected].label}-${deliveryNames[format]}-审稿.html`;a.click();setTimeout(()=>URL.revokeObjectURL(blob),1000);reply('已下载离线 HTML 审稿件');
}
function handle(action,trigger){
 if(!action)return;const [kind,arg]=action.split(':');
 if(kind==='go'){if(arg==='deliver'&&groups[current.view]!=='deliver')delivery.source=source;return goto(arg,{label:current.view==='shot'&&arg==='gear'?'返回此分镜':null})}
 if(kind==='back')return back(arg);
 if(kind==='call'){selections.time=arg;return goto('timeline',{label:'返回项目首页',focus:'from-'+arg})}
 if(kind==='call-shot'){const row=callRows.find(r=>r.id===arg);if(!row)return;selections.time=row.id;if(!row.shot)return;el('time-results')?.querySelectorAll('[data-call]').forEach(x=>x.classList.toggle('selected',x.dataset.call===row.id));selectedShot=row.shot;return goto('shot',{label:'返回当天时间表'})}
 if(kind==='order-sample'&&source==='team'){teamOrderPreview=!teamOrderPreview;render();focusKey('order-sample');reply(teamOrderPreview?'正在试排镜序。衣领纹理为 03。':'已恢复团队镜序。衣领纹理为 06。');return}
 if(kind==='shot'){if(current.view==='shot'&&selectedShot===arg)return;selectedShot=arg;if(arg===SHOT&&current.view==='props')return goto('shot',{label:'返回服化道'});return goto('shot',{label:current.view==='shots'?'返回分镜清单':current.view==='crew'?'返回人员':current.view==='gear'?'返回设备':'返回上一页'})}
 if(kind==='open-coat'){selections.prop=COAT;filters.props='';return goto('props',{label:current.view==='shot'?'返回这支分镜':'返回项目首页',focus:'coat-name'})}
 if(kind==='open-venue')return goto('venue',{label:'返回项目首页',focus:'venue-name'});
 if(kind==='light'){goto('lighting',{label:current.view==='shot'?'返回此分镜':'返回项目首页',focus:'lamp'});setInspect('light');return}
 if(kind==='inspect')return setInspect(arg,{opener:trigger});
 if(kind==='close-aside')return hideInspect();
 if(kind==='photo')return openPhoto(arg,trigger);
 if(kind==='example'){showExample=!showExample;const top=root.scrollTop;render();root.scrollTop=top;[...content.querySelectorAll('button')].find(x=>x.dataset.act==='example')?.focus({preventScroll:true});return}
 if(kind==='save-coat')return saveNote();
 if(kind==='save-paper')return savePaper();
 if(kind==='people')return roster();
 if(kind==='projects')return projects();
 if(kind==='project'){modal.close();delivery.source=arg;return goto('home',{src:arg})}
 if(kind==='close-modal')return modal.close();
 if(kind==='export')return exportSample();
 if(kind==='anchor'){showAnnotation=!showAnnotation;trigger.innerHTML=icon('pin')+(showAnnotation?'隐藏衣领标记':'定位衣领标记');updatePin();if(showAnnotation)el('shot-anchor')?.scrollIntoView({block:'nearest'});return}
 if(kind==='reply'){const input=el('reply-form')?.querySelector('textarea');if(!input?.value.trim()){input?.reportValidity();return}provisional[source].push(input.value.trim());el('discussion').outerHTML=renderDiscussion();input.value='';input.focus({preventScroll:true});reply('已在审稿页记录这条回复')}
}
function redrawFilter(id){const focused=el(id),cursor=focused?.selectionStart,top=root.scrollTop;
 const temp=document.createElement('div');temp.innerHTML=current.view==='props'?renderProps():renderTimeline();
 const block=current.view==='props'?'prop-results':'time-results';const now=el(block),next=temp.querySelector('#'+block);if(!now||!next)return;
 now.replaceWith(next);
 if(block==='time-results'){const oldCount=el(block)?.nextElementSibling,newCount=temp.lastElementChild;if(oldCount&&newCount)oldCount.textContent=newCount.textContent}
 root.scrollTop=top;if(cursor!==null&&cursor!==undefined&&focused?.type!=='search')focused.setSelectionRange(cursor,cursor);
}
document.addEventListener('click',e=>{const btn=e.target.closest('button[data-act]');if(btn&&!btn.disabled)handle(btn.dataset.act,btn)});
content.addEventListener('input',e=>{
 const t=e.target;if(t.id==='coat-note'){drafts[source]=t.value;const dirty=t.value!==(saved[source]??'');el('save-coat').disabled=!dirty;el('draft-status').textContent=dirty?'有未提交备注':(saved[source]?'已保存到本机审稿副本':'')}
 if(t.id==='call-search'){filters.timeline=t.value;redrawFilter(t.id)}
 if(t.id==='prop-search'){filters.props=t.value;redrawFilter(t.id);if(!inspectable()){inspect=null;paneOrigin=null}renderAside()}
 if(t.id==='paper-note'){paperDraft[source]=t.value;el('paper-status').textContent='有未保存的文档内容'}
});
content.addEventListener('change',e=>{const t=e.target;if(t.id==='deliver-purpose')delivery.format=t.value;else if(t.id==='deliver-source')delivery.source=t.value;else if(t.id==='deliver-ann')delivery.annotation=t.value==='yes';else return;const top=root.scrollTop,key=t.dataset.focus;render();root.scrollTop=top;focusKey(key)});
content.addEventListener('submit',e=>{if(e.target.id==='reply-form'){e.preventDefault();handle('reply',e.target)}});
content.addEventListener('keydown',e=>{if(e.key==='Enter'&&(e.ctrlKey||e.metaKey)&&e.target.closest('#reply-form')){e.preventDefault();handle('reply',e.target)} });
el('home').addEventListener('click',()=>goto('home'));el('project-picker').addEventListener('click',projects);
el('nav-toggle').innerHTML=icon('menu');el('nav-toggle').onclick=()=>{setNav(!navOpen);if(navOpen)focusKey('nav-'+groups[current.view])};el('veil').onclick=()=>{setNav(false);el('nav-toggle').focus({preventScroll:true})};
el('inspector-toggle').innerHTML=icon('detail');el('inspector-toggle').onclick=()=>inspect?hideInspect():setInspect(inspectable());
noRail.addEventListener('change',()=>setNav(false));paneMedia.addEventListener('change',renderAside);
lightbox.querySelector('button').onclick=closePhoto;
lightbox.addEventListener('pointerdown',e=>{lightPointer=e.target===lightbox});
lightbox.addEventListener('click',e=>{if(e.target===lightbox&&lightPointer)closePhoto()});
lightbox.addEventListener('cancel',e=>{e.preventDefault();closePhoto()});
modal.addEventListener('click',e=>{if(e.target===modal){const r=modal.getBoundingClientRect();if(e.clientX<r.left||e.clientX>r.right||e.clientY<r.top||e.clientY>r.bottom)modal.close()}});
modal.addEventListener('close',()=>{if(modalReturn?.isConnected&&!modal.open)modalReturn.focus({preventScroll:true});modalReturn=null});
document.addEventListener('keydown',e=>{if(e.key!=='Escape'||e.defaultPrevented||modal.open||lightbox.open)return;if(navOpen){setNav(false);el('nav-toggle').focus();e.preventDefault()}else if(inspect){hideInspect();e.preventDefault()}});
window.addEventListener('popstate',e=>{remember();const s=e.state?.view?e.state:routeFromHash();viewState(s,{restore:true})});
for(const key of ['local','team'])documentStore[key]=paperDraft[key];
const entry=routeFromHash();history.replaceState(entry,'',routeHash(entry));viewState(entry);
