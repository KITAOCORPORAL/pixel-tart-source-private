using System.Windows;
using System.Windows.Input;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Views;
public sealed partial class StudioNodeGraphView
{
    private const string ClipboardFormat="GuangJing.StudioSubgraph.v1";
    private readonly HashSet<Guid> selectedIds=[];
    private bool boxSelecting;
    public IReadOnlyCollection<Guid> SelectedNodeIds=>selectedIds.ToArray();
    private void PruneSelection()=>selectedIds.RemoveWhere(id=>editor.AdjustmentNodes.All(n=>n.Id!=id));
    internal void SelectNode(Guid id,bool toggle)
    {
        var node=editor.AdjustmentNodes.FirstOrDefault(n=>n.Id==id);if(!toggle)selectedIds.Clear();
        if(node is not null){if(!toggle||!selectedIds.Remove(id))selectedIds.Add(id);editor.SelectedAdjustmentNode=selectedIds.Contains(id)?node:editor.AdjustmentNodes.LastOrDefault(n=>selectedIds.Contains(n.Id));}
        InvalidateVisual();
    }
    internal void SelectBox(Rect rectangle,bool additive)
    {
        if(!additive)selectedIds.Clear();foreach(var p in editor.GraphView.Positions.Where(p=>rectangle.IntersectsWith(new Rect(p.X,p.Y,132,88))))if(editor.AdjustmentNodes.Any(n=>n.Id==p.NodeId))selectedIds.Add(p.NodeId);
        editor.SelectedAdjustmentNode=editor.AdjustmentNodes.LastOrDefault(n=>selectedIds.Contains(n.Id));InvalidateVisual();
    }
    private bool HandleSelectionKey(Key key,ModifierKeys modifiers)
    {
        if(modifiers!=ModifierKeys.Control)return false;
        if(key==Key.A){selectedIds.Clear();foreach(var n in editor.AdjustmentNodes)selectedIds.Add(n.Id);InvalidateVisual();return true;}
        if(key==Key.Z){editor.UndoAdjustmentCommand.Execute(null);return true;}if(key==Key.Y){editor.RedoAdjustmentCommand.Execute(null);return true;}
        if(key==Key.C){CopySelectedNodes();return true;}if(key==Key.V){PasteSelectedNodes();return true;}return false;
    }
    private void CopySelectedNodes()
    {
        if(selectedIds.Count==0&&editor.SelectedAdjustmentNode is{} active)selectedIds.Add(active.Id);var payload=editor.CopyGraphSubgraph(selectedIds);if(payload is null)return;
        try{Clipboard.SetData(ClipboardFormat,payload);}catch(System.Runtime.InteropServices.ExternalException){}
    }
    private void PasteSelectedNodes()
    {
        string? payload=null;try{if(Clipboard.ContainsData(ClipboardFormat))payload=Clipboard.GetData(ClipboardFormat) as string;}catch(System.Runtime.InteropServices.ExternalException){}
        var ids=editor.PasteGraphSubgraph(payload);if(ids.Count==0)return;selectedIds.Clear();foreach(var id in ids)selectedIds.Add(id);InvalidateVisual();
    }
    private void DeleteSelectedNodes()
    {
        var ids=selectedIds.Count>0?selectedIds.ToArray():editor.SelectedAdjustmentNode is{} active?new[]{active.Id}:[];
        if(editor.DeleteGraphSubgraph(ids)){PruneSelection();InvalidateVisual();}
    }
}
