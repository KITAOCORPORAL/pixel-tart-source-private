using System.Text.Json;
using System.Text.Json.Nodes;
using static PlanningReview.Rules;

namespace PlanningReview;

internal static class WorkbenchDelivery
{
    public const string Changed = "团队协作稿自预览后已有变化。请重新预览后再导出。";
    internal sealed record Draft(Guid Project, Guid Document, string Title, bool Team, long Revision,
        string Audience, bool IncludeNotes, string? ScheduleGuidance, IReadOnlyList<WorkPage> Pages, IReadOnlyList<ShotDetail> ShotDetails,
        IReadOnlyList<Guid> Order, IReadOnlyList<Block> Blocks, IReadOnlyList<Discussion> Threads);

    public static bool IsAudience(string? audience) => audience is "clean" or "client" or "assistant" or "review";

    public static Draft Capture(Notebook book, string audience, bool? includeNotes)
    {
        var wb = book.Workbench ?? throw new Problem(404, "此实例未开启工作台");
        Need(IsAudience(audience) && (includeNotes != true || audience is "assistant" or "review") &&
            (audience != "review" || includeNotes != false), "稿件用途与批注范围不一致。", 422);

        IReadOnlyList<WorkPage> pages = wb.Pages.Where(page => !page.Archived).ToArray();
        string? scheduleGuidance = null;
        if (audience is "client" or "assistant")
        {
            var timeline = pages.Any(p => p.Kind == "table" && p.Section == "timeline");
            var crew = pages.Any(p => p.Kind == "table" && p.Section == "crew");
            if (timeline || crew)
            {
                var guidance = new List<string>();
                if (timeline) guidance.Add("拍摄时段以「当天时间表」为准。");
                if (crew) guidance.Add("人员到场见「人员」。");
                if (timeline && pages.Any(p => p.Kind == "doc" && p.Section is "brief" or "document" &&
                    p.Data.GetProperty("paragraphs").EnumerateArray().Any(p => p.TryGetProperty("nativeTable", out _))))
                    guidance.Add("正文附表如有手写通告时间，保留原文。");
                scheduleGuidance = string.Concat(guidance);
            }
            var rank = audience == "client" ? new[] { "overview", "shots", "timeline", "venue" } : new[] { "timeline", "venue" };
            var shots = book.Blocks.Where(b => b.Kind == "shot" && !b.Removed).ToDictionary(b => b.Id);
            var shotNames = book.Order.Where(shots.ContainsKey).Select((id, index) => (id, name: $"{index + 1:00} · {shots[id].Text}"))
                .ToDictionary(item => item.id, item => item.name);
            int Rank(WorkPage page)
            {
                var index = Array.IndexOf(rank, page.Section);
                return index < 0 ? rank.Length : index;
            }
            pages = pages.OrderBy(Rank).Select(page => SelectFields(page, audience, shotNames)).ToArray();
        }

        var withNotes = audience == "review" || audience == "assistant" && includeNotes == true;
        return new(book.Project, book.Document, book.Title, book.Team, book.Revision, audience,
            withNotes, scheduleGuidance, pages, wb.ShotDetails, book.Order, book.Blocks, withNotes ? book.Threads : []);
    }

    private static WorkPage SelectFields(WorkPage page, string audience, IReadOnlyDictionary<Guid, string> shotNames)
    {
        if (page.Kind != "table") return page;

        var keys = page.Data.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("key").GetString()!).ToHashSet(StringComparer.Ordinal);
        // The venue permit uses the reserved machine column `permit`; no other built-in table
        // emits it. Older copies kept the key while omitting the originating section tag.
        var redact = audience == "client" && keys.Contains("permit");
        var timeline = page.Section == "timeline" && keys.Contains("shots");
        var rename = audience == "client" && page.Section == "overview";
        if (!redact && !timeline && !rename) return page;

        var data = page.Data;
        if (redact || timeline)
        {
            var table = JsonNode.Parse(data.GetRawText())!.AsObject();
            var columns = table["columns"]!.AsArray();
            for (var index = columns.Count - 1; index >= 0; index--)
            {
                var column = columns[index]!.AsObject();
                var key = column["key"]!.GetValue<string>();
                if (redact && key == "permit") columns.RemoveAt(index);
                if (timeline && key == "shots") column["label"] = "关联镜头";
            }
            foreach (var row in table["rows"]!.AsArray())
            {
                var cells = row!["cells"]!.AsObject();
                if (redact) cells.Remove("permit");
                if (timeline && cells["shots"] is {} references)
                    cells["shots"] = string.Join("、", references.GetValue<string>().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                        .Select(value => Guid.TryParse(value, out var id) && shotNames.TryGetValue(id, out var name) ? name : value));
            }
            data = Workbench.Enc(table);
        }
        return new WorkPage
        {
            Id = page.Id, Kind = page.Kind, Section = page.Section, Title = rename ? "拍摄方向" : page.Title,
            Version = page.Version, Notices = page.Notices, Data = data
        };
    }
}
