import {cloneWorkbenchData as clone,renderCanvas,renderDocument,renderTextPreview,renderNativeDocumentBlock} from './workbench-editors.js';
import {fieldShotLabel,renderFieldShot,renderFieldProp} from './workbench-field-details.js';
import {renderFieldTimeline} from './workbench-field-timeline.js';

const $=id=>document.getElementById(id), uid=()=>crypto.randomUUID(), empty='00000000-0000-0000-0000-000000000000';
const text=(tag,value='',cls='')=>{const n=document.createElement(tag);n.textContent=value;if(cls)n.className=cls;return n};
const button=(label,fn,cls='')=>{const n=text('button',label,cls);n.type='button';n.onclick=()=>void Promise.resolve().then(fn).catch(fail);return n};
const field=(name,value='',tag='input')=>{const n=document.createElement(tag);n.value=value;n.setAttribute('aria-label',name);return n};
const select=(name,options,current)=>{const s=field(name,'','select');for(const [v,label] of options){const o=text('option',label);o.value=v;s.append(o)}s.value=current??options[0]?.[0]??'';return s};
const labeled=(name,control)=>{const l=text('label',name,'wb-field');l.append(control);return l};
const row=(...nodes)=>{const r=text('div','','wb-actions');r.append(...nodes.filter(Boolean));return r};
const p=(s,cls='wb-meta')=>text('p',s,cls);
const levels={basic:'基础版 · 私人',pro:'专业版 · 私人批注',team:'团队版 · 1+3'};
const kindNames={doc:'文档',table:'表格',canvas:'自由画布',shots:'镜头清单'};
const sections=[['方案',[['overview','项目概览','◈'],['brief','文字','字'],['shots','镜头清单与分镜','▤']]],['视觉',[['reference','参考图','▧'],['mood','情绪板','◫'],['lighting','灯位图','✦']]],['执行',[['props','服化道与道具','•'],['gear','设备','•'],['crew','人员','•'],['venue','场地','•'],['schedule','档期','•'],['timeline','当天时间表','•'],['budget','预算','•']]],['资料',[['files','文件','▱'],['document','文档内容','字']]]];
const sectionNames=Object.fromEntries(sections.flatMap(([,items])=>items.map(([k,v])=>[k,v])));
const shotFields=[['status','状态'],['scene','场景'],['shotSize','景别'],['cameraAndLens','机位 / 镜头'],['requirements','人物动作 / 拍摄要求'],['props','道具'],['lighting','灯光'],['estimatedMinutes','预计分钟'],['remarks','备注']];
const attachmentNotes={schedule:'手工维护关系和样例档期；未直连工作日历。',budget:'计划预算可编辑；公司摄影收支的数据暂未连接。',files:'此页仅编辑项目资料清单；不共享本地路径或普通附件字节。已共享 JPG/PNG 请使用参考图或素材中转站。',gear:'设备为项目登记，工具箱设备目录暂未连接。',lighting:'灯位画布与灯具清单可分别编辑；尚未把同一灯具记录与图形双向绑定。'};
const roomPrefix=/^\/r\/[0-9a-f]{32}\//i.exec(location.pathname)?.[0]||'',
 sessionKey='workbench-session'+roomPrefix, deviceKey='workbench-device'+roomPrefix;
let session=readGlobal(sessionKey,null), state=null, route='', editor=null, editing=null, asideMode='assets', picker=null, shotMode='cards', shotDrag=null, shotFocus=null, selectedAssets=new Set(), assetKind='全部', assetQuery='', assetEpoch=0, toastTimer, dirty=false, busy=0, failedOffline=false, queuedRoute='', activePrint=null;
const device=sessionStorage.getItem(deviceKey)||uid();sessionStorage.setItem(deviceKey,device);
const photos=new Map(), pendingPhotos=new Map();
const propTransfers=new Map(), maxPropPhotos=32;
const isPropTable=page=>page.kind==='table'&&['props','props-copy'].includes(page.section);
function readGlobal(k,fallback){try{return JSON.parse(localStorage.getItem(k)||'null')??fallback}catch{return fallback}}
function key(k){return 'workbench:'+roomPrefix+session.project+':'+session.id+':'+k}
function recall(k,fallback){return session?readGlobal(key(k),fallback):fallback}
function store(k,value){if(session)localStorage.setItem(key(k),JSON.stringify(value))}

// Layout belongs to this browser and member. It never becomes a project revision.
const layoutDefaults={nav:220,inspector:304,navOpen:true,inspectorOpen:true,density:'comfortable',rail:'directory'};
const layoutPanels={nav:{min:182,max:410,share:.45,panel:'workNavigation',button:'toggleNav',handle:'navResize',label:'导航'},inspector:{min:232,max:520,share:.55,panel:'aside',button:'toggleInspector',handle:'inspectorResize',label:'检查器'}};
const narrowLayout=matchMedia('(max-width: 879px)'),fieldWindow=matchMedia('(max-width: 960px)');
const useDrawers=()=>narrowLayout.matches||(fieldWindow.matches&&isFieldView(route));
const fit=(n,min,max)=>Math.max(min,Math.min(max,n));
let layout={...layoutDefaults},layoutOwner='',drawer=null;
function loadLayout(){
 const owner=key('layout');if(owner===layoutOwner)return;
 layoutOwner=owner;drawer=null;
 const remembered=recall('layout',{})||{};
 layout={...layoutDefaults};
 for(const side of Object.keys(layoutPanels)){
  const {min,max}=layoutPanels[side];
  if(Number.isFinite(remembered[side]))layout[side]=fit(remembered[side],min,max);
  if(typeof remembered[side+'Open']==='boolean')layout[side+'Open']=remembered[side+'Open'];
 }
 if(remembered.density==='compact')layout.density='compact';
 if(remembered.rail==='pages')layout.rail='pages';
}
function saveLayout(){try{store('layout',layout)}catch{tell('浏览器无法记住这次布局')}}
function maxWidth(side){
 // Reserve at least 374 px for the editor and 18 px for both resize handles.
 // Independent width budgets keep one panel steady while dragging the other.
 const {min,max,share}=layoutPanels[side];
 const spare=Math.max(0,$('work').clientWidth-374-18-layoutPanels.nav.min-layoutPanels.inspector.min);
 return Math.min(max,min+Math.floor(spare*share));
}
function drawWidths(){for(const [side,{min,handle}] of Object.entries(layoutPanels)){
 const max=maxWidth(side),now=fit(layout[side],min,max),sep=$(handle);
 $('work').style.setProperty(`--wb-${side}-width`,`${now}px`);
 sep.setAttribute('aria-valuemin',min);sep.setAttribute('aria-valuemax',max);sep.setAttribute('aria-valuenow',now);
 sep.setAttribute('aria-valuetext',`${now} 像素`);
}}
function panelOpen(side){return useDrawers()?drawer===side:layout[side+'Open']}
function drawLayout(){
 $('work').classList.toggle('wb-field-work',isFieldView(route));
 $('work').dataset.density=layout.density;$('densityMode').value=layout.density;
 for(const [side,{panel,button,handle,label}] of Object.entries(layoutPanels)){
  const open=panelOpen(side),toggle=$(button);$(panel).hidden=!open;$(handle).hidden=!open||useDrawers();
  toggle.setAttribute('aria-expanded',open);toggle.setAttribute('aria-label',(open?'收起':'展开')+label);
  toggle.title=(open?'收起':'展开')+label;
  $('work').classList.toggle(`wb-${side}-closed`,!open);
 }
 const pages=layout.rail==='pages';$('sections').hidden=pages;$('pages').hidden=!pages;
 $('directoryTab').setAttribute('aria-pressed',!pages);$('pagesTab').setAttribute('aria-pressed',pages);
 drawWidths();
}
function togglePanel(side){
 if(useDrawers())drawer=panelOpen(side)?null:side;
 else{layout[side+'Open']=!panelOpen(side);saveLayout()}
 drawLayout();
}
for(const [side,{min,button:control,handle}] of Object.entries(layoutPanels)){
 $(control).onclick=()=>togglePanel(side);
 const sep=$(handle),sign=side==='nav'?1:-1;
 const setWidth=w=>{layout[side]=fit(Math.round(w),min,maxWidth(side));drawWidths()};
 let resize=null;
 sep.onpointerdown=e=>{if(e.button!==0||resize)return;resize={id:e.pointerId,x:e.clientX,w:+sep.getAttribute('aria-valuenow'),moved:false};sep.setPointerCapture(e.pointerId);sep.focus({preventScroll:true});$('work').classList.add('wb-resizing');e.preventDefault()};
 sep.onpointermove=e=>{if(resize?.id!==e.pointerId)return;const delta=(e.clientX-resize.x)*sign;if(!delta&&!resize.moved)return;resize.moved=true;setWidth(resize.w+delta)};
 sep.onlostpointercapture=e=>{if(resize?.id!==e.pointerId)return;const moved=resize.moved;resize=null;$('work').classList.remove('wb-resizing');if(moved)saveLayout()};
 sep.onkeydown=e=>{
  const now=+sep.getAttribute('aria-valuenow'),step=e.shiftKey?40:16;
  const next={ArrowLeft:now-step*sign,ArrowRight:now+step*sign,Home:min,End:maxWidth(side)}[e.key];
  if(Number.isFinite(next)){e.preventDefault();setWidth(next);saveLayout()}
 };
}
$('densityMode').onchange=()=>{layout.density=$('densityMode').value;saveLayout();drawLayout()};
for(const [tab,rail] of [['directoryTab','directory'],['pagesTab','pages']])$(tab).onclick=()=>{layout.rail=rail;saveLayout();drawLayout()};
new ResizeObserver(()=>{if(!$('work').hidden)drawWidths()}).observe($('work'));
for(const media of [narrowLayout,fieldWindow])media.addEventListener('change',()=>{drawer=null;if(!$('work').hidden)drawLayout()});
document.addEventListener('keydown',e=>{if(e.key==='Escape'&&drawer&&!$('panel').open&&!e.defaultPrevented){const side=drawer;togglePanel(side);$(layoutPanels[side].button).focus()}});

function showInspector(mode,{open=true}={}){
 if(open&&!panelOpen('inspector')){
  if(useDrawers())drawer='inspector';else{layout.inspectorOpen=true;saveLayout()}
  drawLayout();
 }
 if(asideMode!==mode){asideMode=mode;drawAside()}
}
const inspectorTabs=[['assets','素材'],['format','格式'],['threads','讨论'],['conflicts','冲突']].map(([id,label])=>{
 const tab=button(label,()=>showInspector(id));
 tab.setAttribute('aria-controls',id==='format'?'inspectorTools':'asideBody');
 $('asideTabs').append(tab);return [id,tab];
});
function tell(msg){$('toast').textContent=msg;$('toast').hidden=false;clearTimeout(toastTimer);toastTimer=setTimeout(()=>$('toast').hidden=true,4400)}
function fail(err){tell(err?.message||String(err));drawStatus()}
function status(isDirty){dirty=isDirty;drawStatus()}
function drawStatus(){if(!session||!state)return;const warnings=state.conflicts.filter(c=>!c.closed).length;$('sync').dataset.mode=failedOffline||warnings?'warn':'ok';$('sync').textContent=failedOffline?(dirty?'离线 · 本机有改动':'连接中断'):busy?'正在保存…':dirty?'本机有改动':warnings?`${warnings} 条待处理冲突`:'已保存'}
function modal(title){const box=$('panelBody'),panel=$('panel');panel.classList.remove('wb-wide');panel.scrollTop=0;box.replaceChildren(text('h2',title));if(!panel.open)panel.showModal();return box}
const close=()=>$('panel').close();
function openValue(title,current){return new Promise(resolve=>{
 const box=modal(title),panel=$('panel'),v=field(title,current??'');
 const end=value=>{panel.removeEventListener('close',onClose);resolve(value)};
 const onClose=()=>{if(!panel.open)end(null)};
 const confirm=button('确定',()=>{const value=v.value.trim();if(!value)return tell('请填写名称');end(value);close()},'wb-primary');
 panel.addEventListener('close',onClose);box.append(v,row(confirm,button('取消',close)));
 v.focus();v.select();v.onkeydown=e=>{if(e.key==='Enter'&&!e.isComposing)confirm.click()};
})}
function block(id,draft=state){return draft?.blocks.find(b=>b.id===id)}
function pageBy(id,draft=state){return draft?.workbench.pages.find(b=>b.id===id)}
function bySection(section){return state?.workbench.pages.find(b=>b.section===section)}
const shots=(draft=state)=>draft.order.map(id=>[block(id,draft),draft.workbench.shotDetails.find(d=>d.id===id)]).filter(([b,d])=>b&&!b.removed&&d);
const assets=(draft=state)=>draft?.blocks.filter(b=>b.kind==='image'&&!b.removed).map(b=>({...b,name:b.text,url:photos.get(b.id),source:b.field==='documentImage'?'正文图像副本':b.field==='canvasSnapshot'?'已保存的固定画布快照':'项目副本'}))||[];
const asset=(id,draft=state)=>assets(draft).find(x=>x.id===id);
const cover=()=>assets().find(x=>x.name.includes('衣领'))||assets()[1]||assets()[0];
const canComment=()=>state?.workbench.tier!=='basic';
const title=()=>state?.title||'光镜';
const overviewData=()=>bySection('overview')?.data.rows?.[0]?.cells||{};
function logout(message){editor?.destroy?.();editor=null;editing=null;state=null;session=null;layoutOwner='';asideMode='assets';$('inspectorTools').replaceChildren();localStorage.removeItem(sessionKey);for(const u of photos.values())URL.revokeObjectURL(u);photos.clear();pendingPhotos.clear();propTransfers.clear();document.querySelector('.wb-prop-lightbox[open]')?.close();$('work').hidden=$('library').hidden=true;for(const v of ['people','deliver','save','sync'])$(v).hidden=true;$('login').hidden=false;$('joinError').textContent=message||'';$('joinCode').value='';if($('panel').open)close()}
async function api(path,data,raw=false){let response;try{response=await fetch('api/'+path,{method:data===undefined?'GET':'POST',headers:{...(session?{Authorization:'Bearer '+session.token}:{}),...(data===undefined?{}:{'Content-Type':'application/json'})},body:data===undefined?undefined:JSON.stringify(data),cache:'no-store'})}catch{failedOffline=true;drawStatus();throw new Error('暂时无法连接托管电脑；本机草稿保留')}
 failedOffline=false;if(!response.ok){let error;try{error=(await response.json()).error}catch{}const err=new Error(error||`请求未完成（${response.status}）`);err.status=response.status;if(path!=='join'&&(response.status===401||response.status===403)&&(/撤销|凭据/.test(err.message)||response.status===401))logout(err.message);throw err}return raw?response.blob():response.json()}
