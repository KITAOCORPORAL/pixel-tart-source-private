using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class ReferenceColorWorkspaceViewModel
{
    /// <summary>Inspectability only. Does not enable a bypassed group, reconnect a draft, or change rendering.</summary>
    public string LinearQualifierUnavailableReason(Guid nodeId)
    {
        var stack=Editor.AdjustmentStack;
        if(!Editor.IsLinearGraph)return "当前不是 PV8 线性节点。";
        var graph=stack.Graph??StudioNodeGraph.FromSerial(stack.Nodes);
        if(!graph.GroupEnabled)return "专业组已整体旁路，选区检查暂不可用。启用专业组后可检查；当前配方保持不变。";
        if(graph.GroupAmount==0)return "专业组强度为 0，选区检查暂不可用。提高组强度后可检查；当前配方保持不变。";
        if(!graph.RoutedIds(stack.Nodes).Contains(nodeId))return "此节点尚未完整接入输出，选区检查暂不可用。请先连接节点；当前配方保持不变。";
        return "";
    }

    /// <summary>Read-only, bounded actual node-input matte. Never temporarily mutates a recipe to draw an overlay.</summary>
    public async Task<BitmapSource?> PreviewLinearQualifierAsync(Guid nodeId,IReadOnlyDictionary<string,double> parameters,CancellationToken token)
    {
        if(_disposed||Editor.ReadOnlyTarget||!Editor.IsLinearGraph||Editor.SelectedAdjustmentNode is not {IsLocked:false} node||node.Id!=nodeId||ActiveTarget?.LinearRawMaster is not {} master||ActiveTarget.RawDefinition is not {} definition)return null;
        if(LinearQualifierUnavailableReason(nodeId).Length!=0)return null;
        var target=ActiveTarget;var variant=target.ActiveEditVersionId;var current=Editor.AdjustmentStack;
        var values=new Dictionary<string,double>(node.NumericParameters);foreach(var p in parameters)values[p.Key]=p.Value;
        var changed=node with{NumericParameters=values};if(!LinearGraphV8.Supported(changed))return null;
        var stack=current with{Nodes=current.Nodes.Select(n=>n.Id==nodeId?changed:n).ToArray()};
        using var pin=StudioGlobalResources.RetainBuffer(master.Image,(long)master.Image.Rgb32.Length*4);
        var result=await Task.Run(()=>
        {
            using var proxy=DocumentWorkingRendererV2.ProxyMaster(master,384,token);
            var m=master with{Image=proxy};var clean=definition with{LocalEdits=null};var prepared=DocumentWorkingRendererV2.Prepare(m,clean,token);
            var size=ProfessionalRawLocalRenderer.Size(m,definition);int w=size.Width,h=size.Height;var alpha=new byte[w*h];
            var oriented=ProfessionalRawPipeline.OrientedSize(master);double aspect=(double)oriented.Width/oriented.Height;
            var graph=new LinearGraphV8(stack,aspect,token);var scratch=new Vector3[graph.Slots];
            for(int y=0;y<h;y++)
            {
                token.ThrowIfCancellationRequested();using var row=DocumentWorkingRendererV2.Region(m,clean,0,y,w,1,token,prepared);
                for(int x=0;x<w;x++)
                {
                    var at=(definition.Geometry??new()).SourceTuple((x+.5)/w,(y+.5)/h,aspect);
                    float weight=graph.SelectionWeight(nodeId,new(row.Rgb32.Span.Slice(x*3,3)),at.X,at.Y,scratch);
                    alpha[y*w+x]=(byte)Math.Clamp(Math.Round(weight*255),0,255);
                }
            }
            var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Gray8,null,alpha,w);bitmap.Freeze();return bitmap;
        },token);
        token.ThrowIfCancellationRequested();
        if(_disposed||!ReferenceEquals(target,ActiveTarget)||target.ActiveEditVersionId!=variant||!ReferenceEquals(current,Editor.AdjustmentStack)||Editor.SelectedAdjustmentNode?.Id!=nodeId||Editor.SelectedAdjustmentNode.IsLocked||Editor.ReadOnlyTarget)return null;
        return result;
    }
}
