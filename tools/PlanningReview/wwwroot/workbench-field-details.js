const element=(tag,value='',className='')=>{
 const node=document.createElement(tag);node.textContent=value;
 if(className)node.className=className;
 return node;
};
const written=value=>typeof value==='string'&&value.trim().length>0;
export const fieldLinkedShotIds=value=>typeof value==='string'?[...new Set(value.split(/[\s,，;；]+/).filter(Boolean).map(id=>id.toLowerCase()))]:[];
const sameId=(first,second)=>!!first&&!!second&&String(first).toLowerCase()===String(second).toLowerCase();
const isLive=record=>record.cells?.archive!=='已归档';
const pages=state=>state.workbench?.pages||[];
const imageRecord=(state,id)=>state.blocks?.find(record=>sameId(record.id,id)&&record.kind==='image'&&!record.removed);
const sectionPage=(state,section)=>pages(state).find(page=>page.section===section);

export function fieldShotLabel(state,shotId){
 const shot=state.blocks?.find(record=>sameId(record.id,shotId)&&record.kind==='shot'&&!record.removed);
 const index=state.order?.findIndex(id=>sameId(id,shotId))??-1;
 return shot&&index>=0?`${String(index+1).padStart(2,'0')} · ${shot.text}`:null;
}

export function fieldRelatedRecords(state,sections,shotId){
 return pages(state).filter(page=>page.kind==='table'&&sections.includes(page.section))
  .flatMap(page=>(page.data?.rows||[]).filter(record=>isLive(record)&&fieldLinkedShotIds(record.cells?.shots).includes(String(shotId).toLowerCase()))
   .map(record=>({page,record})));
}

function control(label,action,context,className='wb-field-link'){
 const node=element('button',label,className);node.type='button';
 node.onclick=()=>void Promise.resolve().then(action).catch(error=>context.onError?.(error));
 return node;
}

function section(title,className=''){
 const node=element('section','',`wb-field-section ${className}`.trim());
 node.append(element('h2',title));return node;
}

function empty(message){return element('p',message,'wb-field-empty')}

function facts(values){
 const list=element('dl','','wb-field-facts');
 for(const [label,value] of values){
  const pair=element('div');pair.append(element('dt',label));
  const content=element('dd');content.append(value instanceof Node?value:document.createTextNode(written(value)?value:'未填写'));
  pair.append(content);list.append(pair);
 }
 return list;
}

function photoFigure(context,id,label,caption,className=''){
 const figure=element('figure','',`wb-field-photo ${className}`.trim());
 const trigger=control('',()=>context.photo(id,trigger),context,'wb-field-photo-button');
 trigger.setAttribute('aria-label',label);trigger.append(context.image(id,caption));
 figure.append(trigger,element('figcaption',caption));return figure;
}

function linkedShots(context,record){
 const links=element('div','','wb-field-shot-links');
 const ids=fieldLinkedShotIds(record.cells?.shots);
 if(!ids.length){links.append(empty('尚未关联镜头'));return links}
 for(const id of ids){
  const label=fieldShotLabel(context.state,id);
  if(label){const link=control(label,()=>context.openShot(id),context);link.dataset.fieldFocus='shot:'+id;links.append(link)}
  else links.append(element('span','关联的镜头已归档或暂不可用','wb-field-empty'));
 }
 return links;
}

function projectReferences(context){
 const references=context.state.workbench?.projectStylingReferences;
 const ids=[...new Set(references?.assetIds||[])];
 const available=ids.map(id=>imageRecord(context.state,id)).filter(Boolean);
 const details=element('details','','wb-field-project-reference');
 details.append(element('summary',`项目级造型参考${available.length?` · ${available.length} 张`:''}`));
 if(!references){details.append(empty('此团队稿未提供可核实的项目造型分类。'));return details}
 details.append(element('p','归属：项目造型参考，不属于此服化道条目。','wb-field-meta'));
 if(!available.length&&!references.unavailableCount&&!ids.length){details.append(empty('项目尚未登记造型参考。'));return details}
 const missing=Number(references.unavailableCount||0)+ids.length-available.length;
 if(missing)details.append(empty(`${missing} 张项目造型参考未共享或已不可用。`));
 const gallery=element('div','','wb-field-reference-gallery');
 for(const asset of available){
  gallery.append(photoFigure(context,asset.id,'查看项目参考原图：'+asset.text,asset.text));
 }
 details.append(gallery);
 return details;
}