async function refresh(){
 const next=await api('state');if(!next.workbench)throw new Error('此服务器是上一版审稿入口');
 if(state&&next.revision<state.revision)return;
 const changed=!state||state.revision!==next.revision,oldAssets=assets().map(a=>a.id).join(),waitingForPage=route.startsWith('p/')&&!pageForRoute();
 state=next;drawStatus();if(!changed||!route)return;
 if(waitingForPage&&!editor&&pageForRoute()&&!$('work').hidden){mount();return}
 drawNavigator();const newAssets=oldAssets!==assets().map(a=>a.id).join();
 if(asideMode==='threads'||asideMode==='conflicts'||newAssets)drawAside();
 if(isFieldView(route))reconcileField();else if(!editor&&pageForRoute()?.kind==='shots')drawShots();else if(newAssets&&route==='reference')drawMain();
}
function reconcileEditor(){
 if(isFieldView(route)){reconcileField();return}
 if(!editing||!editor||editor.dirty||editor.interacting||busy||$('panel').open)return;
 // The server may have advanced while the user was composing, selecting or in a
 // dialog. Compare against the mounted version on every idle poll, not once per revision.
 if(pageBy(editing.page.id)?.version!==editing.page.version||state.workbench.tier!==editing.tier)mount();
}
async function photoUrl(id){if(photos.has(id))return photos.get(id);if(pendingPhotos.has(id))return pendingPhotos.get(id);const started=session?.token;const job=(async()=>{try{const blob=await api('image/'+id,undefined,true);if(!session||started!==session.token)return '';const url=URL.createObjectURL(blob);photos.set(id,url);return url}finally{pendingPhotos.delete(id)}})();pendingPhotos.set(id,job);return job}
function addImg(id,label,attrs={}){const img=text('img');img.alt=label||asset(id)?.name||'项目参考图';img.draggable=false;Object.assign(img,attrs);if(photos.has(id))img.src=photos.get(id);else void photoUrl(id).then(u=>{if(u)img.src=u}).catch(()=>{img.alt+='（暂不可用）'});return img}
let serial=Promise.resolve();
function persist(op,expectedSession){const wait=serial.catch(()=>{}).then(async()=>{if(expectedSession&&session?.token!==expectedSession)throw new Error('成员身份已切换，请重新选图');busy++;drawStatus();try{const res=await api('op',op);await refresh();return res}finally{busy--;drawStatus()}});serial=wait;return wait}
function act(action,fields={}){return persist({id:uid(),project:state.project,action,...fields})}
function persistentAct(action,fields={}){const op={id:uid(),project:state.project,action,...fields};const k=key('queue');const rest=readGlobal(k,[]);localStorage.setItem(k,JSON.stringify([...rest,op]));const finish=()=>localStorage.setItem(k,JSON.stringify(readGlobal(k,[]).filter(x=>x.id!==op.id)));return persist(op).then(r=>{finish();return r},e=>{if(e.status&&e.status<500)finish();throw e})}
let draining=false;
async function retry(){if(!session||!state||draining||busy||!navigator.onLine)return;draining=true;try{for(const op of recall('queue',[])){try{await persist(op);store('queue',recall('queue',[]).filter(x=>x.id!==op.id))}catch(e){if(!session||!e.status||e.status>=500)break;store('queue',recall('queue',[]).filter(x=>x.id!==op.id));tell(e.message)}}}finally{draining=false}}
const matches=(a,b)=>JSON.stringify(a)===JSON.stringify(b);
function stash(page,data){
 const current=editing?.page?.id===page.id?editing.page:page;
 const drafts=recall('drafts',{}), old=drafts[page.id];
 drafts[page.id]={base:current.version,data,...(old?.op?.base===current.version?{op:old.op}:{})};
 store('drafts',drafts);
}
function stashTable(page,data){try{stash(page,data)}catch{tell('本机草稿写入失败，请保留此页并手动保存')}}
async function savePage(page,data){
 const current=editing?.page?.id===page.id?editing.page:page, old=recall('drafts',{})[page.id];
 const alreadyPending=old?.op?.base===current.version;
 const op=alreadyPending?old.op:{id:uid(),project:state.project,action:'wbPageSet',target:page.id,base:current.version,data:clone(data)};
 const drafts=recall('drafts',{});drafts[page.id]={data:old?.data??data,base:current.version,op};
 try{store('drafts',drafts)}catch{tell('本机空间不足，正在直接保存到项目')}
 const res=await persist(op);
 if(res.outcome==='saved'){
  const list=recall('drafts',{}),latest=list[page.id]?.data??data;
  if(matches(latest,op.data))delete list[page.id];else list[page.id]={data:latest,base:op.base+1};
  try{store('drafts',list)}catch{tell('项目已保存；本机草稿无法更新')}
  if(editing?.page?.id===page.id){editing.page={...current,data:op.data,version:op.base+1};editing.conflict=false}
  if(!matches(data,op.data))return savePage(page,data);
  tell('已保存到项目');
 }else{
  if(editing?.page?.id===page.id)editing.conflict=true;
  showInspector('conflicts');
 }
 return res;
}
async function flush(){
 const target=editor;if(!target)return true;
 do{const res=await target.flush();if(res?.outcome==='conflict'){showInspector('conflicts');return false}}while(editor===target&&target.dirty);
 return true;
}
function canonical(part){return (part||'list').replace(/^#/,'').split('?')[0]||'list'}
const isFieldView=path=>path==='timeline'||path.startsWith('field/');
const fieldSection=()=>route.startsWith('field/shot/')?'shots':route.startsWith('field/prop/')?'props':route;
let fieldVisit=null,fieldRevision=-1,updateTimeline=null;
const fieldVisits=new Map();
function rememberField(){
 if(!fieldVisit||!isFieldView(route))return;
 const active=document.activeElement,focus=active?.closest('[data-field-focus]')?.dataset.fieldFocus;
 fieldVisit.top=window.scrollY;fieldVisit.left=window.scrollX;
 if(focus)fieldVisit.focus=focus;
 fieldVisits.set(fieldVisit.key,fieldVisit);
 if(location.hash==='#'+route)history.replaceState({fieldVisit},'');
}
function restoreField(restored){
 if(!isFieldView(route))return;
 if(restored){
  const target=Array.from($('work').querySelectorAll('[data-field-focus]')).find(el=>el.dataset.fieldFocus===fieldVisit.focus);
  target?.focus({preventScroll:true});window.scrollTo(fieldVisit.left||0,fieldVisit.top||0);
 }else{window.scrollTo(0,0);const head=$('pageHead').querySelector('h1');if(head){head.tabIndex=-1;head.focus({preventScroll:true})}}
}
function reconcileField(){
 if(fieldRevision===state.revision||busy||$('panel').open||document.querySelector('.wb-prop-lightbox[open]'))return;
 if(updateTimeline){updateTimeline();fieldRevision=state.revision;return}
 if(editor?.dirty||editor?.interacting)return;
 rememberField();mount();restoreField(true);
}
async function navigate(to,force=false,options={}){
 to=canonical(to);if(to===route&&!force)return true;
 if(editor&&!force){
  if(editor.leaveField)editor.leaveField();
  else if(!await flush()){history.replaceState({fieldVisit},'','#'+(route||'list'));return false}
 }
 rememberField();const previous=route,oldVisit=fieldVisit;
 const incoming=location.hash==='#'+to?history.state?.fieldVisit:null;
 const saved=incoming?.scope===key('field')&&incoming.route===to?(fieldVisits.get(incoming.key)||incoming):null;
 fieldVisit=saved||{key:uid(),scope:key('field'),route:to,...(options.push?{parent:previous,callId:options.callId||oldVisit?.callId}:{} )};
 route=to;picker=null;drawer=null;updateTimeline=null;
 if(to==='shots'&&canComment()&&state.threads.length)asideMode='threads';
 if(options.push)history.pushState({fieldVisit},'','#'+route);
 else if(isFieldView(to)||location.hash!=='#'+route)history.replaceState({fieldVisit},'','#'+route);
 mount();restoreField(!!saved);return true;
}
function fieldBack(fallback){
 if(fieldVisit?.parent){editor?.leaveField?.();history.back();return}
 return navigate(fallback);
}
function fieldActions(){
 return {state,image:addImg,photo:viewPropPhoto,canComment,onError:fail,comment:compose,feedback:reply,
  openShot:id=>fieldVisit?.parent==='field/shot/'+id?fieldBack('shots'):navigate('field/shot/'+id,false,{push:true}),
  openProp:(page,id)=>navigate(`field/prop/${page}/${id}`,false,{push:true}),openPage:page=>navigate(destination(page),false,{push:true})};
}
function fieldMain(host,head){
 const [,kind,first,second]=route.split('/'),actions=fieldActions(),isShot=kind==='shot';
 const page=!isShot&&pageBy(first),record=page?.data?.rows?.find(item=>item.id===second&&item.cells.archive!=='已归档');
 const shot=isShot&&block(first),detail=isShot&&state.workbench.shotDetails.find(item=>item.id===first);
 const name=isShot?fieldShotLabel(state,first):record?.cells.name;
 const parent=fieldVisit.parent||'',backLabel=parent.startsWith('field/prop/')?'返回服化道':parent.startsWith('field/shot/')?'返回分镜':isShot?'返回当天通告':'返回服化道';
 const intro=text('div');intro.append(text('span',isShot?'镜头与分镜 / 拍摄现场':'拍摄准备 / 服化道','wb-kicker'),text('h1',name||(isShot?'镜头暂不可用':'条目暂不可用')));
 head.append(intro,button(backLabel,()=>fieldBack(isShot?'timeline':'props'),'wb-quiet'));
 if(isShot){
  const sourceCall=bySection('timeline')?.data.rows.find(item=>item.id===fieldVisit.callId&&item.cells.archive!=='已归档');
  renderFieldShot(host,{...actions,shotId:first,sourceCall,editShot:shot&&detail?()=>shotEditor(shot,detail):null,
   locateFeedback:thread=>{const anchor=thread.anchor;if(anchor.rect&&asset(anchor.target))showImage(anchor.target,{pageId:anchor.pageId,objectId:anchor.objectId},anchor.rect,anchor.detached||anchor.target!==detail.assetId);else return linkThread(thread)}});
 }else if(kind==='prop'&&page&&isPropTable(page)&&record){
  const draft=recall('drafts',{})[page.id],initial=draft?.data?{...page,data:draft.data,version:draft.base??page.version}:page;
  if(draft?.data&&initial.version!==page.version)host.append(p('本机条目草稿尚未提交，团队版本已变化；保存时将保留双方内容供核对。','wb-warning'));
  editing={page:initial,tier:state.workbench.tier,conflict:false};editor=drawTable(page,initial.data,host,!!draft?.data,record.id);
 }else host.append(p('条目已归档、已移除或不属于此项目。','wb-hint'));
}
window.addEventListener('pagehide',rememberField);
if('scrollRestoration' in history)history.scrollRestoration='manual';
function mount(){if(!session||!state)return;editor?.destroy?.();editor=null;editing=null;$('inspectorTools').replaceChildren();status(false);loadLayout();const inList=['list','recent','templates'].includes(route);$('library').hidden=!inList;$('work').hidden=inList;$('login').hidden=true;for(const h of ['people','deliver','save','sync'])$(h).hidden=false;$('save').hidden=inList;$('crumb').textContent=inList?'摄影工作室 / 策划案':`策划案 / ${title()}`;if(inList){drawList();return}drawLayout();drawNavigator();drawMain();drawAside();drawStatus()}
function pageForRoute(){return route.startsWith('p/')?pageBy(route.slice(2)):bySection(route)}
function destination(page){return page.section&&sectionNames[page.section]?page.section:'p/'+page.id}
function lastOpen(){return recall('recent',null)}
function rememberOpen(){store('recent',{project:state.project,at:Date.now()})}
function drawList(){const el=$('library');el.replaceChildren();const top=text('div','','wb-library-top');const head=text('div');head.append(text('span',route==='templates'?'PAGE TEMPLATES / 新增体验':'GUANGJING / PLANNING','wb-kicker'),text('h1',route==='templates'?'策划页模板':route==='recent'?'最近项目':'策划案'),p(route==='list'?'基础版列表 · 按项目打开同一份策划。项目成员权限另在右上角管理。':route==='recent'?'新增视图 · 本机最近打开记录':'新增体验 · 将模板加到当前项目，保留已有页面。'));top.append(head,row(button('策划案列表',()=>navigate('list'),route==='list'?'wb-primary':''),button('最近项目',()=>navigate('recent'),route==='recent'?'wb-primary':''),button('页面模板',()=>navigate('templates'),route==='templates'?'wb-primary':'')));el.append(top);if(route==='templates'){drawTemplates(el);return}
 const overview=overviewData(), openState=overview.status||'草稿', locationLabel=overview.location||'地点待定', date=overview.date||'日期待定';
 const hero=text('section','','wb-library-cover'), copy=text('div','','copy');copy.append(text('span','PHOTOGRAPHY / PRODUCTION','wb-kicker'),text('h2',title()),p([overview.location,overview.keywords].filter(Boolean).join(' · ')||'项目简报、参考素材与拍摄执行'),row(button('打开策划',async()=>{rememberOpen();await navigate('overview')},'wb-primary'),bySection('mood')&&button('打开情绪板',async()=>{rememberOpen();await navigate('mood')})));hero.append(copy,cover()?addImg(cover().id,cover().name):text('div','项目参考图','wb-cover-fallback'));el.append(hero);
 const table=text('div','','wb-catalog');const q=field('搜索策划案');q.type='search';q.placeholder='搜索项目、人物、日期或地点';const f=select('策划案状态',[...new Set(['全部','进行中','草稿','已完成',openState])].map(s=>[s,s]));const listings=text('div');table.append(row(text('strong','策划案列表'),q,f),listings);el.append(table);function filter(){const meta=`${title()} ${overview.location||''} ${overview.date||''} ${overview.people||''} ${state.project}`;listings.replaceChildren();if((f.value!=='全部'&&f.value!==openState)||!meta.toLowerCase().includes(q.value.trim().toLowerCase())||(route==='recent'&&lastOpen()?.project!==state.project)){listings.append(p('没有符合条件的策划案。','wb-hint'));return}const r=text('div','','wb-list-row'),subject=text('div');subject.append(text('strong',title()),p(state.project.slice(0,8)+' · '+locationLabel));r.append(subject,p(date),text('span',openState,'wb-chip'),p(`${assets().length} 张参考图 · ${state.order.length} 镜`),button('打开',async()=>{rememberOpen();await navigate('overview')}));listings.append(r)}q.oninput=f.onchange=filter;filter();el.append(p('这个局域网入口托管当前这份策划。打开公司已有的策划副本时，导入会创建单独的入口。'))}
function drawNavigator(){if(!state||['list','recent','templates'].includes(route))return;const project=$('projectHead');project.replaceChildren(button('‹ 策划案列表',()=>navigate('list'),'wb-quiet'),text('strong',title()),text('span',levels[state.workbench.tier],'wb-badge'));const nav=$('sections');nav.replaceChildren();
 for(const [group,items] of sections){nav.append(text('h3',group));for(const [id,label,ico] of items){const el=button('',()=>navigate(id));el.append(text('span',ico),text('span',label));if(fieldSection()===id)el.setAttribute('aria-current','page');nav.append(el)}}
 const pages=$('pages');pages.replaceChildren(row(text('h3','多页策划'),button('＋ 新建',()=>addPageDialog()),button('模板',()=>navigate('templates'))));const active=route.startsWith('field/')?(route.startsWith('field/prop/')?pageBy(route.split('/')[2]):bySection('shots')):pageForRoute();
 for(const b of state.workbench.pages){const item=button('',()=>navigate(destination(b)),'wb-thumb'+(active?.id===b.id?' active':''));item.draggable=true;item.dataset.page=b.id;item.ondragstart=e=>{e.dataTransfer.setData('application/x-planning-page',b.id);e.dataTransfer.effectAllowed='move'};item.ondragover=e=>{if(e.dataTransfer.types.includes('application/x-planning-page'))e.preventDefault()};item.ondrop=e=>{const id=e.dataTransfer.getData('application/x-planning-page');if(!id||id===b.id)return;e.preventDefault();void positionPage(id,b.id).catch(fail)};const d=b.kind==='canvas'?b.data.objects.find(o=>o.kind==='image')?.assetId:b.kind==='doc'?b.data.assetIds?.[0]:null;item.append(d?addImg(d,'',{className:'mini'}):text('span',kindNames[b.kind],'mini'),text('strong',b.title));pages.append(item)}if(state.workbench.archivedPages?.length)pages.append(button('恢复已移除页面',recoverPages));const account=$('account');account.replaceChildren(text('span',state.me.name,'wb-chip'),button('我的身份',myIdentity));}
async function positionPage(id,after){if(!await flush())return;const before=state.workbench.pages.map(p=>p.id),idx=before.indexOf(id);const res=await act('wbPageMove',{target:id,after,base:state.workbench.pageOrderVersion});if(res.outcome==='saved'){const undoAfter=before[idx-1]||empty;pageUndo={do:()=>act('wbPageMove',{target:id,after:undoAfter,base:state.workbench.pageOrderVersion}),label:'已恢复页序'};tell('已保存页序');drawNavigator()}}
let pageUndo=null;
async function undoPage(){if(!pageUndo)return tell('这次打开后没有可撤销的页面操作');if(!await flush())return;const task=pageUndo,r=await task.do();if(r.outcome==='saved'){pageUndo=null;tell(task.label);if(!pageForRoute())await navigate('overview',true);else mount()}}
const pg=(type,value)=>({id:uid(),type,text:value,marks:[]});
const obj=(kind,x,y,w,h,rest)=>({id:uid(),kind,x,y,w,h,rotate:0,...rest});
function canvasTemplate(layout){const slate='#355342',tan='#bca085';if(layout==='lighting')return{width:1000,height:670,objects:[obj('shape',68,80,860,515,{fill:'#e1e8de',shape:'rect'}),obj('shape',447,270,110,110,{fill:tan,shape:'ellipse'}),obj('text',391,398,270,52,{text:'人物 / 衣领朝北',marks:[{start:0,end:8,size:28,bold:true}]}),obj('arrow',240,195,160,35,{rotate:26,fill:slate}),obj('text',170,154,240,65,{text:'主光 · 北窗左前',marks:[{start:0,end:8,size:23}]}),obj('arrow',648,263,135,35,{rotate:165,fill:slate}),obj('text',665,222,240,50,{text:'辅光 · 白色反光板',marks:[{start:0,end:10,size:24}]}),obj('line',484,418,40,75,{rotate:90,fill:slate}),obj('text',438,505,245,58,{text:'相机 · 85 mm'}),obj('text',120,515,245,48,{text:'以人物为原点 ｜俯视'})]};return{width:1000,height:670,objects:[obj('shape',30,27,941,612,{fill:'#F0EBDF',shape:'rect'}),obj('text',66,53,745,100,{text:'秋冬色彩研究',marks:[{start:0,end:6,size:58,bold:true,color:slate}]}),obj('text',68,136,790,48,{text:'LOOKBOOK  /  领口、面料与侧逆光',marks:[{start:0,end:21,size:20,italic:true,color:slate}]}),...['#39433D','#A18973','#B9BCAD','#D4C39F'].map((fill,i)=>obj('shape',70+i*74,549,64,47,{shape:'rect',fill}))]}}
const templates=[['mood','情绪板','canvas','自由贴图、裁切、色板与来源标注'],['brief','项目简报','doc','客户需求、创意方向、交付规格三段'],['call','拍摄通告','table','时间、地点、人员、服装与场景安排'],['lighting','灯位图','canvas','主光、辅光、人物和相机的俯视示意']];
function makeTemplate(k){if(k==='mood'||k==='lighting')return canvasTemplate(k);if(k==='brief')return{paragraphs:[pg('h1','项目简报'),pg('h2','客户需求'),pg('p','填写需要解决的拍摄问题。'),pg('h2','创意方向'),pg('p','记录色彩、光线与人物表达。'),pg('h2','交付规格'),pg('p','列出用途、数量、尺寸和交付时间。')]};if(k==='call'){const c=[['start','时间'],['place','地点'],['crew','人员'],['look','服装'],['scene','场景安排']];return{columns:c.map(([key,label])=>({key,label})),rows:[{id:uid(),cells:{start:'08:30',place:'北窗摄影棚',crew:'摄影、造型',look:'Look 01',scene:'检查外套领口与样衣编号'}}]}}return undefined}
function drawTemplates(host){const deck=text('div','','wb-overview-grid');for(const [key,label,kind,desc] of templates){const item=text('article','','wb-overview-card');item.append(text('span',kindNames[kind],'wb-kicker'),text('h2',label),p(desc),button('套用「'+label+'」模板',()=>addPage(label+' · 副本',kind,makeTemplate(key)),'wb-primary'));deck.append(item)}host.append(deck)}
function addPageDialog(){const box=modal('新建策划页');const name=field('页面名称','新策划页'), type=select('页面类型',[['doc','文档页'],['table','表格页'],['canvas','自由画布'],['shots','镜头清单视图']]);box.append(labeled('页面名称',name),labeled('页面类型',type),row(button('创建页面',async()=>{await addPage(name.value.trim(),type.value);close()},'wb-primary'),button('从模板新建',async()=>{close();await navigate('templates')})));}
async function addPage(title,kind,data,section){if(!title)throw new Error('请填写页面名称');if(!await flush())return;const id=uid();const res=await act('wbPageAdd',{id,text:title,kind,...(data?{data}:{}),...(section?{section}:{})});if(res.outcome==='saved'){pageUndo={do:()=>act('wbPageDelete',{target:id,base:pageBy(id).version}),label:'已撤销新建页面'};close();await navigate('p/'+id,true)}}
function recoverPages(){const box=modal('恢复已移除页面');for(const b of state.workbench.archivedPages||[])box.append(row(text('strong',b.title),button('恢复',async()=>{const r=await act('wbPageRestore',{target:b.id,base:b.version});if(r.outcome==='saved'){close();await navigate(destination(pageBy(b.id)),true)}})))}
async function renamePage(b){const name=await openValue('重命名页面',b.title);if(!name||name===b.title||!await flush())return;const res=await act('wbPageSet',{target:b.id,text:name,base:pageBy(b.id).version});if(res.outcome==='saved'){pageUndo={do:()=>act('wbPageSet',{target:b.id,text:b.title,base:pageBy(b.id).version}),label:'已撤销重命名'};mount()}}
function pageActions(b){const box=modal('页面操作');box.append(row(button('重命名',()=>renamePage(b)),button('复制页面',async()=>{if(!await flush())return;const current=pageBy(b.id),data=clone(current.data),props=isPropTable(current);if(props)data.rows=data.rows.map(copyPropRecord);await addPage(current.title+' · 副本',current.kind,data,props?'props-copy':undefined)}),button('移到第一位',async()=>{await positionPage(b.id,empty);close()}),button('移到最后一位',async()=>{const last=state.workbench.pages.filter(p=>p.id!==b.id).at(-1);if(last)await positionPage(b.id,last.id);close()})));if(!b.section||b.section==='props-copy')box.append(button('移除页面',async()=>{if(!await flush())return;const r=await act('wbPageDelete',{target:b.id,base:pageBy(b.id).version});if(r.outcome==='saved'){const archived=state.workbench.archivedPages.find(a=>a.id===b.id);pageUndo={do:()=>act('wbPageRestore',{target:b.id,base:archived.version}),label:'已恢复页面'};close();await navigate('overview',true)}}));}
function drawMain(){const b=pageForRoute(),host=$('canvasHost'),head=$('pageHead');host.replaceChildren();head.replaceChildren();host.removeAttribute('data-editor-dirty');fieldRevision=state.revision;updateTimeline=null;if(route.startsWith('field/')){fieldMain(host,head);return}const label=route==='timeline'?'当天通告':sectionNames[route]||b?.title||'项目概览';const intro=text('div');intro.append(text('span',route.startsWith('p/')?'策划页 / '+(b?kindNames[b.kind]:''):'策划中心 / '+(b?kindNames[b.kind]:'项目'),'wb-kicker'),text('h1',route==='brief'?'文字 · '+(b?.title||'项目简报'):label));if(attachmentNotes[route])intro.append(p(attachmentNotes[route]));head.append(intro,row(b&&button('页面操作',()=>pageActions(b)),button('撤销页面操作',undoPage),button('交付与审阅',deliveryMenu)));
 if(b?.notices?.length){const report=text('details','','wb-hint');report.append(text('summary',`分享资料说明（${b.notices.length}）`));for(const n of b.notices)report.append(p(`${n.item}：${n.message}`));host.append(report)}
 if(!b){
  if(route.startsWith('p/')){host.append(p('暂未读到这张页面。若是同事刚创建的页面，更新同步后会自动打开。','wb-hint'));return}
  if(route==='overview')drawOverview(null,host,false);host.append(p('当前项目还没有这张页面，可以从模板新增。','wb-hint'),button('选择模板',()=>navigate('templates')));return;
 }
 if(b.kind==='shots'){drawShots();return}
 if(route==='reference'){drawReference(host);return}
 if(route==='timeline'&&b.kind==='table'){
  updateTimeline=renderFieldTimeline(host,{getData:()=>pageBy(b.id)?.data||{rows:[]},getState:()=>state,visit:fieldVisit,text,button,field,
   openShot:(id,callId)=>navigate('field/shot/'+id,false,{push:true,callId}),editTable:()=>navigate('p/'+b.id,false,{push:true})});return;
 }
 if(b.section==='timeline')intro.append(button('查看当天通告',()=>fieldVisit.parent==='timeline'?fieldBack('timeline'):navigate('timeline')));
 const draft=recall('drafts',{})[b.id], draftBase=draft?.base??draft?.op?.base;
 const initialDirty=!!draft?.data, shown=initialDirty?{...b,data:draft.data,version:draftBase??b.version}:b;
 if(initialDirty)tell(shown.version===b.version?'已恢复本机草稿，保存后团队即可看到。':'已恢复本机草稿。项目版本已变化，保存时会保留双方内容供核对。');
 editing={page:shown,tier:state.workbench.tier,conflict:false};const context={page:shown,initialDirty,get assets(){return assets()},save:data=>savePage(b,data),onDirty:status,onDraft:data=>stash(b,data),toast:tell,canComment:canComment(),pickAsset,annotateText:compose,annotateImage:compose,focus:null,inspectorMount:$('inspectorTools'),revealFormat:options=>showInspector('format',options)};
 if(route==='overview'){drawOverview(shown,host,initialDirty);return}
 if(b.kind==='table'){editor=drawTable(b,shown.data,host,initialDirty);return}
 if(b.kind==='doc'||b.kind==='canvas'){
  const urlEpoch=++assetEpoch,ready=assets().filter(a=>!a.url).map(a=>photoUrl(a.id).catch(()=>''));
  const render=b.kind==='doc'?renderDocument:renderCanvas;
  const stage=text('div');if(route==='lighting'){const lights=bySection('lights');if(lights)host.append(row(button('打开灯具清单',()=>navigate('p/'+lights.id))))}host.append(stage);
  editor=render(stage,context);if(ready.length)void Promise.all(ready).then(()=>{if(urlEpoch===assetEpoch&&editing?.page?.id===b.id)editor?.refreshAssets?.()});
 }
}
function inputGuard(container){
 const composing=new Set();
 return {
  bind(control,commit){
   control.addEventListener('compositionstart',()=>composing.add(control));
   control.addEventListener('compositionend',()=>{if(composing.delete(control))commit()});
   control.addEventListener('input',e=>{if(!e.isComposing&&!composing.has(control))commit()});
  },
  get interacting(){return composing.size>0||!!(document.activeElement&&container.contains(document.activeElement)&&document.activeElement.matches('input,textarea,select'))},
  requireComplete(){if(composing.size)throw new Error('请先完成输入法选字，再保存')}
 };
}
function drawOverview(b,host,initialDirty){const grid=text('div','','wb-overview-grid');for(const [name,value,to] of [['策划页面',state.workbench.pages.length,'brief'],['镜头与分镜',state.order.length,'shots'],['项目参考图',assets().length,'reference'],['灯位与照明','俯视方案','lighting']]){const tile=text('article','','wb-overview-card');tile.append(text('span',name,'wb-kicker'),text('span',String(value),'wb-count'),button('打开'+name,()=>navigate(to)));grid.append(tile)}host.append(grid);if(b){const data=clone(b.data), item=data.rows[0];if(item){const meta=text('article','','wb-overview-card'),guard=inputGuard(meta);meta.style.marginTop='14px';meta.append(text('h2','项目拍摄信息'));for(const column of data.columns){const current=item.cells[column.key]||'';const area=column.key==='status'?select(column.label,[...new Set(['草稿','进行中','已完成',current].filter(Boolean))].map(v=>[v,v]),current):field(column.label,current,'textarea');if(area.tagName==='TEXTAREA')area.rows=column.key==='aim'?3:2;guard.bind(area,()=>{if(item.cells[column.key]===area.value)return;item.cells[column.key]=area.value;stashTable(b,data);status(true)});meta.append(labeled(column.label,area))}host.append(meta);status(initialDirty);editor={get dirty(){return dirty},get interacting(){return guard.interacting},async flush(){guard.requireComplete();if(!dirty)return {outcome:'saved'};const payload=clone(data),result=await savePage(b,payload);if(result.outcome==='saved'&&matches(data,payload))status(false);return result},destroy(){}}}}}
function copyPropRecord(record){
 const next=clone(record);
 if(next.assetIds)next.assetIds=next.assetIds.filter(id=>asset(id));
 return next;
}
// Keep the full resolution viewer separate from the record dialog and its live form.
function viewPropPhoto(id,trigger){
 const image=asset(id);if(!image)return tell('原图片不可用');
 const dialog=text('dialog','','wb-prop-lightbox'), toolbar=text('div','','wb-prop-toolbar');
 const viewport=text('div','','wb-prop-viewport'), stage=text('div','','wb-prop-stage'), img=text('img');
 const title=text('strong',image.name), dimensions=text('span','','wb-prop-size');
 const fitButton=button('适合窗口',()=>setMode('fit')), originalButton=button('原始尺寸',()=>setMode('original'));
 const dismiss=button('关闭大图',()=>dialog.close(),'wb-prop-dismiss');
 const loading=text('div','','wb-prop-load'), message=text('p'), again=button('重新加载',load);
 let lastPosition=null, drag=null;

 dialog.setAttribute('aria-label','原图 · '+image.name);dialog.dataset.mode='fit';
 title.title=image.name;img.alt=image.name;img.draggable=false;img.hidden=true;
 fitButton.setAttribute('aria-pressed','true');originalButton.setAttribute('aria-pressed','false');
 originalButton.title='一个图像像素对应一个 CSS 像素；可滚动、触控板移动或拖动查看局部';
 viewport.setAttribute('aria-label','图片查看区域');viewport.tabIndex=0;
 message.setAttribute('role','status');loading.append(message,again);
 toolbar.append(title,dimensions,fitButton,originalButton,dismiss);
 stage.append(img);viewport.append(stage,loading);dialog.append(toolbar,viewport);document.body.append(dialog);

 function setMode(next){
  if(dialog.dataset.mode===next)return;
  if(next==='fit')lastPosition=[viewport.scrollLeft,viewport.scrollTop];
  dialog.dataset.mode=next;
  fitButton.setAttribute('aria-pressed',String(next==='fit'));
  originalButton.setAttribute('aria-pressed',String(next==='original'));
  if(next==='original'){
   const [x,y]=lastPosition||[(viewport.scrollWidth-viewport.clientWidth)/2,(viewport.scrollHeight-viewport.clientHeight)/2];
   viewport.scrollTo(x,y);
  }else viewport.scrollTo(0,0);
  viewport.focus({preventScroll:true}); // Native keyboard, wheel and touchpad scrolling stay inside this view.
 }
 img.onpointerdown=e=>{
  if(dialog.dataset.mode!=='original'||e.pointerType!=='mouse'||e.button!==0)return;
  e.preventDefault();img.setPointerCapture(e.pointerId);
  drag={x:e.clientX,y:e.clientY,left:viewport.scrollLeft,top:viewport.scrollTop};
 };
 img.onpointermove=e=>{if(drag)viewport.scrollTo(drag.left+drag.x-e.clientX,drag.top+drag.y-e.clientY)};
 img.onlostpointercapture=()=>{drag=null};
 dialog.onclick=e=>{if(e.target===dialog||e.target===stage||e.target===viewport)dialog.close()};
 dialog.onkeydown=e=>{if(e.key==='Escape')e.stopPropagation()};
 dialog.oncancel=e=>{e.preventDefault();dialog.close()};
 dialog.onclose=()=>{dialog.remove();if(trigger.isConnected)trigger.focus({preventScroll:true})};
 dialog.showModal();dismiss.focus({preventScroll:true});
 async function load(){
  img.hidden=true;loading.hidden=false;again.hidden=true;fitButton.disabled=originalButton.disabled=true;message.textContent='正在加载原图…';
  try{
   const url=await photoUrl(id);if(!url)throw new Error();img.src=url;await img.decode();
   if(!dialog.open)return;
   img.hidden=false;loading.hidden=true;fitButton.disabled=originalButton.disabled=false;
   dimensions.textContent=`${img.naturalWidth} × ${img.naturalHeight} px`;
  }
  catch{if(dialog.open){message.textContent='原图暂不可用';again.hidden=false}}
 }
 void load();
}
function propPhotoStrip(page,record,controls,draft=state,detail=false){
 const strip=text('div','','wb-prop-strip'),gallery=text('div','','wb-prop-gallery');
 strip.dataset.photoPage=page.id;strip.dataset.photoRecord=record.id;strip.append(gallery);
 function paint(){
  const refs=record.assetIds||[],old=new Map([...gallery.children].map(node=>[node.dataset.asset,node]));
  for(const [index,id] of refs.entries()){
   const a=asset(id,controls?state:draft);let thumb=old.get(id);
   if(!thumb){thumb=button('',()=>viewPropPhoto(id,thumb),'wb-prop-thumb');thumb.dataset.asset=id;thumb.dataset.fieldFocus='photo:'+id}
   if(!thumb.firstChild||!!thumb.querySelector('img')!==!!a){
    thumb.setAttribute('aria-label',a?'查看原图：'+a.name:'原图片不可用');thumb.disabled=!a;
    thumb.replaceChildren(a?addImg(id,a.name):text('span','原图片不可用'));if(detail&&a)thumb.append(text('span',a.name,'wb-prop-caption'));
   }
   if(gallery.children[index]!==thumb)gallery.insertBefore(thumb,gallery.children[index]||null);
   old.delete(id);
  }
  for(const thumb of old.values())thumb.remove();
 }
 paint();strip.addEventListener('propimages',paint);if(detail){const none=p('该条目暂无配图。','wb-field-empty');const availability=()=>none.hidden=!!record.assetIds?.length;availability();strip.append(none);strip.addEventListener('propimages',availability)}if(!controls)return strip;
 const input=text('input'),label=button('添加图片',()=>input.click()),message=text('span','','wb-meta'),again=button('重试上传',controls.retry);
 input.type='file';input.multiple=true;input.accept='image/jpeg,image/png,.jpg,.jpeg,.png';input.hidden=true;input.setAttribute('aria-label','为本条记录添加图片');message.setAttribute('role','status');
 input.onchange=()=>{const files=Array.from(input.files);input.value='';if(files.length)void controls.select(files)};
 function showTransfer(){const transfer=controls.state(),full=(record.assetIds||[]).length>=maxPropPhotos;label.disabled=!!transfer?.running||full;again.hidden=!transfer?.files.length||transfer.running;message.textContent=transfer?.message||(full?`已达到 ${maxPropPhotos} 张上限`:'')}
 strip.append(row(label,input,again,message));strip.addEventListener('propimages',showTransfer);showTransfer();return strip;
}
function checkPropFiles(files,available){
 if(files.length>available)throw new Error(`每条记录最多 ${maxPropPhotos} 张图片；还可添加 ${available} 张`);
 for(const file of files){
  if(!['image/jpeg','image/png'].includes(file.type)&&!/[.](jpe?g|png)$/i.test(file.name))throw new Error('请选择 JPG 或 PNG 图片');
  if(!file.size||file.size>5*1024*1024)throw new Error('单张图片必须小于或等于 5 MiB，且不能为空');
 }
}
async function propFile(file,page,record,expectedSession){
 const bytes=await file.arrayBuffer(),digest=Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',bytes)),b=>b.toString(16).padStart(2,'0')).join('');
 if(session?.token!==expectedSession)throw new Error('成员身份已切换，请重新选图');
 const textName=file.name.slice(0,100),cacheKey='props-import:'+page.id+':'+record.id+':'+digest+':'+textName;
 const existing=assets().find(a=>a.hash?.toLowerCase()===digest);if(existing){localStorage.removeItem(key(cacheKey));return existing.id}
 let id=recall(cacheKey,null);if(!id||state.blocks.some(b=>b.id===id&&b.removed)){id=uid();store(cacheKey,id)}
 const image=await new Promise((ok,no)=>{const reader=new FileReader();reader.onload=()=>ok(reader.result.split(',')[1]);reader.onerror=()=>no(new Error('图片读取失败，请重试'));reader.readAsDataURL(file)});
 const res=await persist({action:'image',project:state.project,id,text:textName,image},expectedSession);
 if(res.outcome!=='saved'||!asset(id))throw new Error('图片上传未确认，请重试');
 if(session?.token===expectedSession)localStorage.removeItem(key(cacheKey));return id;
}
function drawTable(page,initial,host,initialDirty,onlyRecord=null){let data=clone(initial), localDirty=initialDirty, past=[], future=[], term='', filter='', focusId=null;const wrap=text('div','','wb-rows'),guard=inputGuard(wrap);host.append(wrap);status(localDirty);const mark=()=>{localDirty=true;stashTable(page,data);status(true)};const change=(fn,paint=true)=>{past.push(JSON.stringify(data));if(past.length>64)past.shift();future=[];fn();mark();if(paint)redraw()};function undo(redo){const from=redo?future:past,to=redo?past:future;if(!from.length)return tell(redo?'没有可重做的表格操作':'没有可撤销的表格操作');to.push(JSON.stringify(data));data=JSON.parse(from.pop());mark();redraw()}
 const isProps=isPropTable(page);let importing=0;
 function strip(record){
  const id=record.id,transferKey=page.id+':'+id,get=()=>propTransfers.get(transferKey);
  const redraw=()=>{for(const el of document.querySelectorAll('[data-photo-record]'))if(el.dataset.photoPage===page.id&&el.dataset.photoRecord===id)el.dispatchEvent(new Event('propimages'))};
  async function run(files){
   const last=get();if(last?.running)return;
   const transfer=last||{files:[],running:false,message:''};propTransfers.set(transferKey,transfer);
   if(files)transfer.files=files;if(!transfer.files.length)return;
   const current=()=>data.rows.find(r=>r.id===id),start=current(),token=session?.token;
   if(!start||!token){propTransfers.delete(transferKey);redraw();return}
   try{checkPropFiles(transfer.files,maxPropPhotos-(start.assetIds||[]).length)}catch(e){transfer.files=[];transfer.message=e.message;redraw();return}
   transfer.running=true;transfer.message='正在导入图片…';importing++;redraw();
   try{
    while(transfer.files.length){
     const assetId=await propFile(transfer.files[0],page,record,token),live=current();
     if(!live||session?.token!==token){if(get()===transfer)propTransfers.delete(transferKey);return}
     if(!live.assetIds?.includes(assetId)){
      if((live.assetIds||[]).length>=maxPropPhotos){transfer.files=[];throw new Error(`每条记录最多 ${maxPropPhotos} 张图片`)}
      change(()=>{(live.assetIds??=[]).push(assetId)},false);
     }
     transfer.files.shift();redraw();
    }
    transfer.message='图片已归到本条草稿；请点「保存修改」';
   }catch(e){
    if(e.status>=400&&e.status<500&&![408,429].includes(e.status))transfer.files=[];
    transfer.message=e.message;
   }finally{importing--;transfer.running=false;redraw()}
  }
  return propPhotoStrip(page,record,{state:get,retry:()=>run(),select:files=>run(files)},state,!!onlyRecord);
 }
 function editRecord(record){const box=modal('编辑'+(sectionNames[page.section]||page.title)+'记录');const cells=clone(record.cells);const controls=text('div','','wb-columns');for(const c of data.columns){if(c.key==='thumb'){const note=button(cells.thumb?'换项目图片':'关联项目图片',()=>{const chosen=modal('选取项目材料');assetOptions(chosen,[cells.thumb],id=>{cells.thumb=id;editRecord({...record,cells})});});controls.append(labeled(c.label,note));continue}const f=field(c.label,cells[c.key]||'');f.oninput=()=>cells[c.key]=f.value;controls.append(labeled(c.label,f))}if(isProps){box.append(strip(record));box.append(p('图片添加到条目草稿；应用下方文字后，使用顶部「保存修改」提交。'))}box.append(controls,row(button('应用到表格',()=>{change(()=>{const index=data.rows.findIndex(r=>r.id===record.id);data.rows[index].cells=cells});close()},'wb-primary'),button('取消',close)))}
 function draw(){wrap.replaceChildren();const top=text('div','','wb-filter'),q=field(page.title+'搜索',term);q.type='search';q.placeholder='筛选清单';q.oninput=()=>{term=q.value;filterRows()};top.append(q);const statuses=[...new Set(data.rows.map(r=>r.cells.status).filter(Boolean))];if(statuses.length>0){const opt=select('筛选状态',[['','所有状态'],...statuses.map(s=>[s,s])],filter);opt.onchange=()=>{filter=opt.value;filterRows()};top.append(opt)}top.append(button('新增记录',()=>{const r={id:uid(),cells:{}};change(()=>data.rows.push(r));editRecord(r)}),button('撤销表格操作',()=>undo(false)),button('重做',()=>undo(true)));wrap.append(top);if(isProps){const list=text('div','','wb-prop-list');wrap.append(list);q.oninput=()=>{term=q.value;drawCards()};if(statuses.length)top.querySelector('select').onchange=e=>{filter=e.target.value;drawCards()};function drawCards(){list.replaceChildren();for(const item of data.rows){if((filter&&item.cells.status!==filter)||!Object.values(item.cells).join(' ').toLowerCase().includes(term.toLowerCase()))continue;const card=text('article','','wb-prop-record');card.dataset.record=item.id;const fields=text('div','','wb-prop-fields');for(const c of [...data.columns].sort((a,b)=>Number(b.key==='name')-Number(a.key==='name'))){const v=field(c.label,item.cells[c.key]||'',c.key==='notes'?'textarea':'input');guard.bind(v,()=>{if(item.cells[c.key]!==v.value)change(()=>item.cells[c.key]=v.value,false)});const f=labeled(c.label,v);if(['name','notes'].includes(c.key))f.classList.add('wb-prop-wide');fields.append(f)}card.append(fields,strip(item),row(button('编辑详情',()=>editRecord(item)),button('复制记录',()=>change(()=>data.rows.splice(data.rows.indexOf(item)+1,0,{...copyPropRecord(item),id:uid()}))),data.columns.some(c=>c.key==='archive')?button(item.cells.archive==='已归档'?'恢复记录':'归档记录',()=>change(()=>item.cells.archive=item.cells.archive==='已归档'?'活动':'已归档')):button('移除记录',()=>change(()=>data.rows.splice(data.rows.indexOf(item),1)))));list.append(card)}if(!list.childElementCount)list.append(p('没有符合筛选条件的记录'))}drawCards();return}const t=text('table','','wb-table'),h=text('thead'),hr=text('tr');for(const c of data.columns)hr.append(text('th',c.label));hr.append(text('th','记录操作'));h.append(hr);const b=text('tbody');t.append(h,b);const frame=text('div','','wb-table-wrap');frame.append(t);wrap.append(frame);
 function filterRows(){b.replaceChildren();let count=0;for(const item of data.rows){if((filter&&item.cells.status!==filter)||!Object.values(item.cells).join(' ').toLowerCase().includes(term.toLowerCase()))continue;count++;const tr=text('tr');tr.dataset.record=item.id;tr.tabIndex=0;tr.ondblclick=()=>{focusId=item.id;editRecord(item)};tr.onkeydown=e=>{if(e.key==='Enter'&&e.target===tr)editRecord(item)};for(const c of data.columns){const td=text('td');if(c.key==='thumb'){if(item.cells.thumb&&asset(item.cells.thumb))td.append(addImg(item.cells.thumb,'造型图'));else td.append(p('未关联'));}else{const v=field(c.label,item.cells[c.key]||'');v.placeholder=c.label;guard.bind(v,()=>{if(item.cells[c.key]!==v.value)change(()=>item.cells[c.key]=v.value,false)});td.append(v)}tr.append(td)}const tail=text('td');tail.append(row(button('编辑详情',()=>editRecord(item)),button('复制记录',()=>change(()=>data.rows.splice(data.rows.indexOf(item)+1,0,{id:uid(),cells:clone(item.cells)}))),data.columns.some(c=>c.key==='archive')?button(item.cells.archive==='已归档'?'恢复记录':'归档记录',()=>change(()=>item.cells.archive=item.cells.archive==='已归档'?'活动':'已归档')):button('移除记录',()=>change(()=>data.rows.splice(data.rows.indexOf(item),1)))));tr.append(tail);b.append(tr)}if(!count){const tr=text('tr'),empty=text('td','没有符合筛选条件的记录');empty.colSpan=data.columns.length+1;tr.append(empty);b.append(tr)}}filterRows();}
 function redraw(){
  if(!onlyRecord){draw();return}
  wrap.replaceChildren();const record=data.rows.find(item=>item.id===onlyRecord);
  if(!record){wrap.append(p('本机草稿中没有这件条目。','wb-hint'));return}
  const notes=field('服化道备注',record.cells.notes||'','textarea');notes.dataset.fieldFocus='prop-notes';
  guard.bind(notes,()=>{if(notes.value!==record.cells.notes)change(()=>record.cells.notes=notes.value,false)});
  $('pageHead').querySelector('h1').textContent=record.cells.name||'未命名服化道';
  renderFieldProp(wrap,{...fieldActions(),page,record,notesControl:notes,photoControls:strip(record),editProp:()=>editRecord(record)});
 }
 function canLeave(){guard.requireComplete();if(importing)throw new Error('请等待图片导入完成，再保存或离开')}
 redraw();return {get dirty(){return localDirty},get interacting(){return guard.interacting||importing>0||!!document.querySelector('.wb-prop-lightbox[open]')},leaveField:onlyRecord?()=>{canLeave();if(localDirty)stash(page,data)}:null,async flush(){canLeave();if(!localDirty)return {outcome:'saved'};const payload=clone(data),res=await savePage(page,payload);if(res.outcome==='saved'&&matches(data,payload)){localDirty=false;status(false)}return res},destroy(){},undo:()=>undo(false)};}
function newShotDialog(){const box=modal('新增分镜');const name=field('镜头名称'), req=field('拍摄要求','','textarea');box.append(labeled('镜头名称',name),labeled('拍摄要求',req),button('新增并保存',async()=>{const r=await act('wbShotAdd',{text:name.value.trim(),data:{requirements:req.value,fields:{status:'待拍'}}});if(r.outcome==='saved'){close();drawShots()}},'wb-primary'))}
async function reorderShot(id,after){if(id===after)return;const result=await act('wbShotMove',{target:id,after,base:state.orderVersion});if(result.outcome==='saved'){shotFocus=id;drawShots();tell('已保存分镜顺序')}else showInspector('conflicts')}
function shotEditor(b,detail,initial){let image=initial?.assetId!==undefined?initial.assetId:detail.assetId;const box=modal('镜头详情 · '+b.text), name=field('镜头名称',initial?.name??b.text), values={}, loc=text('div','','wb-columns');loc.append(labeled('镜头名称',name));for(const [id,label] of shotFields){const val=id==='requirements'?detail.requirements:detail.fields[id]||'';let ctrl=id==='status'?select(label,['待拍','准备中','已拍','跳过'].map(s=>[s,s]),initial?.fields?.[id]||val||'待拍'):field(label,id==='requirements'?(initial?.requirements??val):(initial?.fields?.[id]??val),id==='requirements'||id==='remarks'?'textarea':'input');values[id]=ctrl;loc.append(labeled(label,ctrl))}for(const [k,v] of Object.entries(detail.fields||{}).filter(([k])=>!shotFields.some(([a])=>a===k))){const input=field(k,initial?.fields?.[k]??v);values[k]=input;loc.append(labeled(k,input))}
 const fields=()=>Object.fromEntries(Object.entries(values).filter(([k])=>k!=='requirements').map(([k,v])=>[k,v.value]));box.append(loc,p(image?'已关联：'+(asset(image)?.name||'参考图'):'还未绑定参考图'),row(button('关联参考图',()=>{const m=modal('关联参考图');assetOptions(m,[image],id=>shotEditor(b,detail,{name:name.value,requirements:values.requirements.value,fields:fields(),assetId:id}));}),image&&button('取消参考图关联',()=>shotEditor(b,detail,{name:name.value,requirements:values.requirements.value,fields:fields(),assetId:null}))),row(button('保存分镜',async()=>{const r=await act('wbShotSet',{target:b.id,base:detail.version,text:name.value.trim(),data:{requirements:values.requirements.value,assetId:image||null,fields:fields()}});if(r.outcome==='saved'){close();shotFocus=b.id;drawShots();tell('已保存分镜')}else{tell('分镜同时被修改，双方输入已保存到冲突');showInspector('conflicts')}},'wb-primary'),button('取消',close)))}
function shotMenu(b,d){const idx=state.order.indexOf(b.id),box=modal('分镜操作 · 第 '+(idx+1)+' 镜');const targets=select('移动到指定镜头后',[[empty,'移到第一位'],...shots().filter(([q])=>q.id!==b.id).map(([q])=>[q.id,'第 '+(state.order.indexOf(q.id)+1)+' 镜 · '+q.text])]);box.append(labeled('移到',targets),row(button('移动分镜',async()=>{await reorderShot(b.id,targets.value);close()}),idx>0&&button('上移',async()=>{await reorderShot(b.id,state.order[idx-2]||empty);close()}),idx<state.order.length-1&&button('下移',async()=>{await reorderShot(b.id,state.order[idx+1]);close()}),button('复制分镜',async()=>{const r=await act('wbShotAdd',{text:b.text+' · 副本',after:b.id,data:{requirements:d.requirements,assetId:d.assetId,fields:d.fields}});if(r.outcome==='saved'){close();drawShots()}}),button('归档分镜',()=>{const confirm=modal('归档这一镜？');confirm.append(p('分镜从现场清单移出，既有讨论保留。'),button('确定归档',async()=>{const r=await act('wbShotArchive',{target:b.id,base:d.version});if(r.outcome==='saved'){close();drawShots()}}));})));}
function dragShot(item,b){item.dataset.shot=b.id;item.draggable=true;item.ondragstart=e=>{if(e.target.closest('button,input')){e.preventDefault();return}shotDrag=b.id;e.dataTransfer.setData('application/x-planning-shot',b.id);e.dataTransfer.effectAllowed='move'};item.ondragover=e=>{if(shotDrag||e.dataTransfer.types.includes('application/x-planning-shot'))e.preventDefault()};item.ondrop=e=>{const id=e.dataTransfer.getData('application/x-planning-shot')||shotDrag;if(!id)return;e.preventDefault();shotDrag=null;void reorderShot(id,b.id).catch(fail)};item.ondragend=()=>shotDrag=null;item.oncontextmenu=e=>{e.preventDefault();shotMenu(b,state.workbench.shotDetails.find(d=>d.id===b.id))}}
function shotComment(b){compose({target:b.id,pageId:pageForRoute()?.id})}
function drawShots(){const page=pageForRoute();if(!page||page.kind!=='shots')return;const host=$('canvasHost');host.replaceChildren();const list=shots(), top=row(button('卡片',()=>{shotMode='cards';drawShots()},shotMode==='cards'?'wb-primary':''),button('列表',()=>{shotMode='table';drawShots()},shotMode==='table'?'wb-primary':''),button('＋ 新建镜头',newShotDialog),button('镜头列',shotColumnsDialog),p('拖动卡片或行改变顺序；镜号、参考与讨论跟随同一镜。'));host.append(top);top.style.marginBottom='12px';
 if(shotMode==='cards'){const grid=text('div','','wb-shot-grid');for(const [i,[b,d]] of list.entries()){const card=text('article','','wb-shot'+(shotFocus===b.id?' wb-focused':''));dragShot(card,b);card.append(row(text('span',String(i+1).padStart(2,'0'),'wb-num'),text('span',d.fields.status||'待拍','wb-chip')),text('h3',b.text),d.assetId?addImg(d.assetId,'镜头参考 '+b.text):text('div','等待关联参考图','placeholder'),p(d.requirements||'点击编辑填写拍摄要求'),row(button('编辑分镜',()=>shotEditor(b,d)),d.assetId&&button('打开现场参考',()=>showImage(d.assetId,{pageId:page.id,objectId:b.id})),canComment()&&button('分镜批注',()=>shotComment(b)),button('换序 / 更多',()=>shotMenu(b,d))));grid.append(card)}host.append(grid);return}
 const table=text('table','','wb-table'),head=text('thead'),hr=text('tr'), custom=shotCustomColumns();for(const label of ['镜号','状态','参考','名称','场景','景别','机位 / 镜头','人物动作','道具','灯光','预计分钟','备注',...custom,'操作'])hr.append(text('th',label));head.append(hr);table.append(head);const body=text('tbody');for(const [i,[b,d]] of list.entries()){const tr=text('tr','',''+(shotFocus===b.id?'wb-focused':''));dragShot(tr,b);tr.tabIndex=0;tr.ondblclick=()=>shotEditor(b,d);tr.onkeydown=e=>{if(e.key==='Enter'&&e.target===tr)shotEditor(b,d)};const reference=text('td');if(d.assetId)reference.append(button('现场参考',()=>showImage(d.assetId,{pageId:page.id,objectId:b.id})));else reference.textContent='—';tr.append(text('td',String(i+1).padStart(2,'0')),text('td',d.fields.status||'待拍'),reference,text('td',b.text));for(const k of ['scene','shotSize','cameraAndLens','requirements','props','lighting','estimatedMinutes','remarks',...custom])tr.append(text('td',k==='requirements'?d.requirements:(d.fields[k]||'')));const ack=text('td');ack.append(row(button('编辑',()=>shotEditor(b,d)),canComment()&&button('批注',()=>shotComment(b)),button('更多',()=>shotMenu(b,d))));tr.append(ack);body.append(tr)}table.append(body);const frame=text('div','','wb-table-wrap');frame.append(table);host.append(frame);}
function shotCustomColumns(){const base=new Set(shotFields.map(([k])=>k));return [...new Set(shots().flatMap(([,d])=>Object.keys(d.fields||{})).filter(k=>!base.has(k)))].filter(k=>!recall('hiddenColumns',[]).includes(k))}
function shotColumnsDialog(){const box=modal('镜头列');box.append(p('固定列复用桌面 12 个字段。以下自定义列可由每镜详情填写。隐藏仅影响本机列表。'));for(const col of shotCustomColumns())box.append(row(text('span',col),button('隐藏此列',()=>{store('hiddenColumns',[...recall('hiddenColumns',[]),col]);close();drawShots()})));const name=field('新建自定义列名称');box.append(labeled('新建自定义列名称',name),row(button('在当前镜头建立字段',async()=>{const target=shotFocus?shots().find(([b])=>b.id===shotFocus):shots()[0];if(!target||!name.value.trim())return tell('请填写字段名称');const [b,d]=target, k=name.value.trim();if(shotFields.some(([v])=>v===k)||['__proto__','prototype','constructor'].includes(k))return tell('这个字段名已保留');await act('wbShotSet',{target:b.id,base:d.version,data:{fields:{...d.fields,[k]:''}}});close();drawShots()}),button('恢复本机隐藏列',()=>{store('hiddenColumns',[]);close();drawShots()})));}
function drawReference(host){const wrap=text('div','','wb-rows'), heading=row(p('此处列出已纳入策划的图片；成员通过项目副本读取。'),'');wrap.append(heading);const b=pageForRoute();const board=button('打开参考图画布',()=>navigate('p/'+b.id));/* direct page id renders canvas, while desktop navigation remains the library */
 wrap.append(row(board,button('打开素材中转站',()=>showInspector('assets'))));const deck=text('div','','wb-shot-grid');for(const a of assets()){const item=text('article','','wb-shot');item.append(addImg(a.id,a.name),text('h3',a.name),p(a.source+' / 本项目共享'),row(button('查看大图',()=>showImage(a.id)),button('插入情绪板',async()=>{if(await navigate('mood'))editor?.insertAsset?.(asset(a.id))}),button('素材来源',()=>assetDetail(a))));item.oncontextmenu=e=>{e.preventDefault();assetDetail(a)};deck.append(item)}wrap.append(deck);host.append(wrap);}
function assetOptions(box,existing,choose){const grid=text('div','','wb-assets');for(const a of assets()){const b=button('',()=>choose(a.id),'wb-asset'+(existing.includes(a.id)?' active':''));b.append(addImg(a.id,a.name),text('strong',a.name),text('small',a.source));grid.append(b)}box.append(grid);if(!grid.childElementCount)box.append(p('素材中转站还没有共享参考图。','wb-hint'))}
function assetDetail(a){const box=modal('素材详情 · '+a.name);box.append(addImg(a.id,a.name),p('来源：'+a.source+'。共享范围：当前策划成员。'),p(a.hash?'内容摘要：'+a.hash:''),button('查看大图',()=>showImage(a.id)));const lic=licenseFor(a);if(lic){const link=text('a','原始来源 · CC0');link.href=lic;link.target='_blank';link.rel='noopener noreferrer';box.append(link)}}
const demoAssets=new Map([
 ['0884ecc7c547fa1f8c6505fac4dc5ec18ef08e437b224e6937a17d124ebea169',['服装','Autumn_fashion.jpg']],
 ['1c07f7b45e9e0593a6cdb9f0f95b60f9e2f983262daf7e570b67249205a7cb46',['样张','Fashion_model_portrait.jpg']],
 ['1212a14c1dc4dd873c81fd3fe76b370fac4be95f8a11d84eaec68fc9f5400107',['姿态','Hair_In_Wind.jpg']],
]);
function sampleAsset(a){return demoAssets.get(a.hash?.toLowerCase())}
function licenseFor(a){const sample=sampleAsset(a);return sample?'https://commons.wikimedia.org/wiki/File:'+sample[1]:''}
function inferCategory(a){return sampleAsset(a)?.[0]||'自有参考'}
function pickAsset(cb){const box=modal('从素材中转站选择');box.append(p('会把已共享的项目素材放进当前版式。'));assetOptions(box,[],id=>{const x=asset(id);close();void photoUrl(id).then(()=>cb(asset(id)||x)).catch(fail)});}
async function uploadFiles(list){if(!list?.length)return;for(const f of list){if(!['image/jpeg','image/png'].includes(f.type)&&!/[.](jpe?g|png)$/i.test(f.name))throw new Error('选择 JPG 或 PNG 项目图片');if(f.size>5*1024*1024)throw new Error('试点单张图片不超过 5 MiB');const data=await new Promise((resolve,reject)=>{const r=new FileReader();r.onload=()=>resolve(r.result.split(',')[1]);r.onerror=()=>reject(new Error('未能读取此图片'));r.readAsDataURL(f)});const id=uid();await act('image',{id,text:f.name.slice(0,100),image:data});await photoUrl(id);}drawAside();if(route==='reference')drawMain();tell('图片已保存为项目副本');}
async function insertSelectedAssets(redraw){
 const target=editor,identity=session,project=state?.project,page=editing?.page?.id,ids=[...selectedAssets];
 if(!target?.insertAsset||!page)return tell('先打开文档页或画布页');
 await Promise.all(ids.map(photoUrl));
 if(target!==editor||identity!==session||project!==state?.project||page!==editing?.page?.id||$('work').hidden){
  tell('页面已切换，未插入素材；已选素材保留，可在目标页面重新插入。');return;
 }
 const chosen=ids.map(asset);
 if(chosen.some(a=>!a)){tell('部分素材已不可用，已选素材保留，请检查后重试。');return}
 target.insertAsset(chosen);
 for(const id of ids)selectedAssets.delete(id);
 redraw();
}
function drawAside(){
 if(!state||$('work').hidden)return;
 for(const [id,tab] of inspectorTabs){tab.classList.toggle('active',id===asideMode);tab.setAttribute('aria-pressed',id===asideMode)}
 const body=$('asideBody'),tools=$('inspectorTools'),format=asideMode==='format';
 body.hidden=format;tools.hidden=!format||!tools.childElementCount;$('inspectorEmpty').hidden=!format||!!tools.childElementCount;
 if(format)return;
 body.replaceChildren();if(asideMode==='threads'){drawThreads(body);return}if(asideMode==='conflicts'){drawConflicts(body);return}body.append(text('h2','素材中转站'),p('项目共享素材。拖入页面，移除页面上的图片会保留项目副本。'));
 const file=text('input');file.type='file';file.accept='image/jpeg,image/png,.jpg,.jpeg,.png';file.multiple=true;file.setAttribute('aria-label','导入项目图片');file.onchange=()=>void uploadFiles(file.files).catch(fail);body.append(labeled('＋ 导入 JPEG / PNG',file));const type=select('按类型筛选',['全部','服装','姿态','样张','自有参考'].map(k=>[k,k]),assetKind);const q=field('搜索项目素材',assetQuery);q.type='search';q.placeholder='搜索当前项目图片';const proj=select('按项目筛选',[[state.project,title()]]);body.append(proj,type,q);const bulk=text('div'),grid=text('div','','wb-assets');body.append(bulk,grid);q.oninput=()=>{assetQuery=q.value;drawGrid()};type.onchange=()=>{assetKind=type.value;drawGrid()};function drawGrid(){const pool=assets().filter(a=>(assetKind==='全部'||inferCategory(a)===assetKind)&&a.name.toLowerCase().includes(assetQuery.trim().toLowerCase()));grid.replaceChildren();bulk.replaceChildren();if(selectedAssets.size>0)bulk.append(row(p(`已选 ${selectedAssets.size} 张`),button('插入已选素材',()=>insertSelectedAssets(drawGrid)),button('清除多选',()=>{selectedAssets.clear();drawGrid()})));for(const a of pool){const b=button('',()=>{if(selectedAssets.has(a.id))selectedAssets.delete(a.id);else selectedAssets.add(a.id);drawGrid()},'wb-asset'+(selectedAssets.has(a.id)?' active':''));b.draggable=true;b.dataset.asset=a.id;b.title='拖入页面；单击多选；双击预览';b.ondblclick=()=>assetDetail(a);b.oncontextmenu=e=>{e.preventDefault();assetDetail(a)};b.ondragstart=e=>{const ids=selectedAssets.has(a.id)?[...selectedAssets]:[a.id];e.dataTransfer.setData('application/x-planning-asset',JSON.stringify({ids}));e.dataTransfer.effectAllowed='copy'};b.append(addImg(a.id,a.name),text('strong',a.name),text('small','本项目共享 · '+inferCategory(a)));grid.append(b)}if(!pool.length)grid.append(p('没有符合条件的图片。','wb-hint'));}drawGrid();}
function readableConflict(value){try{const data=JSON.parse(value);return typeof data==='string'?data:JSON.stringify(data,null,2)}catch{return value}}
function drawConflicts(body){body.append(text('h2','保留双方输入'));if(!state.conflicts.some(c=>!c.closed)){body.append(p('当前没有待处理的冲突。','wb-hint'));return}for(const c of state.conflicts.filter(c=>!c.closed)){const card=text('article','','wb-thread');card.append(text('h3',(pageBy(c.target)?.title||block(c.target)?.text||'排序')+' · '+c.authorName),p('已经保存的内容'),text('pre',readableConflict(c.current)),p('未覆盖的另一份输入'),text('pre',readableConflict(c.submitted)));if(c.author===state.me.id||state.me.owner){const mine=recall('drafts',{})[c.target];if(mine?.data&&pageBy(c.target))card.append(button('用本机草稿重试（覆盖当前页）',async()=>{const conf=modal('确认采用本机草稿');conf.append(p('请先对照双方内容再决定。'),button('确认重试',async()=>{if(editing?.page?.id===c.target)editing.page=pageBy(c.target);const res=await savePage(pageBy(c.target),mine.data);if(res.outcome==='saved'){await act('ack',{target:c.id,flag:false});close();mount()}},'wb-primary'));}));card.append(button('保留服务器版本并结束冲突',async()=>{await act('ack',{target:c.id,flag:false});if(mine){const drafts=recall('drafts',{});delete drafts[c.target];store('drafts',drafts);mount()}drawAside()}))}body.append(card)}}
function anchorMeta(a,draft=state){const page=pageBy(a.pageId,draft);const shot=a.objectId&&block(a.objectId,draft)?.kind==='shot'?draft.workbench.shotDetails.find(d=>d.id===a.objectId):null;const placed=a.objectId&&!shot?page?.data.objects?.find(o=>o.id===a.objectId):null;const old=!!(a.rect&&((shot&&shot.assetId!==a.target)||(placed&&placed.assetId!==a.target)));return {page,old,label:old?'该批注基于旧图':a.detached?'原位置已移除':a.rect?`图片区域 · ${asset(a.target,draft)?.name||'参考图'}`:a.quote?`文字选区 · ${a.quote.slice(0,26)}`:'分镜 · '+(block(a.target,draft)?.text||'镜头')}}
function compose(anchor){if(!canComment())return tell('专业版或团队版可发批注。');const meta=anchorMeta(anchor),box=modal('添加批注'),area=field('批注内容','','textarea');box.append(p(meta.label),labeled('批注内容',area),row(button('发布批注',async()=>{if(!area.value.trim())return tell('请填写批注内容');if(editor&&!await flush())return;const base=pageBy(anchor.pageId)?.version||block(anchor.target)?.version||0;await persistentAct('comment',{anchor,text:area.value.trim(),base});close();showInspector('threads')},'wb-primary'),button('取消',close)));area.focus()}
async function linkThread(thread){const a=thread.anchor,{page,old,label}=anchorMeta(a);if(old){tell(label+'；打开批注时的图片。');showImage(a.target,{},a.rect,true);return}if(a.detached){tell('原位置已移除；保留历史讨论。');if(a.rect&&asset(a.target))showImage(a.target,{},a.rect,true);return}if(page?.kind==='shots'||block(a.target)?.kind==='shot'){if(!await navigate(page?destination(page):'shots'))return;const t=a.objectId||a.target;shotFocus=t;drawShots();const shotNode=[...document.querySelectorAll('[data-shot]')].find(n=>n.dataset.shot===t);shotNode?.scrollIntoView({block:'center'});if(a.rect)showImage(a.target,{pageId:page?.id,objectId:a.objectId},a.rect);return}if(page){const dest=page.section==='reference'&&a.objectId?'p/'+page.id:destination(page);if(!await navigate(dest))return;if(editor?.focusAnchor){await Promise.all(assets().map(a=>photoUrl(a.id).catch(()=>'')));if(pageForRoute()?.id===page.id)editor.focusAnchor(a);return}}if(a.rect&&asset(a.target)){showImage(a.target,{},a.rect);return}tell('无法定位这一处原位置。')}
function drawThreads(body){body.append(text('h2','讨论'));if(!canComment()){body.append(p('当前使用基础版。负责人在「项目成员」中可在本项目启用专业批注；项目内容保持。','wb-hint'));return}const seen=state.threads.slice().reverse();if(!seen.length)body.append(p('选中文字、分镜或圈取参考图的一部分来发起讨论。','wb-hint'));for(const t of seen){const meta=anchorMeta(t.anchor),card=text('article','','wb-thread');card.dataset.thread=t.id;card.append(row(text('h3',meta.label),text('span',t.resolved?'已解决':'待处理','wb-chip')));if(meta.old||t.anchor.detached)card.append(p(meta.old?'该批注基于旧图，请用原图核对。':'原位置已移除，历史讨论保留。','wb-warning'));for(const note of t.notes){const n=text('div','','wb-note');n.append(row(text('strong',note.name),p(new Date(note.at).toLocaleString('zh-CN',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit'}))),p(note.text,'wb-comment-text'));card.append(n)}card.append(row(button('定位',()=>linkThread(t)),button('回复',()=>reply(t)),button(t.resolved?'重新打开':'标为已解决',async()=>{const r=await persistentAct('status',{target:t.id,base:t.statusVersion,flag:!t.resolved});if(r.outcome==='conflict')showInspector('conflicts');else drawAside()})));body.append(card)}}
function reply(t){const box=modal('回复讨论'),input=field('回复内容','','textarea');box.append(labeled('回复内容',input),row(button('发送回复',async()=>{const s=input.value.trim();if(!s)return tell('请填写回复');await persistentAct('reply',{target:t.id,text:s});close();drawAside()},'wb-primary'),button('取消',close)));input.focus()}
function showImage(id,location={},selected=null,historyOnly=false){const a=asset(id);if(!a)return tell('这张参考图已移除。');const box=modal(a.name),photo=text('div','','wb-review-figure');const img=addImg(id,a.name);photo.append(img);let start=null,rect=selected,marker=null,enabled=false;function boxRect(){if(marker)marker.remove();marker=null;if(!rect)return;marker=text('i');Object.assign(marker.style,{left:rect[0]*100+'%',top:rect[1]*100+'%',width:rect[2]*100+'%',height:rect[3]*100+'%'});photo.append(marker)}const apply=button('添加区域批注',()=>{if(!rect||rect[2]<.008||rect[3]<.008)return tell('请拖出较大的批注框');compose({target:id,hash:a.hash,rect,pageId:location.pageId,objectId:location.objectId})});apply.disabled=true;
 const point=e=>{const b=img.getBoundingClientRect();return [Math.min(1,Math.max(0,(e.clientX-b.left)/b.width)),Math.min(1,Math.max(0,(e.clientY-b.top)/b.height))]};photo.onpointerdown=e=>{if(!enabled)return;start=point(e);photo.setPointerCapture(e.pointerId);e.preventDefault()};photo.onpointermove=e=>{if(!start)return;const n=point(e);rect=[Math.min(n[0],start[0]),Math.min(n[1],start[1]),Math.abs(n[0]-start[0]),Math.abs(n[1]-start[1])];boxRect()};photo.onpointerup=e=>{if(start){photo.onpointermove(e);start=null;apply.disabled=!rect}};photo.onpointercancel=()=>{start=null;apply.disabled=true};box.append(photo,p(a.source+' · 本项目共享'));boxRect();if(canComment()&&!historyOnly)box.append(row(button('框选图片批注',()=>{enabled=true;apply.disabled=true;rect=null;boxRect();photo.style.cursor='crosshair';tell('在原图上拖出需要讨论的区域。')}),apply));}
function myIdentity(){const box=modal('我的身份 · '+state.me.name);const ownerOnDesktop=roomPrefix&&state.me.owner;box.append(...[p(ownerOnDesktop?'从发布电脑的桌面重新打开负责人入口。':'换电脑时使用个人迁移码，保持原署名与席位。'),!ownerOnDesktop&&button('查看个人迁移码',()=>showCode('个人迁移码',session.token)),button('退出此设备',async()=>{if(await flush())logout(ownerOnDesktop?'已退出。请从桌面重新打开负责人入口。':'已退出。重开可用个人迁移码加入。')})].filter(Boolean));}
function showCode(label,code){const box=modal(label),input=field(label,code);input.readOnly=true;box.append(p('只转交给此署名的成员。'),input,button('复制',async()=>{await navigator.clipboard.writeText(code);tell('已复制')}));input.focus();input.select()}
function manage(){const box=modal('项目成员');box.append(p(levels[state.workbench.tier]+'；内容与项目身份在升级后保持。'));for(const person of state.people){const info=row(text('strong',person.name),text('span',person.owner?'负责人':person.active?'成员':'已移除','wb-chip'));if(state.me.owner&&!person.owner&&person.active)info.append(button('移除成员',()=>{const ok=modal('移除 '+person.name+'？');ok.append(p('此人所有电脑的访问权会撤销，既有署名保留。'),button('确认移除',async()=>{await act('removeMember',{target:person.id});manage()}))}));box.append(info)}if(!state.me.owner)return;
 if(state.workbench.tier!=='team'){box.append(row(state.workbench.tier==='basic'&&button('启用专业版批注',async()=>{if(!await flush())return;await act('wbTier',{text:'pro'});manage()}),button('升级为团队项目',async()=>{if(!await flush())return;await act('upgrade');manage()},'wb-primary')));return}
 box.append(p(`已用成员席位 ${state.used} / ${state.memberSeats}（不含负责人）`));for(const invitation of state.invitations||[])box.append(row(text('strong',invitation.label+' · 待加入'),button('查看邀请码',()=>showCode(invitation.label+' 的邀请码',invitation.code)),state.memberUrl&&button('复制成员链接',async()=>{const link=new URL(state.memberUrl);link.hash=new URLSearchParams({code:invitation.code,route:'overview'});await navigator.clipboard.writeText(link.href);tell('已复制成员链接')}),button('撤销邀请',async()=>{await act('cancelInvite',{target:invitation.id});manage()})));const invite=field('受邀成员署名');invite.maxLength=32;const make=button('生成成员邀请',async()=>{const v=invite.value.trim();if(!v)return tell('请填写对方的署名');await act('invite',{text:v});manage()},'wb-primary');make.disabled=state.used>=state.memberSeats;box.append(labeled('受邀成员署名',invite),make)}
function makePreview(draft){
 const all=text('div','','wb-preview');
 if(draft.scheduleGuidance)all.append(p(draft.scheduleGuidance,'wb-hint'));
 const image=id=>asset(id,draft);
 for(const pp of draft.workbench.pages){
  const item=text('article');item.append(text('h2',pp.title));const d=pp.data;
  if(pp.kind==='doc'){
   let ordinal=0;
   for(const l of d.paragraphs){
    const native=renderNativeDocumentBlock(l,image,p=>renderTextPreview(text('div'),p));if(native){item.append(native);continue}
    const k=l.type||l.style||'p',tag=['h1','h2','h3'].includes(k)?k:k==='quote'?'blockquote':'p';
    const x=renderTextPreview(text(tag,'','wb-preview-text'),l);x.dataset.type=k;if(l.pageBreakBefore)x.classList.add('we-pagebreak');
    if(k==='ol')x.prepend((++ordinal)+'. ');else ordinal=0;
    if(k==='li'||k==='ul')x.prepend('• ');if(k==='check')x.prepend(l.checked?'☑ ':'☐ ');
    item.append(x);
   }
   for(const id of d.assetIds||[]){const a=image(id);if(!a)continue;const f=text('figure');f.append(addImg(id,a.name),text('figcaption',a.name));item.append(f)}
  }else if(pp.kind==='table'){
   if(!d.columns.length){item.append(p('本稿没有可交付字段'));all.append(item);continue}
   const table=text('table','','wb-table'),head=text('thead'),hr=text('tr'),body=text('tbody');
   for(const c of d.columns)hr.append(text('th',c.label));if(isPropTable(pp)&&d.rows.some(r=>r.assetIds?.length))hr.append(text('th','配图'));head.append(hr);table.append(head,body);
   for(const rec of d.rows){const tr=text('tr');for(const c of d.columns){const td=text('td');if(c.key==='thumb'&&image(rec.cells[c.key]))td.append(addImg(rec.cells[c.key],'造型图'));else td.textContent=rec.cells[c.key]||'—';tr.append(td)}if(isPropTable(pp)&&d.rows.some(r=>r.assetIds?.length)){const td=text('td');td.append(propPhotoStrip(pp,rec,null,draft));tr.append(td)}body.append(tr)}
   const wrap=text('div','','wb-table-wrap');wrap.append(table);item.append(wrap);
  }else if(pp.kind==='shots'){
   const lines=text('ol');
   for(const [b,detail] of shots(draft)){const li=text('li');li.append(text('strong',b.text),p(detail.requirements||detail.fields.status||'待拍'));const img=image(detail.assetId);if(img){const f=text('figure');f.append(addImg(img.id,img.name),text('figcaption','现场参考：'+img.name));li.append(f)}lines.append(li)}
   item.append(lines);
  }else if(pp.kind==='canvas'){
   const w=d.width||1000,h=d.height||670,board=text('div','','wb-mini-board');board.style.aspectRatio=w+'/'+h;
   for(const o of d.objects){
    const x=text('div');Object.assign(x.style,{left:o.x/w*100+'%',top:o.y/h*100+'%',width:o.w/w*100+'%',height:o.h/h*100+'%',transform:`rotate(${o.rotate||0}deg)`,opacity:o.opacity??1});
    if(o.kind==='image'){
     const c=o.crop||{x:0,y:0,w:1,h:1},frame=text('div','','wb-picture-frame'),view=addImg(o.assetId,image(o.assetId)?.name);
     Object.assign(view.style,{position:'absolute',left:-c.x/c.w*100+'%',top:-c.y/c.h*100+'%',width:100/c.w+'%',height:100/c.h+'%',maxWidth:'none',maxHeight:'none',objectFit:'fill'});
     const fit=()=>{if(!view.naturalWidth||!o.w||!o.h)return;const iw=view.naturalWidth*c.w,ih=view.naturalHeight*c.h,s=Math.min(o.w/iw,o.h/ih),fw=iw*s/o.w,fh=ih*s/o.h;Object.assign(frame.style,{left:(1-fw)*50+'%',top:(1-fh)*50+'%',width:fw*100+'%',height:fh*100+'%'})};
     view.addEventListener('load',fit,{once:true});fit();frame.append(view);x.append(frame);
    }else if(o.kind==='text'){
     const copy=text('div','','wb-canvas-copy');renderTextPreview(copy,o,w);x.append(copy);
    }else if(o.kind==='line'||o.kind==='arrow'){
     const edge=text('div','','wb-preview-line'+(o.kind==='arrow'?' arrow':''));edge.style.color=o.fill||'#526857';x.append(edge);
    }else{Object.assign(x.style,{background:o.fill||'#cadbcd',borderRadius:o.shape==='ellipse'?'50%':''})}
    board.append(x);
   }
   item.append(board);
  }
  all.append(item);
 }
 if(draft.includeNotes){
  const item=text('article');item.append(text('h2','批注与讨论'));
  if(!draft.threads.length)item.append(p('本修订没有团队讨论或批注。'));
  for(const t of draft.threads){const card=text('section','','wb-thread'),meta=anchorMeta(t.anchor,draft);card.append(text('h3',meta.label+' · '+(t.resolved?'已解决':'待处理')));for(const n of t.notes)card.append(p(n.name+'：'+n.text));if(t.anchor.rect&&image(t.anchor.target)){const figure=text('div','','wb-review-figure'),img=addImg(t.anchor.target,'批注引用图');img.style.maxHeight='160px';figure.append(img);const tag=text('i'),a=t.anchor.rect;Object.assign(tag.style,{left:a[0]*100+'%',top:a[1]*100+'%',width:a[2]*100+'%',height:a[3]*100+'%'});figure.append(tag);card.append(figure)}item.append(card)}
  all.append(item);
 }
 return all;
}
const deliveryPurposes={
 clean:{preview:'干净交付预览',name:'通用完整稿',who:'保留场地许可与其他策划字段'},
 client:{preview:'客户稿预览',name:'客户提案',who:'给客户确认拍摄内容'},
 assistant:{preview:'现场助理通告预览',name:'现场助理通告',who:'给现场助理与摄制组'},
 review:{preview:'含批注审阅预览',name:'内部审阅稿',who:'给项目团队核对'}
};
const deliveryChanged='团队协作稿自预览后已有变化。请重新预览后再导出。';
const deliveryReviewHint='正文、附页、自建表和备注保留原文。发送前请核对手工写入的许可或旧通告。';
let previewRequest=0;
function deliverySource(draft,audience,includeNotes=false){
 const summary=text('div','','wb-delivery-source'),purpose=deliveryPurposes[audience];
 const shortProject=draft.project.slice(0,8);
 const revision=Number.isSafeInteger(draft.revision)?` · 修订 ${draft.revision}`:'';
 summary.append(text('strong',draft.team?'来自团队协作稿':'来自此工作台保存稿'),
  p(`${draft.title} · 项目 #${shortProject}${revision}`),
  ...(purpose?[p(`${purpose.name} · ${purpose.who}`,''),p(includeNotes?'包含团队讨论与批注':'不包含内部批注')]:[]));
 return summary;
}
function deliveryAlert(message,audience,includeNotes=false,retry){
 const banner=text('div','','wb-delivery-alert');banner.setAttribute('role','alert');
 banner.append(p(message,'wb-warning'),button('重新预览',retry||(()=>openPreview(audience,includeNotes))));
 banner.hidden=true;return banner;
}
function clearPrint(){activePrint?.remove();activePrint=null;document.body.classList.remove('wb-printing')}
function previewRequestGuard(){
 const owner=session, origin=$('panelBody').firstChild, request=++previewRequest;
 return ()=>session===owner&&request===previewRequest&&$('panel').open&&$('panelBody').firstChild===origin;
}
function confirmScope(base,includeNotes,choices){
 return api('workbench/delivery',{project:base.project,document:base.document,revision:base.revision,
  audience:'assistant',includeNotes,tableChoices:choices});
}
async function openPreview(audience,includeNotes=audience==='review',{previous=null,choices=[],edit=false,back=null}={}){
 const stillOpening=previewRequestGuard();
 if(!await flush()||!stillOpening())return;
 const base=await api('workbench/delivery?'+new URLSearchParams({audience,includeNotes}));
 if(!stillOpening())return;
 if(previous&&(base.project!==previous.project||base.document!==previous.document||base.revision!==previous.revision)){
  previous.alert.hidden=false;previous.alert.querySelector('button').focus();return;
 }
 if(edit){editAssistantScope(base,choices,back);return}
 if(!choices.length){showDeliveryPreview(base);return}
 try{
  const confirmed=await confirmScope(base,includeNotes,choices);
  if(stillOpening())showDeliveryPreview(confirmed);
 }catch(error){
  if(!stillOpening())return;
  if(error.status===422){editAssistantScope(base,choices,back,error.message);return}
  if(error.status===409&&previous){previous.alert.hidden=false;previous.alert.querySelector('button').focus();return}
  throw error;
 }
}
function showDeliveryPreview(result){
 const owner=session,audience=result.audience;
 const draft={...result,workbench:{pages:result.pages,shotDetails:result.shotDetails}};
 const source=deliverySource(draft,audience,draft.includeNotes);
 const retry=()=>openPreview(audience,draft.includeNotes,{choices:draft.tableChoices||[],back:result});
 const alert=deliveryAlert(draft.team?deliveryChanged:'工作台保存稿自预览后已有变化。请重新预览后再导出。',audience,draft.includeNotes,retry);
 const box=modal(deliveryPurposes[audience].preview);$('panel').classList.add('wb-wide');
 const print=button('打印 / 保存 PDF',async()=>{
  if(activePrint||!source.isConnected||!$('panel').open)return;
  const stillOpen=()=>session===owner&&source.isConnected&&$('panel').open;
  const matchesPreview=()=>state.project===draft.project&&state.document===draft.document&&state.revision===draft.revision;
  print.disabled=true;
  try{
   await refresh();
   if(!stillOpen())return;
   if(!matchesPreview()){alert.hidden=false;return}
   activePrint=makePreview(draft);activePrint.classList.add('wb-print-area');activePrint.prepend(deliverySource(draft,audience,draft.includeNotes));
   document.body.append(activePrint);
   const files=await Promise.allSettled(assets(draft).map(a=>photoUrl(a.id)));
   if(!activePrint||!stillOpen()){clearPrint();return}
   if(files.some(f=>f.status==='rejected'||!f.value)){clearPrint();return tell('有参考图暂不可用，重连后再打印。')}
   await Promise.allSettled([...activePrint.querySelectorAll('img')].map(i=>i.decode()));
   await refresh();
   if(!stillOpen()){clearPrint();return}
   if(!matchesPreview()){clearPrint();alert.hidden=false;return}
   document.body.classList.add('wb-printing');window.print();
  }catch(error){clearPrint();throw error}
  finally{print.disabled=false}
 });
 const word=state.me.owner?button('下载 Word（DOCX）',()=>getDocx(draft,audience,source,alert,word),'wb-primary'):null;
 const options=[];
 if(audience==='client')options.push(p('保留地点、地址与拍摄通告中的原定时段。此稿省略场地许可字段。'),
  p('场地联系人、预算与自写附页沿用原稿，客户稿的披露范围待定。发送前请核对。'));
 if(audience==='client')options.push(p(deliveryReviewHint,'wb-hint'));
 const actions=[button('返回交付选项',deliveryMenu),print,word];
 if(audience==='assistant'){
  if(state.me.owner&&draft.manualTables.length)actions.splice(1,0,button('设置本次通告用表',()=>openPreview(audience,draft.includeNotes,{edit:true,choices:draft.tableChoices,back:result})));
  const toggle=field('包含内部批注');toggle.type='checkbox';toggle.checked=draft.includeNotes;
  toggle.onchange=()=>{
   const requested=toggle.checked;toggle.checked=draft.includeNotes;
   const controls=[toggle,...actions].filter(control=>control&&!control.disabled);
   for(const control of controls)control.disabled=true;
   void openPreview(audience,requested,{previous:{...draft,alert},choices:draft.tableChoices||[],back:result})
    .catch(fail).finally(()=>{for(const control of controls)control.disabled=false});
  };
  const label=text('label','','wb-scope-check');label.append(toggle,text('span','包含内部批注'));options.push(label);
 }
 box.append(source,alert,...options,row(...actions),
  p('打印保留页面版式。Word 包含可编辑的文字、表格、镜头清单和素材图注。'),makePreview(draft));
}
window.addEventListener('afterprint',clearPrint);
async function getDocx(draft,audience,source,alert,control){
 const owner=session;
 control.disabled=true;
 try{
  if(!await flush()||session!==owner||!source.isConnected||!$('panel').open)return;
  if(!Number.isSafeInteger(draft.revision))throw new Error('暂时无法核对项目修订，请重新预览。');
  const bytes=draft.previewId
   ?await api('workbench/docx',{previewId:draft.previewId},true)
   :await api('workbench/docx?'+new URLSearchParams({project:draft.project,document:draft.document,revision:draft.revision,audience,includeNotes:draft.includeNotes===true}),undefined,true);
  if(session!==owner||!source.isConnected||!$('panel').open)return;
  const href=URL.createObjectURL(bytes),link=text('a');link.href=href;
  link.download=`${draft.title} · ${deliveryPurposes[audience].name}.docx`;
  document.body.append(link);try{link.click()}finally{link.remove();setTimeout(()=>URL.revokeObjectURL(href),1500)}
 }catch(error){
  if(error.status===409&&source.isConnected&&$('panel').open){alert.querySelector('p').textContent=error.message;alert.hidden=false;alert.querySelector('button').focus();return}
  throw error;
 }finally{control.disabled=false}
}
function editAssistantScope(base,choices,back,message=''){
 const box=modal('设置本次通告用表');
 box.append(p(`${base.title} · 修订 ${base.revision} · 仅作用于本次现场通告`));
 const feedback=p(message,'wb-warning');feedback.hidden=!message;feedback.setAttribute('role','alert');box.append(feedback);
 const form=text('form','','wb-scope-form'),fields=text('fieldset','','wb-scope-fields');
 const readChoices=base.manualTables.map(table=>{
  const saved=choices.find(item=>item.pageId===table.pageId&&item.blockId===table.blockId);
  const group=text('fieldset','','wb-scope-table'),mode=select(table.label,[
   ['original','保留手写参考'],['timeline','使用当天时间表'],['omit','移出本次通告']
  ],saved?.mode||'original');
  const extra=text('div','','wb-scope-fields'),sources=base.timelineChoices;
  const source=select('来源时间表',sources.map(s=>[s.pageId,s.title]),saved?.timelinePageId||sources[0]?.pageId);
  const range=select('引用范围',[['all','整张时间表'],['selected','指定通告']],saved?.rowIds?'selected':'all');
  let selected=new Set(saved?.rowIds||[]);
  function drawSource(){
   extra.replaceChildren();if(mode.value!=='timeline')return;
   const current=sources.find(item=>item.pageId===source.value);
   if(sources.length>1||!current)extra.append(labeled('来源时间表',source));
   if(!current?.rows.length){extra.append(p('请另选有活动通告的时间表，或更改本次用法。','wb-warning'));return}
   extra.append(labeled('引用范围',range));
   if(range.value==='all')return;
   const options=text('div','','wb-scope-rows');
   for(const item of current.rows){
    const caption=[item.date,[item.start,item.end].filter(Boolean).join('–'),item.name||'未命名通告',item.place].filter(Boolean).join(' · ');
    const check=field(caption);check.type='checkbox';check.checked=selected.has(item.id);
    check.onchange=()=>{if(check.checked)selected.add(item.id);else selected.delete(item.id)};
    const label=text('label','','wb-scope-check');label.append(check,text('span',caption));options.append(label);
   }
   extra.append(options);
  }
  mode.onchange=range.onchange=drawSource;
  source.onchange=()=>{selected.clear();drawSource()};
  const live=sources.find(item=>item.pageId===source.value);
  if(saved?.rowIds&&live){selected=new Set(saved.rowIds.filter(id=>live.rows.some(item=>item.id===id)))}
  group.append(text('legend',table.label),mode,extra);fields.append(group);drawSource();
  return ()=>{
   const choice={pageId:table.pageId,blockId:table.blockId,mode:mode.value};
   if(choice.mode!=='timeline')return choice;
   if(!sources.find(page=>page.pageId===source.value)?.rows.length)throw new Error(`请为「${table.label}」选择有通告的时间表。`);
   if(range.value==='selected'&&!selected.size)throw new Error(`请为「${table.label}」勾选至少一条通告。`);
   return {...choice,timelinePageId:source.value,rowIds:range.value==='selected'?[...selected]:null};
  };
 });
 const apply=text('button','应用并预览','wb-primary');apply.type='submit';
 form.append(fields,row(apply,button('取消',()=>back?showDeliveryPreview(back):deliveryMenu())));box.append(form);
 form.onsubmit=async event=>{
  event.preventDefault();if(apply.disabled)return;
  const stillOpen=previewRequestGuard();let picked;
  try{
   picked=readChoices.map(read=>read()).filter(item=>item.mode!=='original');
   fields.disabled=apply.disabled=true;
   const result=await confirmScope(base,base.includeNotes,picked);
   if(stillOpen())showDeliveryPreview(result);
  }catch(error){
   if(!stillOpen())return;
   if(error.status===409){
    try{
     const latest=await api('workbench/delivery?'+new URLSearchParams({audience:'assistant',includeNotes:base.includeNotes}));
     if(stillOpen())editAssistantScope(latest,picked,back,'团队稿在设置期间已更新，请核对本次用表后再应用。');
    }catch(refreshError){if(stillOpen())fail(refreshError)}
   }else{feedback.textContent=error.message;feedback.hidden=false;feedback.scrollIntoView({block:'nearest'})}
  }finally{fields.disabled=apply.disabled=false}
 };
}
function deliveryMenu(){
 const draft=state,box=modal('交付与审阅'),direct=draft.me.owner&&!editor?.dirty;
 const source=deliverySource(draft,direct?'clean':null),alert=deliveryAlert(deliveryChanged,'clean');
 box.append(source,alert,row(button('干净交付预览',()=>openPreview('clean')),button('客户稿预览',()=>openPreview('client'),'wb-primary'),button('现场助理通告预览',()=>openPreview('assistant')),button('含批注审阅预览',()=>openPreview('review'))),
  p('通用完整稿保留场地许可，不含内部批注。发给客户前可打开客户稿预览核对。'));
 if(!draft.me.owner)return;
 const word=button('下载通用完整稿 Word（DOCX）',()=>direct?getDocx(draft,'clean',source,alert,word):openPreview('clean'));
 box.append(row(word,button('生成单机恢复副本',async()=>{if(!await flush())return;const x=await api('export',{});tell('已保存到托管电脑的 exports / '+x.folder)})));
}
$('people').onclick=manage;$('deliver').onclick=deliveryMenu;$('save').onclick=()=>void flush().catch(fail);$('home').onclick=e=>{if(!session)return;e.preventDefault();void navigate('list').catch(fail)};
window.addEventListener('hashchange',()=>{if(session&&state)void navigate(location.hash).catch(error=>{history.replaceState({fieldVisit},'','#'+route);fail(error)})});
window.addEventListener('beforeunload',e=>{if(editor?.dirty){e.preventDefault();e.returnValue=''}});
let polling=false;async function tick(){if(!session||!state||polling)return;polling=true;try{await retry();await refresh();reconcileEditor();const active=pageForRoute()?.id;void api('presence',{device,target:active||null}).catch(()=>{})}catch(e){if(e.status&&e.status!==403)fail(e)}finally{polling=false}}
setInterval(tick,3700);window.addEventListener('online',tick);
async function join(code,to){if(!code)return;const identity=await api('join',{code});session=identity;localStorage.setItem(sessionKey,JSON.stringify(identity));await refresh();await navigate(to||'list',true);void retry();}
$('join').onsubmit=e=>{e.preventDefault();$('joinError').textContent='';void join($('joinCode').value.trim(),queuedRoute||canonical(location.hash)).catch(err=>$('joinError').textContent=err.message)};
async function startup(){const raw=location.hash.slice(1), q=new URLSearchParams(raw);let joinCode=q.get('code'), dest=q.get('route')||canonical(raw);if(joinCode){queuedRoute=dest=q.get('route')||'list';history.replaceState(null,'','#'+dest);try{await join(joinCode,dest);return}catch(e){$('joinError').textContent=e.message;return}}queuedRoute=dest;if(session){try{await refresh();await navigate(dest,true);void retry()}catch(e){$('joinError').textContent=e.message}}}
void startup().catch(fail);
