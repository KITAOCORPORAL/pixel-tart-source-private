using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using static PlanningReview.Rules;

namespace PlanningReview;

internal static class WorkbenchDelivery
{
    public const string Changed = "团队协作稿自预览后已有变化。请重新预览后再导出。";
    public const string Expired = "此预览已到期。请重新预览后再导出。";
    internal const string LinkedScheduleType = "delivery-timeline";
    private const string ManualLabel = "作者手写｜参考资料";
    internal sealed record TableChoice(Guid PageId, Guid BlockId, string Mode, Guid? TimelinePageId=null, IReadOnlyList<Guid>? RowIds=null);
    internal sealed record Request(Guid Project, Guid Document, long Revision, string Audience, bool IncludeNotes, IReadOnlyList<TableChoice> TableChoices);
    internal sealed record Ticket(Guid Owner, DateTimeOffset Expires, Request Request);
    internal sealed record ManualTable(Guid PageId, string PageTitle, Guid BlockId, string Kind, string Mode, string Label, Guid? TimelinePageId, IReadOnlyList<Guid>? RowIds);
    internal sealed record TimelineChoice(Guid PageId, string Title, IReadOnlyList<TimelineRow> Rows);
    internal sealed record TimelineRow(Guid Id, string Name, string Date, string Start, string End, string Place);
    internal sealed record Draft(Guid Project, Guid Document, string Title, bool Team, long Revision,
        string Audience, bool IncludeNotes, string? ScheduleGuidance, IReadOnlyList<TableChoice> TableChoices,
        IReadOnlyList<ManualTable> ManualTables, IReadOnlyList<TimelineChoice> TimelineChoices,
        IReadOnlyList<WorkPage> Pages, IReadOnlyList<ShotDetail> ShotDetails,
        IReadOnlyList<Guid> Order, IReadOnlyList<Block> Blocks, IReadOnlyList<Discussion> Threads,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] Guid? PreviewId=null);
    private sealed record TableTarget(Guid PageId, string PageTitle, Guid BlockId, string Kind, string Label);
    private record InlineText(Guid Id, string Type, string Text);
    private sealed record TableCell(int ColSpan, int RowSpan, InlineText[] Paragraphs);
    private sealed record TableRow(TableCell[] Cells);
    private sealed record InlineTable(TableRow[] Rows, bool RepeatHeader);
    private sealed record LinkedTable(Guid Id, string Type, string Text, InlineTable NativeTable) : InlineText(Id,Type,Text);

    public static bool IsAudience(string? audience) => audience is "clean" or "client" or "assistant" or "review";
    public static Draft Capture(Notebook book,string audience,bool? includeNotes) => Capture(book,audience,includeNotes,[]);
    public static Draft Capture(Notebook book,Request request) => Capture(book,request.Audience,request.IncludeNotes,request.TableChoices);

    private static Draft Capture(Notebook book,string audience,bool? includeNotes,IReadOnlyList<TableChoice> choices)
    {
        var wb=book.Workbench??throw new Problem(404,"此实例未开启工作台");
        Need(IsAudience(audience)&&(includeNotes!=true||audience is "assistant" or "review")&&
            (audience!="review"||includeNotes!=false),"稿件用途与批注范围不一致。",422);
        if(choices is null||choices.Count>200||choices.Any(c=>c is null))throw new Problem(422,"内嵌通告范围无效或数量超限。");
        Need(audience=="assistant"||choices.Count==0,"仅现场助理通告可修改本次内嵌表格范围。",422);

        var pages=wb.Pages.Where(page=>!page.Archived).ToArray();
        var canonicalTimelineId=NativeWorkbenchProjection.TimelineId(book.Document);
        var timelinePages=pages.Where(IsTimeline).OrderByDescending(page=>page.Id==canonicalTimelineId).ToArray();
        var assistant=audience=="assistant";
        var targets=assistant?GetTableTargets(pages):[];
        var normalized=assistant?NormalizeChoices(choices,targets,timelinePages,canonicalTimelineId):[];
        var byTarget=normalized.ToDictionary(c=>(c.PageId,c.BlockId));
        var manual=targets.Select(t=>
        {
            var decision=byTarget.GetValueOrDefault((t.PageId,t.BlockId));
            return new ManualTable(t.PageId,t.PageTitle,t.BlockId,t.Kind,decision?.Mode??"original",t.Label,decision?.TimelinePageId,decision?.RowIds);
        }).ToArray();
        var timelineChoices=assistant?timelinePages.Select(TimelineForUi).ToArray():[];

        string? guidance=null;
        if(audience is "client" or "assistant")
        {
            var briefGuide=new List<string>();
            if(timelinePages.Length>0)briefGuide.Add("拍摄时段以「当天时间表」为准。");
            if(pages.Any(p=>p.Kind=="table"&&p.Section=="crew"))briefGuide.Add("人员到场见「人员」。");
            if(assistant&&manual.Any(t=>t.Mode=="original"))briefGuide.Add("标为「作者手写｜参考资料」的附表请勿用于核对执行时间。");
            if(audience=="client"&&timelinePages.Length>0&&GetTableTargets(pages).Length>0)briefGuide.Add("正文附表如有手写通告时间，保留原文。");
            if(briefGuide.Count>0)guidance=string.Concat(briefGuide);

            var rank=audience=="client"?new[]{"overview","shots","timeline","venue"}:new[]{"timeline","venue"};
            var shots=book.Blocks.Where(b=>b.Kind=="shot"&&!b.Removed).ToDictionary(b=>b.Id);
            var shotNames=book.Order.Where(shots.ContainsKey).Select((id,index)=>(id,name:$"{index+1:00} · {shots[id].Text}"))
                .ToDictionary(item=>item.id,item=>item.name);
            int Rank(WorkPage page)
            {
                var index=Array.IndexOf(rank,page.Section);
                return index<0?rank.Length:index;
            }
            pages=pages.OrderBy(Rank).ThenByDescending(page=>IsTimeline(page)&&page.Id==canonicalTimelineId)
                .Select(page=>SelectFields(page,audience,shotNames)).ToArray();
            if(assistant)
            {
                var projectedTimeline=pages.Where(IsTimeline).ToDictionary(page=>page.Id);
                pages=pages.Select(page=>ProjectManualTables(page,byTarget,projectedTimeline)).OfType<WorkPage>().ToArray();
                if(wb.NativeReferenceGroups is {Count:>0} groups)
                    pages=[..pages,..groups.Select(group=>ProjectNativeReference(group,projectedTimeline))];
            }
        }

        var withNotes=audience=="review"||assistant&&includeNotes==true;
        return new(book.Project,book.Document,book.Title,book.Team,book.Revision,audience,withNotes,guidance,
            normalized,manual,timelineChoices,pages,wb.ShotDetails,book.Order,book.Blocks,withNotes?book.Threads:[]);
    }

    private static bool IsManualPage(WorkPage page)=>page.Kind=="table"&&page.Section=="";
    private static TableTarget[] GetTableTargets(IEnumerable<WorkPage> pages)=>pages.SelectMany(TableTargets).ToArray();
    private static IEnumerable<TableTarget> TableTargets(WorkPage page)
    {
        if(IsManualPage(page))yield return new(page.Id,page.Title,page.Id,"page",page.Title);
        if(page.Kind!="doc")yield break;
        var index=0;
        foreach(var paragraph in page.Data.GetProperty("paragraphs").EnumerateArray())
        {
            if(!paragraph.TryGetProperty("nativeTable",out var table))continue;
            index++;
            var sample=table.GetProperty("rows").EnumerateArray().Take(2).SelectMany(row=>row.GetProperty("cells").EnumerateArray())
                .SelectMany(cell=>cell.GetProperty("paragraphs").EnumerateArray()).Select(p=>p.GetProperty("text").GetString()?.Trim()??"")
                .Where(text=>text.Length>0).Take(3).Select(text=>text.Length>32?text[..32]+"…":text).ToArray();
            var label=$"{page.Title} · 表格 {index}"+(sample.Length>0?" · "+string.Join("／",sample):"");
            yield return new(page.Id,page.Title,paragraph.GetProperty("id").GetGuid(),"inline",label);
        }
    }

    private static TableChoice[] NormalizeChoices(IReadOnlyList<TableChoice> choices,IReadOnlyList<TableTarget> targets,
        WorkPage[] timelines,Guid canonicalId)
    {
        var validTargets=targets.Select(t=>(t.PageId,t.BlockId)).ToHashSet();
        var seen=new HashSet<(Guid,Guid)>();
        var byPage=timelines.ToDictionary(page=>page.Id);
        var defaultTimeline=timelines.FirstOrDefault(page=>page.Id==canonicalId)??(timelines.Length==1?timelines[0]:null);
        var normalized=new List<TableChoice>(choices.Count);
        foreach(var choice in choices)
        {
            Need(validTargets.Contains((choice.PageId,choice.BlockId)),"所选手写通告表已失效。请重新预览并选择。",422);
            Need(seen.Add((choice.PageId,choice.BlockId)),"内嵌表格重复选择。",422);
            Need(choice.Mode is "original" or "omit" or "timeline","内嵌通告范围无效。",422);
            if(choice.Mode!="timeline")
            {
                Need(choice.TimelinePageId is null&&choice.RowIds is null,"只有替换方式可以附带当日通告选择。",422);
                normalized.Add(choice);
                continue;
            }
            var timeline=choice.TimelinePageId is {} target?byPage.GetValueOrDefault(target):defaultTimeline;
            if(timeline is null)throw new Problem(422,"选用的当天时间表不存在或不唯一。请重新预览并选择。");
            if(choice.RowIds is {} requested)
            {
                Need(requested.Count is >0 and <=1000&&requested.Distinct().Count()==requested.Count,"请选择至少一条当天通告且不得重复。",422);
                var live=ActiveRows(timeline).Select(row=>row.GetProperty("id").GetGuid()).ToHashSet();
                Need(requested.All(live.Contains),"选用的当天通告行已失效。请重新预览并选择。",422);
            }
            else Need(ActiveRows(timeline).Any(),"当天时间表没有可用通告。请重新预览并选择。",422);
            normalized.Add(choice with {TimelinePageId=timeline.Id});
        }
        return normalized.ToArray();
    }

    private static bool IsTimeline(WorkPage page)=>page.Kind=="table"&&page.Section=="timeline";
    private static bool ArchivedRow(JsonElement row)=>Cell(row,"archive")=="已归档";
    private static IEnumerable<JsonElement> ActiveRows(WorkPage page)=>page.Data.GetProperty("rows").EnumerateArray().Where(row=>!ArchivedRow(row));
    private static string Cell(JsonElement row,string key)=>row.GetProperty("cells").TryGetProperty(key,out var value)?value.GetString()??"":"";
    private static TimelineChoice TimelineForUi(WorkPage page)=>new(page.Id,page.Title,ActiveRows(page)
        .Select(row=>new TimelineRow(row.GetProperty("id").GetGuid(),Cell(row,"name"),Cell(row,"date"),Cell(row,"start"),Cell(row,"end"),Cell(row,"place"))).ToArray());

    private static WorkPage? ProjectManualTables(WorkPage page, IReadOnlyDictionary<(Guid,Guid),TableChoice> choices,
        IReadOnlyDictionary<Guid,WorkPage> timeline)
    {
        if(IsManualPage(page))
        {
            var choice=choices.GetValueOrDefault((page.Id,page.Id));
            if(choice?.Mode=="omit")return null;
            if(choice?.Mode!="timeline")return PageWith(page,page.Data,$"{page.Title} · {ManualLabel}");
            var source=timeline[choice.TimelinePageId!.Value];
            object[] contents=[new InlineText(DerivedId(page.Id,"source"),"caption","来源：当天时间表 · 当前修订（本次替换）"),
                CreateInlineTable(page.Id,source,RowsById(source,choice.RowIds))];
            return new WorkPage {Id=page.Id,Title=page.Title,Section=page.Section,Kind="doc",Version=page.Version,
                Notices=page.Notices,Data=Workbench.Enc(new {paragraphs=contents})};
        }
        if(page.Kind!="doc")return page;
        var paragraphs=page.Data.GetProperty("paragraphs").EnumerateArray().ToArray();
        if(!paragraphs.Any(p=>p.TryGetProperty("nativeTable",out _)))return page;
        var projected=new JsonArray();
        foreach(var paragraph in paragraphs)
        {
            if(!paragraph.TryGetProperty("nativeTable",out _))
            {
                projected.Add(JsonNode.Parse(paragraph.GetRawText()));
                continue;
            }
            var id=paragraph.GetProperty("id").GetGuid();
            var choice=choices.GetValueOrDefault((page.Id,id));
            if(choice?.Mode=="omit")continue;
            if(choice?.Mode!="timeline")
            {
                projected.Add(JsonSerializer.SerializeToNode(new InlineText(DerivedId(id,"manual"),"caption",ManualLabel),Json));
                projected.Add(JsonNode.Parse(paragraph.GetRawText()));
                continue;
            }
            var source=timeline[choice.TimelinePageId!.Value];
            projected.Add(JsonSerializer.SerializeToNode(new InlineText(DerivedId(id,"source"),"caption","来源：当天时间表 · 当前修订（本次替换）"),Json));
            var rows=RowsById(source,choice.RowIds);
            projected.Add(JsonSerializer.SerializeToNode(CreateInlineTable(id,source,rows),Json));
        }
        var document=JsonNode.Parse(page.Data.GetRawText())!.AsObject();
        document["paragraphs"]=projected;
        return PageWith(page,Workbench.Enc(document));
    }

    private static WorkPage ProjectNativeReference(NativeReferenceGroup group,IReadOnlyDictionary<Guid,WorkPage> timeline)
    {
        var source=timeline.GetValueOrDefault(group.PageId);
        var rows=source is null?[]:RowsById(source,group.RowIds);
        var paragraphs=new List<object>();
        paragraphs.Add(new InlineText(DerivedId(group.StructureId,"source"),"caption","来源：原生摄影资源中的通告引用 · 当天时间表当前修订"));
        var missing=group.RowIds.Count-rows.Length;
        if(missing>0)paragraphs.Add(new InlineText(DerivedId(group.StructureId,"missing"),"p",$"原生通告引用已部分或全部失效（{missing} 条未找到或已归档）。请核对当天时间表。"));
        if(source is not null&&rows.Length>0)paragraphs.Add(CreateInlineTable(group.StructureId,source,rows));
        return new WorkPage {Id=DerivedId(group.StructureId,"delivery-page"),Kind="doc",Section="delivery-timeline-reference",
            Title="原生摄影资源中的通告引用",Data=Workbench.Enc(new {paragraphs})};
    }

    private static JsonElement[] RowsById(WorkPage page,IReadOnlyList<Guid>? ids)
    {
        if(ids is null)return ActiveRows(page).ToArray();
        var selected=ids.ToHashSet();
        return ActiveRows(page).Where(row=>selected.Contains(row.GetProperty("id").GetGuid())).ToArray();
    }

    private static LinkedTable CreateInlineTable(Guid block,WorkPage timeline,JsonElement[] rows)
    {
        var columns=timeline.Data.GetProperty("columns").EnumerateArray().Select(c=>(Key:c.GetProperty("key").GetString()!,Label:c.GetProperty("label").GetString()!))
            .Where(c=>c.Key!="archive").OrderBy(c=>c.Key=="name"?0:1).ToArray();
        if(columns.Length==0)columns=[("archive","状态")];
        TableCell MakeCell(int row,int column,string text)=>new(1,1,[new(DerivedId(block,$"{row}:{column}"),"p",text)]);
        var tableRows=new List<TableRow>{new(columns.Select((c,i)=>MakeCell(0,i,c.Label)).ToArray())};
        for(var row=0;row<rows.Length;row++)
        {
            var index=row;
            tableRows.Add(new(columns.Select((c,i)=>MakeCell(index+1,i,Cell(rows[index],c.Key))).ToArray()));
        }
        return new LinkedTable(block,LinkedScheduleType,"",new(tableRows.ToArray(),true));
    }

    private static Guid DerivedId(Guid id,string part)=>new(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{id:N}:delivery:{part}")).AsSpan(0,16));

    private static WorkPage SelectFields(WorkPage page,string audience,IReadOnlyDictionary<Guid,string> shotNames)
    {
        if(page.Kind!="table")return page;
        var keys=page.Data.GetProperty("columns").EnumerateArray().Select(c=>c.GetProperty("key").GetString()!).ToHashSet(StringComparer.Ordinal);
        // Older copies kept the reserved permit key while omitting the originating section tag.
        var redact=audience=="client"&&keys.Contains("permit");
        var timeline=IsTimeline(page)&&keys.Contains("shots");
        var activeTimeline=IsTimeline(page)&&audience=="assistant";
        var rename=audience=="client"&&page.Section=="overview";
        if(!redact&&!timeline&&!rename&&!activeTimeline)return page;
        var data=page.Data;
        if(redact||timeline||activeTimeline)
        {
            var table=JsonNode.Parse(data.GetRawText())!.AsObject();
            var columns=table["columns"]!.AsArray();
            for(var index=columns.Count-1;index>=0;index--)
            {
                var column=columns[index]!.AsObject();
                var key=column["key"]!.GetValue<string>();
                if(redact&&key=="permit")columns.RemoveAt(index);
                if(timeline&&key=="shots")column["label"]="关联镜头";
            }
            var rows=table["rows"]!.AsArray();
            for(var index=rows.Count-1;index>=0;index--)
            {
                var cells=rows[index]!["cells"]!.AsObject();
                if(activeTimeline&&cells["archive"]?.GetValue<string>()=="已归档")
                {
                    rows.RemoveAt(index);
                    continue;
                }
                if(redact)cells.Remove("permit");
                if(timeline&&cells["shots"] is {} references)
                    cells["shots"]=string.Join("、",references.GetValue<string>().Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries)
                        .Select(value=>Guid.TryParse(value,out var id)&&shotNames.TryGetValue(id,out var name)?name:value));
            }
            data=Workbench.Enc(table);
        }
        return PageWith(page,data,rename?"拍摄方向":null);
    }

    private static WorkPage PageWith(WorkPage page,JsonElement data,string? title=null)=>new()
    {
        Id=page.Id, Kind=page.Kind, Section=page.Section, Title=title??page.Title, Version=page.Version, Notices=page.Notices, Data=data
    };
}