function requirements(context,detail){
 const area=section('拍摄要求','wb-field-requirements');
 area.append(written(detail.requirements)?element('p',detail.requirements,'wb-field-copy'):empty('尚未填写拍摄要求。'));
 const fields=detail.fields||{};
 const meta=[['状态',fields.status],['场景',fields.scene],['景别',fields.shotSize],['机位 / 镜头',fields.cameraAndLens],['预计分钟',fields.estimatedMinutes]]
  .filter(([,value])=>written(value));
 if(meta.length)area.append(facts(meta));
 if(written(fields.remarks)){const notes=element('div','','wb-field-remarks');notes.append(element('h3','镜头备注'),element('p',fields.remarks));area.append(notes)}
 if(context.editShot)area.append(control('编辑拍摄要求',context.editShot,context));
 return area;
}

function clothes(context){
 const area=section('关联服化道','wb-field-clothes'),relations=fieldRelatedRecords(context.state,['props','props-copy'],context.shotId);
 if(!relations.length){area.append(empty('此镜尚未关联服化道条目。'));return area}
 const list=element('div','','wb-field-related-list');
 for(const {page,record} of relations){
  const item=element('article','','wb-field-related-record');item.dataset.fieldRecord=record.id;
  const name=control(record.cells.name||'未命名服化道',()=>context.openProp(page.id,record.id),context);name.dataset.fieldFocus=`prop:${page.id}:${record.id}`;item.append(name);
  const metadata=[record.cells.category,record.cells.qty?`${record.cells.qty} 件`:null,record.cells.preparation||record.cells.status].filter(written);
  if(metadata.length)item.append(element('p',metadata.join(' · '),'wb-field-meta'));
  const assets=(record.assetIds||[]).map(id=>imageRecord(context.state,id)).filter(Boolean);
  if(assets.length){
   const preview=control('',()=>context.openProp(page.id,record.id),context,'wb-field-clothes-preview');
   preview.setAttribute('aria-label','打开服化道：'+(record.cells.name||'未命名条目'));
   preview.append(context.image(assets[0].id,record.cells.name||assets[0].text));
   item.append(preview,element('span',`${assets.length} 张条目配图`,'wb-field-meta'));
  }else item.append(empty('该条目暂无配图'));
  list.append(item);
 }
 area.append(list);return area;
}

function logistics(context,detail){
 const area=section('现场分工与布光','wb-field-logistics');
 const call=context.sourceCall;
 area.append(facts([['镜头负责人',detail.fields?.owner],...(call?[['此条通告负责人',call.cells?.owner]]:[])]));
 const crew=fieldRelatedRecords(context.state,['crew'],context.shotId),crewArea=element('div','','wb-field-logistics-group');
 crewArea.append(element('h3','关联人员'));
 if(!crew.length)crewArea.append(empty('此镜尚未关联人员记录。'));
 for(const {record} of crew){
  const name=element('strong',record.cells.name||'未命名人员');
  crewArea.append(name,element('p',[record.cells.role,record.cells.arrival?`到场 ${record.cells.arrival}`:null].filter(written).join(' · ')||'职责和到场时间未填写','wb-field-meta'));
 }
 const lightArea=element('div','','wb-field-logistics-group');lightArea.append(element('h3','关联灯具'));
 const lights=fieldRelatedRecords(context.state,['lights'],context.shotId);
 if(!lights.length)lightArea.append(empty('此镜尚无可读取的关联灯具记录。'));
 for(const {record} of lights){
  lightArea.append(element('strong',record.cells.name||'未命名灯具'),facts([
   ['相对位置',written(record.cells.x)&&written(record.cells.y)?`${record.cells.x} / ${record.cells.y}`:''],
   ['方向',written(record.cells.angle)?record.cells.angle+'°':''],
   ['功率',written(record.cells.power)?record.cells.power+'%':''],
   ['附件',record.cells.modifier]
  ]));
 }
 if(written(detail.fields?.lighting))lightArea.append(element('h3','镜头布光备注'),element('p',detail.fields.lighting,'wb-field-copy'));
 const lighting=sectionPage(context.state,'lighting');
 if(lighting&&context.openPage)lightArea.append(control('查看项目灯位图',()=>context.openPage(lighting),context));
 area.append(crewArea,lightArea);return area;
}

