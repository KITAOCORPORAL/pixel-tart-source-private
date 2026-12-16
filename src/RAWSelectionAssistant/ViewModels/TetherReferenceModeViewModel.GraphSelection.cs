using System.Text.Json;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class TetherReferenceModeViewModel
{
    private static StudioGraphClipboard? _subgraphClipboard;
    public string? CopyGraphSubgraph(IEnumerable<Guid> ids)
    {
        try{_subgraphClipboard=StudioGraphSelection.Copy(AdjustmentStack,ids);StatusText=$"已复制 {_subgraphClipboard.Nodes.Count} 个节点及内部连线。";return JsonSerializer.Serialize(_subgraphClipboard);}
        catch(Exception e)when(e is InvalidDataException or ArgumentException){StatusText=e.Message;return null;}
    }
    public IReadOnlyList<Guid> PasteGraphSubgraph(string? payload=null)
    {
        try{
            if(ReadOnlyTarget)return[];var clipboard=payload is null?_subgraphClipboard:payload.Length<=4*1024*1024?JsonSerializer.Deserialize<StudioGraphClipboard>(payload):null;
            if(clipboard is null){StatusText="没有可粘贴的节点子图。";return[];}
            var(next,added)=StudioGraphSelection.Paste(AdjustmentStack,clipboard);if(!CommitGraphStack(next))return[];
            SelectedAdjustmentNode=AdjustmentNodes.First(n=>n.Id==added[0]);StatusText=$"已粘贴 {added.Count} 个独立节点；未连接到输出，请按需要接线。";return added;
        }catch(Exception e)when(e is InvalidDataException or ArgumentException or JsonException or NullReferenceException){StatusText="子图未粘贴："+e.Message;return[];}
    }
    public bool DeleteGraphSubgraph(IEnumerable<Guid> ids)
    {
        try{return CommitGraphStack(StudioGraphSelection.Delete(AdjustmentStack,ids));}
        catch(Exception e)when(e is InvalidDataException or ArgumentException){StatusText=e.Message;return false;}
    }
    public bool MoveGraphSubgraph(IEnumerable<Guid> ids,double dx,double dy)=>CommitGraph(StudioGraphSelection.Move(AdjustmentStack,ids,dx,dy),false);
}
