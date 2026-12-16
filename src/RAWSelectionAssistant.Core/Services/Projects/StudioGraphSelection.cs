namespace RAWSelectionAssistant.Core.Services.Projects;
public sealed record StudioGraphClipboard(int Schema,int ProcessingVersion,string WorkingSpace,IReadOnlyList<ColorAdjustmentStackNode> Nodes,IReadOnlyList<StudioGraphPosition> Positions,IReadOnlyList<StudioGraphEdge> Edges);
public static class StudioGraphSelection
{
    public static StudioGraphClipboard Copy(ColorAdjustmentStack stack,IEnumerable<Guid> selection)
    {
        var source=stack.Normalize();var ids=selection.ToHashSet();var nodes=source.Nodes.Where(n=>ids.Contains(n.Id)).ToArray();
        if(nodes.Length==0||nodes.Length!=ids.Count||nodes.Any(n=>n.IsLocked))throw new InvalidDataException("请选择未锁定的调色节点；输入、输出及锁定节点不复制。");
        var g=source.Graph??StudioNodeGraph.FromSerial(source.Nodes);
        return new(1,source.ProcessingVersion,source.WorkingSpace,nodes.Select(n=>n.Normalize()).ToArray(),g.Positions.Where(p=>ids.Contains(p.NodeId)).Select(p=>p with{}).ToArray(),g.Edges.Where(e=>ids.Contains(e.From)&&ids.Contains(e.To)).Select(e=>e with{}).ToArray());
    }
    public static (ColorAdjustmentStack Stack,IReadOnlyList<Guid> AddedIds) Paste(ColorAdjustmentStack destination,StudioGraphClipboard clip,double dx=44,double dy=44)
    {
        var target=destination.Normalize();if(clip.Schema!=1||clip.ProcessingVersion!=target.ProcessingVersion||clip.WorkingSpace!=target.WorkingSpace||clip.Nodes is null||clip.Positions is null||clip.Edges is null||clip.Nodes.Count is <1 or >64||target.Nodes.Count+clip.Nodes.Count>64||clip.Nodes.Any(n=>n.IsLocked)||!double.IsFinite(dx+dy))throw new InvalidDataException("子图版本、工作空间、锁定状态或节点数量不兼容。");
        var nodes=clip.Nodes.Select(n=>n.Normalize()).ToArray();var known=target.Nodes.Select(n=>n.Id).ToHashSet();var map=new Dictionary<Guid,Guid>();
        foreach(var n in nodes){Guid id;do{id=Guid.NewGuid();}while(id==StudioNodeGraph.Output||!known.Add(id));if(n.Id==StudioNodeGraph.Output||!map.TryAdd(n.Id,id))throw new InvalidDataException("子图节点身份无效。");}
        if(clip.Positions.Count!=nodes.Length||clip.Positions.Select(p=>p.NodeId).Distinct().Count()!=nodes.Length||clip.Positions.Any(p=>!map.ContainsKey(p.NodeId))||clip.Edges.Any(e=>!map.ContainsKey(e.From)||!map.ContainsKey(e.To)))throw new InvalidDataException("子图布局或内部连线不完整。");
        var g=target.Graph??StudioNodeGraph.FromSerial(target.Nodes);var added=nodes.Select(n=>n with{Id=map[n.Id],Name=n.Name+" 副本"}).ToArray();
        var next=target with{Version=3,Nodes=target.Nodes.Concat(added).ToArray(),Graph=g with{Version=g.Version==2||added.Any(n=>n.Type==ColorStudioNodeType.GraphMix)||clip.Edges.GroupBy(e=>e.From).Any(x=>x.Count()>1)?2:1,Positions=g.Positions.Concat(clip.Positions.Select(p=>new StudioGraphPosition(map[p.NodeId],p.X+dx,p.Y+dy))).ToArray(),Edges=g.Edges.Concat(clip.Edges.Select(e=>e with{From=map[e.From],To=map[e.To]})).ToArray()}};
        return(next.Normalize(),added.Select(n=>n.Id).ToArray());
    }
    public static ColorAdjustmentStack Delete(ColorAdjustmentStack stack,IEnumerable<Guid> selection)
    {
        var source=stack.Normalize();var ids=selection.ToHashSet();var nodes=source.Nodes.ToDictionary(n=>n.Id);
        if(ids.Count==0||ids.Count>=nodes.Count||ids.Any(id=>!nodes.TryGetValue(id,out var n)||n.IsLocked))throw new InvalidDataException("至少保留一个节点；输入、输出及锁定节点不能删除。");
        var g=source.Graph??StudioNodeGraph.FromSerial(source.Nodes);
        Guid? Primary(Guid id,HashSet<Guid> visiting){if(!ids.Contains(id))return id;if(!visiting.Add(id))throw new InvalidDataException("子图存在循环。");var edge=g.Edges.SingleOrDefault(e=>e.To==id&&e.Input==StudioNodeGraph.DefaultInput(nodes[id]));return edge is null?null:Primary(edge.From,visiting);}
        var edges=g.Edges.Where(e=>!ids.Contains(e.From)&&!ids.Contains(e.To)).ToList();foreach(var edge in g.Edges.Where(e=>ids.Contains(e.From)&&!ids.Contains(e.To)))if(Primary(edge.From,[]) is Guid from&&from!=edge.To)edges.Add(edge with{From=from});
        var next=g with{Positions=g.Positions.Where(p=>!ids.Contains(p.NodeId)).ToArray(),Edges=edges.ToArray()};
        foreach(var n in source.Nodes.Where(n=>n.IsLocked))if(!g.Edges.Where(e=>e.From==n.Id||e.To==n.Id).SequenceEqual(next.Edges.Where(e=>e.From==n.Id||e.To==n.Id)))throw new InvalidDataException("删除会改变锁定节点连线。");
        return(source with{Nodes=source.Nodes.Where(n=>!ids.Contains(n.Id)).ToArray(),Graph=next}).Normalize();
    }
    public static StudioNodeGraph Move(ColorAdjustmentStack stack,IEnumerable<Guid> selection,double dx,double dy)
    {
        var source=stack.Normalize();var g=source.Graph??StudioNodeGraph.FromSerial(source.Nodes);var ids=selection.ToHashSet();if(!double.IsFinite(dx+dy))throw new ArgumentException("位移必须有限。");var editable=source.Nodes.Where(n=>!n.IsLocked&&ids.Contains(n.Id)).Select(n=>n.Id).ToHashSet();
        return(g with{Positions=g.Positions.Select(p=>editable.Contains(p.NodeId)?p with{X=Math.Clamp(p.X+dx,-10000,10000),Y=Math.Clamp(p.Y+dy,-10000,10000)}:p).ToArray()}).Freeze(source.Nodes);
    }
}