function discussion(context,shot,detail){
 const area=section('已有反馈','wb-field-discussion'),live=canDiscuss(context);
 const threads=(context.state.threads||[]).filter(thread=>sameId(thread.anchor?.target,shot.id)||sameId(thread.anchor?.objectId,shot.id));
 area.dataset.fieldFeedback=shot.id;
 if(!live){area.append(empty('当前项目权限未启用讨论。'));return area}
 if(!threads.length)area.append(empty('这一镜还没有讨论。'));
 for(const thread of threads){
  const card=element('article','','wb-field-feedback');card.dataset.thread=thread.id;
  const head=element('div','','wb-field-feedback-head');
  head.append(element('strong',thread.anchor?.rect?'参考图区域批注':'镜头讨论'),element('span',thread.resolved?'已解决':'待处理','wb-field-state'));
  card.append(head);
  if(thread.anchor?.detached)card.append(element('p','原位置已移除，保留这条历史反馈。','wb-warning'));
  else if(thread.anchor?.rect&&!sameId(thread.anchor.target,detail.assetId))card.append(element('p','这条反馈基于先前的参考图。','wb-warning'));
  for(const note of thread.notes||[]){
   const message=element('div','','wb-field-message'),author=element('div','','wb-field-message-author');
   author.append(element('strong',note.name||'未署名成员'));
   if(note.at){const parsed=new Date(note.at);if(!Number.isNaN(parsed.getTime()))author.append(element('time',parsed.toLocaleString('zh-CN',{month:'numeric',day:'numeric',hour:'2-digit',minute:'2-digit'})))}
   message.append(author,element('p',note.text||'','wb-field-copy'));card.append(message);
  }
  const actions=element('div','','wb-field-feedback-actions');
  if(context.locateFeedback)actions.append(control(thread.anchor?.rect?'查看批注位置':'定位讨论',()=>context.locateFeedback(thread),context));
  if(context.feedback)actions.append(control('回复',()=>context.feedback(thread),context));
  card.append(actions);area.append(card);
 }
 const shotsPage=pages(context.state).find(page=>page.kind==='shots');
 if(context.comment)area.append(control('添加镜头反馈',()=>context.comment({target:shot.id,...(shotsPage?{pageId:shotsPage.id}:{})}),context));
 return area;
}

function canDiscuss(context){return typeof context.canComment==='function'?context.canComment():!!context.canComment}

export function renderFieldShot(host,context){
 const shot=context.state.blocks?.find(record=>sameId(record.id,context.shotId)&&record.kind==='shot'&&!record.removed);
 const detail=context.state.workbench?.shotDetails?.find(record=>sameId(record.id,context.shotId));
 const root=element('div','','wb-field-shot');root.dataset.fieldShot=context.shotId;host.append(root);
 if(!shot||!detail||!fieldShotLabel(context.state,shot.id)){root.append(empty('该镜头已归档或暂不可用。'));return root}
 const visual=element('div','','wb-field-visual'),subject=element('div','','wb-field-subject');
 const reference=section('此镜参考图','wb-field-reference');
 const asset=imageRecord(context.state,detail.assetId);
 if(asset)reference.append(photoFigure(context,asset.id,'查看镜头参考原图：'+asset.text,asset.text,'wb-field-main-photo'));
 else reference.append(empty(detail.assetId?'此镜的参考图已移除或暂不可用。':'此镜尚未关联参考图。'));
 visual.append(reference,discussion(context,shot,detail));
 subject.append(requirements(context,detail),clothes(context),logistics(context,detail));
 root.append(visual,subject);return root;
}

export function renderFieldProp(host,context){
 const {record,page}=context,root=element('article','','wb-field-prop');root.dataset.fieldProp=record.id;root.dataset.fieldPage=page.id;host.append(root);
 const gallery=section('条目配图','wb-field-item-photos');
 gallery.append(element('p','归属：'+(record.cells?.name||'此服化道条目'),'wb-field-meta'));
 if(context.photoControls)gallery.append(context.photoControls);
 else gallery.append(empty('该条目暂无配图。'));
 root.append(gallery);
 const body=element('div','','wb-field-prop-body'),details=section('准备与关联');
 const excluded=new Set(['name','notes','shots','archive']);
 const metadata=(page.data?.columns||[]).filter(column=>!excluded.has(column.key)).map(column=>[column.label,record.cells?.[column.key]]);
 if(metadata.length)details.append(facts(metadata));
 details.append(element('h3','关联镜头'),linkedShots(context,record));
 if(context.editProp)details.append(control('编辑条目资料',context.editProp,context));
 const notes=section('条目备注');
 if(context.notesControl){
  const label=element('label','','wb-field-note-label');label.append(element('span','服化道备注'),context.notesControl);notes.append(label);
 }else notes.append(written(record.cells?.notes)?element('p',record.cells.notes,'wb-field-copy'):empty('尚未填写条目备注。'));
 body.append(details,notes);root.append(body,projectReferences(context));return root;
}
