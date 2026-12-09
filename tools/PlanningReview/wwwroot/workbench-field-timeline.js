import {fieldLinkedShotIds,fieldShotLabel} from './workbench-field-details.js';

export function timelineRows(data,state,query){
 const term=query.trim().toLocaleLowerCase(),number=/^\d+$/.test(term)?Number(term):null,labels=new Map();
 return data.rows.filter(record=>record.cells.archive!=='已归档').flatMap(record=>{
  const cells=record.cells,links=fieldLinkedShotIds(cells.shots).map(id=>{
   if(!labels.has(id))labels.set(id,fieldShotLabel(state,id));
   return {id,label:labels.get(id)};
  });
  const names=[cells.name,...links.map(link=>link.label),cells.place,cells.owner,cells.start,cells.end,cells.date];
  const match=number===null?names.some(name=>name?.toLocaleLowerCase().includes(term)):
   links.some(link=>link.label&&parseInt(link.label,10)===number)||[cells.name,...links.map(link=>link.label?.split(' · ').slice(1).join(' · '))].some(name=>name?.includes(term));
  return !term||match?[{record,links}]:[];
 });
}

export function renderFieldTimeline(host,{getData,getState,visit,openShot,editTable,text,button,field}){
 const toolbar=text('div','','wb-call-toolbar'),search=field('搜索当天通告',visit.query||'');
 search.type='search';search.placeholder='搜镜号、镜名或通告名';search.dataset.fieldFocus='call-search';
 const label=text('label','查找通告');label.append(search);
 const list=text('div','','wb-call-list'),count=text('span','','wb-call-count');count.setAttribute('role','status');
 toolbar.append(label,button('编辑时间表',editTable,'wb-quiet'));host.append(toolbar,count,list);
 function draw(){
  const previous=document.activeElement?.dataset.fieldFocus;
  list.replaceChildren();const results=timelineRows(getData(),getState(),search.value);
  count.textContent=`${results.length} 条通告`;
  for(const {record,links} of results){
   const cells=record.cells,card=text('article','','wb-call');card.dataset.callId=record.id;
   if(visit.callId===record.id)card.setAttribute('aria-current','true');
   const when=text('div','','wb-call-when');when.append(text('strong',cells.start||'时间待定'),text('span',cells.end?'至 '+cells.end:''));
   const subject=text('div','','wb-call-subject');subject.append(text('h2',cells.name||'未命名通告'));
   const particulars=[cells.date,cells.place,cells.owner].filter(Boolean).join(' · ');
   if(particulars)subject.append(text('p',particulars));
   const targets=text('div','','wb-call-targets');
   if(!links.length)targets.append(text('span','未关联镜头','wb-field-empty'));
   for(const {id,label:shot} of links){
    if(!shot){targets.append(text('span','关联镜头已归档或暂不可用','wb-field-empty'));continue}
    const link=button(shot,()=>{visit.callId=record.id;return openShot(id,record.id)},'wb-call-shot');
    link.dataset.shotId=id;link.dataset.fieldFocus=`call:${record.id}:${id}`;targets.append(link);
   }
   subject.append(targets);card.append(when,subject);list.append(card);
  }
  if(!results.length)list.append(text('p',search.value?'没有匹配的通告。':'当天时间表还没有活动通告。','wb-hint'));
  if(previous)Array.from(list.querySelectorAll('[data-field-focus]')).find(node=>node.dataset.fieldFocus===previous)?.focus({preventScroll:true});
 }
 search.oninput=()=>{visit.query=search.value;draw()};draw();return draw;
}
