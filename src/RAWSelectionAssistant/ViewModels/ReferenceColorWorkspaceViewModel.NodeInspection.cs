using System.Windows;
using System.Windows.Media.Imaging;
using RAWSelectionAssistant.Core.Services.Color;
using RAWSelectionAssistant.Core.Services.AssetLibrary.VisualAnalysis;
using RAWSelectionAssistant.Core.Services.Color.ControlledIcc;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.ViewModels;

public sealed partial class ReferenceColorWorkspaceViewModel
{
    // Read-only inspection owns a frozen route, not a temporary mutation of the editor/export recipe.
    internal NodeInspection? InspectNode(Guid id)
    {
        if (_disposed || IsLoading || ActiveTarget is not {} target || !Editor.IsSettled) return null;
        if(target.RawDefinition?.InstantFilm is not null)return null;
        var stack = Editor.AdjustmentStack.DeepClone();
        if (!StudioGraphRouting.Nodes(stack).Any(n => n.Id == id)) return null;
        var graph = stack.Graph ?? StudioNodeGraph.FromSerial(stack.Nodes);
        if(graph.Version==1)
        {var ordered=StudioGraphRouting.Nodes(stack).ToArray();var prefix=ordered.Take(Array.FindIndex(ordered,n=>n.Id==id)+1).ToArray();stack=stack with{Nodes=prefix,Graph=StudioNodeGraph.FromSerial(prefix) with{GroupAmount=graph.GroupAmount,GroupEnabled=graph.GroupEnabled}};}
        var inspected = graph.Version==1 ? stack.Normalize() : (stack with { Graph = graph with { Edges = graph.Edges.Where(e => e.To != StudioNodeGraph.Output)
            .Append(new(id,"rgb",StudioNodeGraph.Output,"rgb")).ToArray() } }).Normalize();
        return new NodeInspection(this, target, inspected);
    }

