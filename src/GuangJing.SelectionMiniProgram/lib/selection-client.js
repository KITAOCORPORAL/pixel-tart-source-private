"use strict";
class SelectionClient {
    constructor(wxApi) { this.wx = wxApi; this.session = null; this.view = null; this.items = []; this.pending = null; }
    open(link) {
        const match = /^(https:\/\/[^/\s?#]+)\/s\/([a-f0-9]{36})#token=([a-fA-F0-9]{64})$/.exec(link.trim());
        if (!match || /[@\\]/.test(match[1])) throw new Error("请粘贴摄影师签发的完整 HTTPS 选片链接。");
        this.session = { endpoint: match[1], publicId: match[2], token: match[3] };
        this.view = null; this.items = []; this.pending = null;
    }
    route(suffix = "") { if (!this.session) throw new Error("请先打开受保护相册。"); return this.session.endpoint + "/v1/client/selection/" + this.session.publicId + suffix; }
    request(suffix, method = "GET", data) {
        const s = this.session;
        return new Promise((resolve, reject) => this.wx.request({ url: this.route(suffix), method, data,
            header: { Authorization: "Bearer " + s.token, "Content-Type": "application/json" },
            success: r => r.statusCode >= 200 && r.statusCode < 300 ? resolve(r.data) : reject(new Error(r.data?.message || "请求失败，请刷新相册。")),
            fail: () => reject(new Error("连接失败，请稍后刷新重试。")) }));
    }
    async refresh() {
        const view = await this.request(""); const page = await this.request("/assets");
        if (!view?.project?.id || view.project.publicId !== this.session.publicId || !Array.isArray(page?.items)
            || new Set(page.items.map(x => x.selectionAssetId)).size !== page.items.length
            || page.items.some(x => !/^[a-f0-9-]{36}$/i.test(x.selectionAssetId))) throw new Error("相册身份或照片列表无效。");
        this.view = view; this.items = page.items;
        if (view.isLocked) this.applyReceipt(view.confirmation);
        return { view, items: this.items };
    }
    applyReceipt(r) {
        const p = this.view.project; const ids = new Set(this.items.map(x => x.selectionAssetId));
        if (!r || r.projectId !== p.id || r.selectionVersion !== p.selectionVersion || !Number.isSafeInteger(r.revision)
            || r.revision < p.revision || !r.isLocked || !Number.isFinite(Date.parse(r.confirmedAtUtc))
            || !Array.isArray(r.items) || r.items.length !== ids.size || new Set(r.items.map(x => x.imageId)).size !== ids.size
            || r.items.some(x => x.selectionProjectId !== p.id || !ids.has(x.imageId) || typeof x.selected !== "boolean")) throw new Error("确认回执不属于当前相册。");
        const byId = new Map(r.items.map(x => [x.imageId,x]));
        this.items = this.items.map(x => ({ ...x, selected: byId.get(x.selectionAssetId).selected, customerNote: byId.get(x.selectionAssetId).customerNote }));
        this.view.isLocked = true; p.revision = r.revision; this.view.confirmation = r;
    }
    operation(kind, asset, value) {
        const key = JSON.stringify([kind,asset,value,this.view.project.selectionVersion]);
        if (!this.pending || this.pending.key !== key) this.pending = { key, id: Date.now().toString(36) + "-" + Math.random().toString(36).slice(2) + "-" + Math.random().toString(36).slice(2) };
        return this.pending.id;
    }
    async mutate(assetId, kind, value) {
        if (this.view.isLocked || !this.items.some(x => x.selectionAssetId === assetId)) throw new Error("确认已锁定或照片不在当前相册。");
        const item = this.items.find(x => x.selectionAssetId === assetId); const p = this.view.project;
        const body = { expectedSelectionVersion: p.selectionVersion, expectedRevision: p.revision, operationId: this.operation(kind,assetId,value) };
        if (kind === "comments") body.customerNote = value;
        else { body.selected = !!value; body.favorite = !!item.favorite; }
        const receipt = await this.request("/" + kind + "/" + assetId,"PUT",body);
        if (receipt.projectId !== p.id || receipt.selectionAssetId !== assetId || receipt.selectionVersion !== p.selectionVersion
            || !Number.isSafeInteger(receipt.revision) || receipt.revision < p.revision) throw new Error("保存回执身份无效，请刷新。");
        p.revision = receipt.revision; this.pending = null;
        if (kind === "comments") item.customerNote = value; else item.selected = !!value;
    }
    async confirm() {
        const p = this.view.project;
        const r = await this.request("/confirm","POST", { confirmed:true, confirmationNonce:this.operation("confirm",p.id,true), expectedSelectionVersion:p.selectionVersion, expectedRevision:p.revision });
        this.applyReceipt(r); this.pending = null;
    }
    download(assetId, variant = "thumb") {
        if (!["thumb","preview"].includes(variant) || !this.items.some(x => x.selectionAssetId === assetId)) return Promise.reject(new Error("照片不在当前相册。"));
        return new Promise((resolve,reject) => this.wx.downloadFile({ url:this.route("/assets/"+assetId+"/"+variant),
            header:{Authorization:"Bearer "+this.session.token},
            success:r => r.statusCode===200 ? resolve(r.tempFilePath) : reject(new Error("照片暂不可用。")),fail:()=>reject(new Error("照片下载失败，请重试。")) }));
    }
    close() { this.session=null;this.view=null;this.items=[];this.pending=null; }
}
module.exports = { SelectionClient };
