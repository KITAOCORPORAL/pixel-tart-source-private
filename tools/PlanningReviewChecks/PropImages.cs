#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true
#:project ../PlanningReview/PlanningReview.csproj
using System.Text.Json;
using PlanningReview;

// dotnet run --file tools/PlanningReviewChecks/PropImages.cs (SDK 10.0.302).
// Exercise the real persistent room, media import and recovery package in an isolated synthetic root.
var tmp=Directory.CreateTempSubdirectory("planning-prop-images-");
try
{
    var project=Guid.NewGuid();var room=await Room.Load(tmp.FullName,project,workbench:true);
    var row=Guid.NewGuid();var other=Guid.NewGuid();var prop=Guid.NewGuid();var gear=Guid.NewGuid();
    void Check(bool v,string label){if(!v)throw new Exception(label);}
    Notebook Disk()=>JsonSerializer.Deserialize<Notebook>(File.ReadAllBytes(Path.Combine(tmp.FullName,"notebook.json")),Rules.Json)!;
    WorkPage Page(Guid id)=>Disk().Workbench!.Pages.Single(p=>p.Id==id);
    JsonElement Data(Guid id,string name,Guid[]? refs){var r=new Dictionary<string,object>{{"id",id},{"cells",new{name,notes="原备注"}}};if(refs!=null)r["assetIds"]=refs;return Workbench.Enc(new{columns=new[]{new{key="name",label="名称"},new{key="notes",label="备注"}},rows=new[]{r}});}
    async Task<JsonElement> Send(Edit e){e.Project=project;return Workbench.Enc(await room.Apply(room.OwnerKey,e));}
    Edit Set(Guid id,JsonElement d)=>new(){Id=Guid.NewGuid(),Action="wbPageSet",Target=id,Base=Page(id).Version,Data=d};
    async Task Reject(Edit e){var before=Disk().Revision;try{await Send(e);}catch(Problem){Check(Disk().Revision==before,"rejection changed notebook");return;}throw new Exception("invalid request accepted");}
    Guid[] Refs(WorkPage p)=>p.Data.GetProperty("rows")[0].GetProperty("assetIds").EnumerateArray().Select(x=>x.GetGuid()).ToArray();
    await Send(new(){Id=prop,Action="wbPageAdd",Kind="table",Section="props",Text="服化道与道具",Data=Data(row,"原名称",null)});
    await Send(new(){Id=gear,Action="wbPageAdd",Kind="table",Section="gear",Text="设备",Data=Data(other,"设备",null)});
    var one=Guid.NewGuid();var two=Guid.NewGuid();
    const string png="iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+a4lwAAAAASUVORK5CYII=";
    var upload=new Edit{Id=one,Action="image",Text="第一张",Image=png};await Send(upload);var afterUpload=Disk().Revision;
    Check((await Send(upload)).GetProperty("replay").GetBoolean() && Disk().Revision==afterUpload,"image replay imported twice");
    await Send(new(){Id=two,Action="image",Text="第二张",Image=png});
    await Reject(Set(gear,Data(other,"设备",[one])));await Reject(Set(prop,Data(row,"原名称",[one,one])));await Reject(Set(prop,Data(row,"原名称",[Guid.NewGuid()])));
    await Send(Set(prop,Data(row,"原名称",[two,one])));var wrongSection=Set(prop,Data(row,"不能改区丢图",null));wrongSection.Section="gear";await Reject(wrongSection);var stale=Set(prop,Data(row,"旧写入",[]));await Send(Set(prop,Data(row,"编辑名称",null)));
    Check(Refs(Page(prop)).SequenceEqual([two,one]),"legacy save lost order or attachments");Check((await Send(stale)).GetProperty("outcome").GetString()=="conflict" && Refs(Page(prop)).Length==2,"stale save overwrote attachments");
    // Duplicate pages keep the originating table's attachment rules without occupying its navigation entry.
    var copy=Guid.NewGuid();var copyRow=Guid.NewGuid();
    await Send(new(){Id=copy,Action="wbPageAdd",Kind="table",Section="props-copy",Text="服化道副本",Data=Data(copyRow,"旧格式副本",null)});
    await Send(Set(copy,Data(copyRow,"添加配图",[one,two])));await Send(Set(copy,Data(copyRow,"旧格式改名",null)));
    Check(Refs(Page(copy)).SequenceEqual([one,two]) && Refs(Page(prop)).SequenceEqual([two,one]),"copy edits lost images or changed original order");
    await Send(new(){Id=Guid.NewGuid(),Action="wbPageDelete",Target=copy,Base=Page(copy).Version});
    var exportPath=Path.Combine(tmp.FullName,"recovery");await new NativePlan(Path.Combine(tmp.FullName,"isolated")).Export(Disk(),exportPath);
    var recovered=await new NativePlan(exportPath).Open(project,workbench:true);Check(Refs(recovered.Workbench!.Pages.Single(x=>x.Id==prop)).SequenceEqual([two,one]),"recovery lost attachments");
    var recoveredCopy=recovered.Workbench!.Pages.Single(p=>p.Id==copy);
    Check(recoveredCopy.Archived && recoveredCopy.Section=="props-copy" && recoveredCopy.Data.GetProperty("rows")[0].GetProperty("id").GetGuid()==copyRow && Refs(recoveredCopy).SequenceEqual([one,two]),"recovery lost archived copy identity or image order");
    room=await Room.Load(tmp.FullName,project,workbench:true);await Send(new(){Id=Guid.NewGuid(),Action="wbPageDelete",Target=prop,Base=Page(prop).Version});await Send(new(){Id=Guid.NewGuid(),Action="wbPageRestore",Target=prop,Base=Page(prop).Version});Check(Refs(Page(prop)).SequenceEqual([two,one]),"archive/restore lost attachments");
    await Send(new(){Id=Guid.NewGuid(),Action="delete",Target=one,Base=Disk().Blocks.Single(x=>x.Id==one).Version});await Send(Set(prop,Data(row,"保留历史引用",[two,one])));await Reject(Set(prop,Data(other,"不能新绑定已移除图",[one])));
    await Send(Set(prop,Data(row,"清空引用",[])));Check(Refs(Page(prop)).Length==0,"explicit clear failed");Check(Page(prop).Data.GetProperty("rows")[0].GetProperty("cells").GetProperty("notes").GetString()=="原备注","lost notes");
    Console.WriteLine("PASS: native media import replay, scoped validation, legacy update, conflict, package recovery, archive/restore, retained removed image and explicit clear.");
}
finally
{
    var parent=Path.GetFullPath(Path.GetTempPath());
    if(Path.TrimEndingDirectorySeparator(tmp.Parent!.FullName)==Path.TrimEndingDirectorySeparator(parent) && tmp.Name.StartsWith("planning-prop-images-",StringComparison.Ordinal) && !tmp.Attributes.HasFlag(FileAttributes.ReparsePoint))tmp.Delete(recursive:true);
}