    internal sealed class NodeInspection : IDisposable
    {
        private readonly ReferenceColorWorkspaceViewModel owner;
        private readonly ReferenceTargetItem target;
        private readonly Guid? variant;
        private readonly ColorAdjustmentStack original, inspected;
        private readonly ProfessionalRawMaster? master;
        private readonly ProfessionalRawDefinition? originalDefinition, definition;
        private readonly BitmapSource? raster;
        private readonly FrozenRawMaster? legacy;
        private readonly ReferenceLook? look;
        private readonly CancellationTokenSource lifetime = new();
        private readonly SemaphoreSlim gate = new(1,1);
        private readonly IDisposable? pin;
        private readonly LinkedList<(string Key,BitmapSource Image,long Bytes,IDisposable Charge)> tiles=[];
        private int readers;
        private bool retired, released;
        internal Size Size { get; }
        internal bool IsCurrent => !retired && !owner._disposed && !owner.IsLoading && ReferenceEquals(owner.ActiveTarget,target)
            && target.ActiveEditVersionId == variant && ReferenceEquals(owner.Editor.AdjustmentStack,original)
            && ReferenceEquals(target.RawDefinition,originalDefinition) && ReferenceEquals(owner.Editor.SelectedLook,look);
        internal NodeInspection(ReferenceColorWorkspaceViewModel owner,ReferenceTargetItem target,ColorAdjustmentStack route)
        {
            this.owner=owner;this.target=target;variant=target.ActiveEditVersionId;original=owner.Editor.AdjustmentStack;
            originalDefinition=target.RawDefinition;inspected=route;master=target.LinearRawMaster;legacy=target.RawMaster;raster=owner.Editor.SourceImage;look=owner.Editor.SelectedLook;
            definition=target.RawDefinition is {} d ? d with {LocalEdits=new(route,d.IsRenderedInput?2:1)} : null;
            if(master is not null && definition is not null)
            { var size=ProfessionalRawPipeline.OutputSize(master,definition);Size=new(size.Width,size.Height);pin=StudioGlobalResources.RetainBuffer(master.Image,master.Image.PixelCount*12L); }
            else if(legacy is not null){Size=new(legacy.Width,legacy.Height);pin=StudioGlobalResources.RetainBuffer(legacy.Image,legacy.Image.PixelCount*12L);}
            else if(raster is not null)Size=new(raster.PixelWidth,raster.PixelHeight);
        }
        // A cancelled provider cannot publish; leases stay held until its actual work returns.
        internal async Task<BitmapSource> RenderAsync(int edge,Rect? region,CancellationToken outer)
        {
            if(!IsCurrent)throw new OperationCanceledException();
            readers++;
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token,outer);
            var token=linked.Token;bool entered=false;
            try
            {
                await gate.WaitAsync(token);entered=true;token.ThrowIfCancellationRequested();
                await ProfessionalRawResourcePolicy.HeavyWork.WaitAsync(token);
                try
                {
                    var key=region?.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    if(key is not null && tiles.FirstOrDefault(x=>x.Key==key) is {Image:not null} cached)
                    {var hit=tiles.Find(cached)!;tiles.Remove(hit);tiles.AddFirst(hit);return cached.Image;}
                    var image=await Task.Run(()=>Render(edge,region,token),token);token.ThrowIfCancellationRequested();
                    if(key is not null&&!retired)
                    {long bytes=checked((long)image.PixelWidth*image.PixelHeight*4);var charge=StudioGlobalResources.ReserveWork(bytes);tiles.AddFirst((key,image,bytes,charge));while(tiles.Count>16||tiles.Sum(x=>x.Bytes)>16L*1024*1024){tiles.Last!.Value.Charge.Dispose();tiles.RemoveLast();}}
                    return image;
                }
                finally{ProfessionalRawResourcePolicy.HeavyWork.Release();}
            }
            finally {if(entered)gate.Release();readers--;ReleaseRetired();}
        }
        private BitmapSource Render(int edge,Rect? region,CancellationToken token)
        {
            if(master is not null && definition is not null)
            {
                if(region is {} r)
                {
                    using var work=StudioGlobalResources.ReserveWork(checked((long)r.Width*(long)r.Height*96+4*1024*1024));
                    using var pixels=ProfessionalRawPipeline.RenderRegion(master,definition,(int)r.X,(int)r.Y,(int)r.Width,(int)r.Height,token);
                    if(definition.ColorState is {} color)
                    {using var cms=new LcmsRgbEngine();using var transform=cms.CreateTransform(color.Working,cms.StandardProfile("sRGB"));using var display=new HighBitDepthImageBuffer(pixels.Width,pixels.Height,transform.Convert(pixels.Rgb32.Span,token));return RawDisplayBitmapAdapter.ToBitmap(display.ToVisualRgb24(token));}
                    return RawDisplayBitmapAdapter.ToBitmap(pixels.ToVisualRgb24(token));
                }
                using var previewWork=StudioGlobalResources.ReserveWork(checked((long)Math.Min(edge,(int)Size.Width)*Math.Min(edge,(int)Size.Height)*24+16*1024*1024));
                using var preview=ProfessionalRawPipeline.RenderPreview(master,definition,edge,token);
                return StudioQuickExport.ApplyOrientation(RawDisplayBitmapAdapter.ToBitmap(preview.ToVisualRgb24(token)),preview.Orientation);
            }
            // Legacy spatial tools need their complete historical processing context. Never run them on a cropped input.
            if(legacy is not null)
            {
                if(region is not null && Size.Width*Size.Height>1024*1024)throw new NotSupportedException("此历史 RAW 配方暂仅提供节点代理；原像素请使用线性变体。");
                using var rendered=owner._rawPipeline.Render(legacy.Image,look,inspected,region is null?edge:0,token).ProcessingPixels ?? throw new InvalidOperationException("历史 RAW 未提供高精度节点结果。");
                var image=RawDisplayBitmapAdapter.ToBitmap(rendered.ToVisualRgb24(token));
                return Crop(image,region);
            }
            if(raster is null)throw new InvalidOperationException("没有可检查的节点输入。");
            if(region is not null && Size.Width*Size.Height>1024*1024)throw new NotSupportedException("此历史 RGB 配方暂仅提供节点代理；原像素请使用颜色管理变体。");
            BitmapSource source=raster;
            if(region is null){double scale=Math.Min(1,edge/Math.Max(Size.Width,Size.Height));var small=new TransformedBitmap(source,new System.Windows.Media.ScaleTransform(scale,scale));small.Freeze();source=small;}
            var result=ColorStudioBitmapRenderer.Render(source,inspected,look,token);
            return Crop(result,region);
        }
        private static BitmapSource Crop(BitmapSource image,Rect? region)
        {
            if(region is not {} r)return image;
            var crop=new CroppedBitmap(image,new Int32Rect((int)r.X,(int)r.Y,(int)r.Width,(int)r.Height));crop.Freeze();return crop;
        }
        public void Dispose(){if(retired)return;retired=true;lifetime.Cancel();ReleaseRetired();}
        private void ReleaseRetired(){if(!retired||readers!=0||released)return;released=true;foreach(var tile in tiles)tile.Charge.Dispose();tiles.Clear();pin?.Dispose();lifetime.Dispose();gate.Dispose();}
    }
}
