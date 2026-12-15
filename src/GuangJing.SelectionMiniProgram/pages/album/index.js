const { SelectionClient } = require("../../lib/selection-client");
Page({
    data: { link:"", title:"光镜客户选片", items:[], count:0, target:0, locked:false, comments:false, busy:false, status:"粘贴摄影师签发的链接后打开。" },
    onLoad() { this.client=new SelectionClient(wx);this.alive=true; },
    onUnload() {this.alive=false;this.client.close();},
    linkInput(e){this.setData({link:e.detail.value});},
    async run(work){if(this.data.busy)return;this.setData({busy:true});try{await work();}catch(e){if(this.alive)this.setData({status:e.message});}finally{if(this.alive)this.setData({busy:false});}},
    update(){if(!this.alive)return;const c=this.client;this.setData({title:c.view.project.name,items:c.items.map(x=>({...x,thumb:this.thumbs?.[x.selectionAssetId]||""})),count:c.items.filter(x=>x.selected).length,target:c.view.rule.targetCount,locked:c.view.isLocked,comments:c.view.rule.allowComments,status:c.view.isLocked?"客户选择已确认并锁定。":"选择后点击提交；备注需单独保存。"});},
    open(){return this.run(async()=>{this.client.open(this.data.link);this.setData({link:""});await this.load();});},
    refresh(){return this.run(()=>this.load());},
    async load(){await this.client.refresh();this.thumbs={};this.update();for(const item of this.client.items){if(!this.alive)return;try{this.thumbs[item.selectionAssetId]=await this.client.download(item.selectionAssetId);this.update();}catch(e){if(this.alive)this.setData({status:e.message});}}},
    choose(e){return this.run(async()=>{const item=this.client.items.find(x=>x.selectionAssetId===e.currentTarget.dataset.id);try{await this.client.mutate(item.selectionAssetId,"choices",!item.selected);this.update();}catch(e){await this.client.refresh();this.update();throw e;}});},
    noteInput(e){this.notes=this.notes||{};this.notes[e.currentTarget.dataset.id]=e.detail.value;},
    saveNote(e){return this.run(async()=>{const id=e.currentTarget.dataset.id;await this.client.mutate(id,"comments",this.notes?.[id] ?? this.client.items.find(x=>x.selectionAssetId===id).customerNote ?? "");this.update();});},
    preview(e){return this.run(async()=>{const path=await this.client.download(e.currentTarget.dataset.id,"preview");if(this.alive)wx.previewImage({current:path,urls:[path]});});},
    submit(){return this.run(async()=>{const answer=await new Promise(resolve=>wx.showModal({title:"确认客户选择",content:"确认后锁定。摄影师授权后才可再次提交。",success:resolve}));if(!answer.confirm)return;try{await this.client.confirm();this.update();}catch(e){await this.client.refresh();this.update();if(!this.client.view.isLocked)throw e;}});}
});
