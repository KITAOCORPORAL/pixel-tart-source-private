const assert=require('node:assert/strict'),fs=require('node:fs'),path=require('node:path'),vm=require('node:vm'),{randomUUID}=require('node:crypto');
class Element{
 constructor(tag){this.tagName=tag.toUpperCase();this.children=[];this.dataset={};this.attributes={};this.className='';this.value='';this.ownText=''}
 append(...nodes){this.children.push(...nodes)}
 setAttribute(key,value){this.attributes[key]=value}
 set textContent(value){this.ownText=String(value);this.children=[]}
 get textContent(){return this.ownText+this.children.map(node=>node.textContent??String(node)).join('')}
}
const globals={Node:Element,document:{createElement:tag=>new Element(tag),createTextNode:value=>new Element('#text')},console};
globals.document.createTextNode=value=>{const node=new Element('#text');node.textContent=value;return node};
vm.createContext(globals);
vm.runInContext(fs.readFileSync(path.join(__dirname,'wwwroot/workbench-field-details.js'),'utf8').replace(/^export /gm,'')+'\nObject.assign(globalThis,{fieldLinkedShotIds,fieldShotLabel,fieldRelatedRecords,renderFieldShot,renderFieldProp});',globals);
const state={blocks:[],order:[],threads:[],workbench:{pages:[],shotDetails:[]}};
const shotId=randomUUID(),otherShotId=randomUUID(),propId=randomUUID(),propsPageId=randomUUID(),imageId=randomUUID(),referencePageId=randomUUID();
state.blocks=[{id:shotId,kind:'shot',text:'动态镜头名称'},{id:otherShotId,kind:'shot',text:'另一镜'},{id:imageId,kind:'image',text:'真实图片标题'}];
state.order=[otherShotId,shotId];state.workbench.shotDetails=[{id:shotId,requirements:'实际保存的要求',fields:{}}];
const record={id:propId,cells:{name:'动态服化道',notes:'原备注',shots:shotId.toUpperCase(),preparation:'待核对'},assetIds:[imageId]};
const props={id:propsPageId,kind:'table',section:'props',data:{columns:[{key:'name',label:'名称'},{key:'preparation',label:'准备状态'}],rows:[record,{id:randomUUID(),cells:{name:'归档服装',shots:shotId,archive:'已归档'}},{id:randomUUID(),cells:{name:'部分ID不关联',shots:shotId.slice(1)}}]}};
state.workbench.pages=[props,{id:referencePageId,kind:'canvas',section:'reference',data:{objects:[{kind:'image',assetId:imageId},{kind:'image',assetId:imageId}]}}];
state.workbench.projectStylingReferences={assetIds:[imageId,imageId],unavailableCount:1};
function inspect(node,predicate){return [node,...node.children.flatMap(child=>child instanceof Element?inspect(child,predicate):[])].filter(predicate)}
async function exercise(){
 assert.deepEqual(Array.from(globals.fieldLinkedShotIds(`${shotId.toUpperCase()}, ${shotId}，${otherShotId}`)),[shotId,otherShotId]);
 assert.equal(globals.fieldShotLabel(state,shotId),'02 · 动态镜头名称');
 assert.equal(globals.fieldRelatedRecords(state,['props'],shotId).length,1);
 state.order=[shotId,otherShotId];assert.equal(globals.fieldShotLabel(state,shotId),'01 · 动态镜头名称');
 const exactThread={id:randomUUID(),anchor:{objectId:shotId,target:imageId},notes:[{name:'实际作者',text:'已有区域反馈'}]},unrelatedThread={id:randomUUID(),anchor:{target:imageId},notes:[{name:'另一条',text:'无镜头归属不能猜测'}]};state.threads=[exactThread,unrelatedThread];
 let opened=null;
 const common={state,image:(id,label)=>{const image=new Element('img');image.dataset.asset=id;image.attributes.alt=label;return image},photo:()=>{},openShot:id=>opened=id,openProp:(page,id)=>opened=[page,id],openPage:()=>{},canComment:true};
 const shotHost=new Element('main');globals.renderFieldShot(shotHost,{...common,shotId,sourceCall:{cells:{owner:'实际通告负责人'}}});
 assert.match(shotHost.textContent,/实际保存的要求/);assert.match(shotHost.textContent,/实际通告负责人/);assert.match(shotHost.textContent,/已有区域反馈/);assert.doesNotMatch(shotHost.textContent,/无镜头归属不能猜测|归档服装|部分ID不关联/);
 const clothesButton=inspect(shotHost,node=>node.tagName==='BUTTON'&&node.textContent==='动态服化道')[0];await clothesButton.onclick();assert.deepEqual(opened,[propsPageId,propId]);assert.equal(clothesButton.dataset.fieldFocus,`prop:${propsPageId}:${propId}`);
 const notes=new Element('textarea');notes.value='尚未提交的备注';const strip=new Element('div');strip.dataset.liveStrip='true';const propHost=new Element('main');globals.renderFieldProp(propHost,{...common,page:props,record,notesControl:notes,photoControls:strip});
 assert.ok(inspect(propHost,node=>node===notes).length);assert.ok(inspect(propHost,node=>node===strip).length);assert.equal(notes.value,'尚未提交的备注');assert.match(propHost.textContent,/项目造型参考，不属于此服化道条目/);assert.match(propHost.textContent,/1 张项目造型参考未共享或已不可用/);assert.equal(inspect(propHost,node=>node.tagName==='FIGURE').length,1);
 const shotButton=inspect(propHost,node=>node.tagName==='BUTTON'&&node.textContent==='01 · 动态镜头名称')[0];await shotButton.onclick();assert.equal(opened,shotId);
 state.workbench.projectStylingReferences={assetIds:[],unavailableCount:0};const verifiedEmpty=new Element('main');globals.renderFieldProp(verifiedEmpty,{...common,page:props,record});assert.match(verifiedEmpty.textContent,/项目尚未登记造型参考/);assert.equal(inspect(verifiedEmpty,node=>node.tagName==='FIGURE').length,0);
 state.workbench.projectStylingReferences=null;const unknown=new Element('main');globals.renderFieldProp(unknown,{...common,page:props,record});assert.match(unknown.textContent,/未提供可核实的项目造型分类/);assert.equal(inspect(unknown,node=>node.tagName==='FIGURE').length,0);
 state.blocks.find(block=>block.id===shotId).removed=true;assert.equal(globals.fieldShotLabel(state,shotId),null);
 console.log('PASS field details: dynamic identities, exact and archived relations, reordered labels, scoped discussion, owned controls and reference scope (simulated DOM)');
}
exercise().catch(error=>{console.error(error);process.exitCode=1});
