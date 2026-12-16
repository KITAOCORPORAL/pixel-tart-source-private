using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
namespace RAWSelectionAssistant.Views;

/// <summary>Production graph surface; edges are the persisted renderer route, never decorative list connectors.</summary>
public sealed partial class StudioNodeGraphView:FrameworkElement
{
    private readonly TetherReferenceModeViewModel editor;
    private Point pan=new(8,12),start,initial,screen;private double zoom=1;
    private Guid? moving,wire;private bool panning,moved,wireFromOutput;private TextBox? rename;
    private StudioNodeGraph before=null!;
    public event Action? LayoutChanged;
    public event Action<Guid?>? NodePreviewRequested;
    public Func<Guid,ImageSource?>? Thumbnail{get;set;}
    public Func<Guid,ImageSource?>? MaskThumbnail{get;set;}
    public Func<DevelopedStageProjection?>? DevelopedStage{get;set;}
    public Func<ImageSource?>? DevelopedThumbnail{get;set;}
    public event Action<DevelopedStageProjection>? StageSelected;
    private bool stageSelected;private DevelopedStageProjection? stageCache;private string? stageError;
    internal void RefreshDevelopedStage(){stageSelected=false;try{stageCache=DevelopedStage?.Invoke();stageError=null;}catch(Exception e)when(e is InvalidDataException or ArgumentException or NotSupportedException){stageCache=null;stageError="显影配方不可用："+e.Message;}InvalidateVisual();}
    private Rect StageRect()=>new(12,50,164,136);
    internal DevelopedStageProjection? Stage=>stageCache;
    internal bool SelectStageAt(Point world){if(Stage is not{} stage||!StageRect().Contains(world))return false;stageSelected=true;StageSelected?.Invoke(stage);InvalidateVisual();return true;}
    public double Zoom=>zoom;public Point Pan=>pan;
    public StudioNodeGraphView(TetherReferenceModeViewModel value)
    {
        editor=value;Focusable=true;ClipToBounds=true;MinHeight=24;
        ToolTip="Ctrl+单击多选 · Shift+拖空白框选 · 中键/空白平移 · 滚轮缩放 · Ctrl+C/V复制粘贴子图 · Del删除";
        System.ComponentModel.PropertyChangedEventManager.AddHandler(editor,(_,e)=>{if(e.PropertyName is nameof(editor.AdjustmentStack) or nameof(editor.SelectedAdjustmentNode)){PruneSelection();InvalidateVisual();}},string.Empty);
        MouseDown+=Down;MouseMove+=Move;MouseUp+=Up;MouseWheel+=Wheel;KeyDown+=Keys;
        LostMouseCapture+=(_,_)=>{moving=null;wire=null;panning=false;boxSelecting=false;dragGraph=null;InvalidateVisual();};
    }
    public void Restore(Point p,double z)
    {
        if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||!double.IsFinite(z))return;
        pan=p;zoom=Math.Clamp(z,.25,2);InvalidateVisual();
    }
    internal void ZoomAt(Point screenPoint,int direction)
    {
        if(!double.IsFinite(screenPoint.X)||!double.IsFinite(screenPoint.Y)||direction==0)return;
        // Pan includes the entire world, including the read-only developed-stage lane.
        var world=RawWorld(screenPoint);
        zoom=Math.Clamp(zoom*(direction>0?1.12:1/1.12),.25,2);
        pan=new(screenPoint.X-world.X*zoom,screenPoint.Y-world.Y*zoom);
        LayoutChanged?.Invoke();InvalidateVisual();
    }
    public void Fit()
    {
        if(Stage is not null){zoom=Math.Clamp(Math.Min(Math.Max(1,ActualWidth)/920,Math.Max(1,ActualHeight)/210),.5,1.4);pan=new(8,8);LayoutChanged?.Invoke();InvalidateVisual();return;}
        var ps=editor.GraphView.Positions;if(ps.Count==0)return;
        var l=ps.Min(p=>p.X)-20;var t=ps.Min(p=>p.Y)-20;var w=ps.Max(p=>p.X)+(Stage is null?140:344)-l;var h=ps.Max(p=>p.Y)+108-t;
        zoom=Math.Clamp(Math.Min(Math.Max(1,ActualWidth)/w,Math.Max(1,ActualHeight)/h),.25,1.4);pan=new(-l*zoom,-t*zoom);LayoutChanged?.Invoke();InvalidateVisual();
    }
    private Point RawWorld(Point p)=>new((p.X-pan.X)/zoom,(p.Y-pan.Y)/zoom);
 private Point World(Point p){var w=RawWorld(p);return Stage is not null?new Point(w.X-208,w.Y):w;}
    private StudioGraphPosition? Hit(Point w)=>editor.GraphView.Positions.LastOrDefault(p=>new Rect(p.X,p.Y,132,88).Contains(w));
    private Point Port(StudioGraphPosition p,bool output,string input="rgb")=>new(p.X+(output?132:0),p.Y+(input=="base"?23:input=="layer"?49:36));
    private bool IsMix(Guid id)=>editor.AdjustmentNodes.Any(n=>n.Id==id&&n.Type==ColorStudioNodeType.GraphMix);
    private IEnumerable<string> InputPorts(Guid id)=>IsMix(id)?new[]{"base","layer"}:new[]{"rgb"};
    private string wireInput="rgb";
    private static Brush Color(string s)=>(Brush)new BrushConverter().ConvertFromString(s)!;
    private static void Text(DrawingContext d,string text,Point p,double size=11,Brush? brush=null)=>d.DrawText(new FormattedText(text,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,new Typeface("Microsoft YaHei UI"),size,brush??Brushes.Gainsboro,1){MaxTextWidth=121,Trimming=TextTrimming.CharacterEllipsis},p);
    // Node cards keep the 132 x 88 hit rectangle. Reserve the top right for strength
    // and the lock so the name can be trimmed without losing the blend or percentage.
    internal static FormattedText CardLabel(string value,double width,double pixelsPerDip) =>
        new(value,CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,
            new Typeface("Microsoft YaHei UI"),10,Brushes.Gainsboro,pixelsPerDip)
        {
            MaxTextWidth=width,MaxLineCount=1,Trimming=TextTrimming.CharacterEllipsis
        };
    protected override void OnRender(DrawingContext d)
    {
        base.OnRender(d);d.DrawRectangle(Color("#17171A"),null,new Rect(RenderSize));d.PushTransform(new MatrixTransform(zoom,0,0,zoom,pan.X,pan.Y));
        if(Stage is{} committed){DrawCommittedStage(d,committed);d.Pop();return;}
        var graph=dragGraph??editor.GraphView;var by=graph.Positions.ToDictionary(p=>p.NodeId);
        foreach(var e in graph.Edges){var a=Port(by[e.From],true);var b=Port(by[e.To],false,e.Input);DrawEdge(d,a,b,Color("#6E9B91"));}
        if(wire is{} id)DrawEdge(d,wireFromOutput?Port(by[id],true):World(screen),wireFromOutput?World(screen):Port(by[id],false,wireInput),Brushes.White);
        var dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
        int index=0;
        foreach(var p in graph.Positions)
        {
            var n=editor.AdjustmentNodes.FirstOrDefault(n=>n.Id==p.NodeId);bool selected=selectedIds.Contains(p.NodeId)||editor.SelectedAdjustmentNode?.Id==p.NodeId;
            d.PushOpacity(n?.Enabled==false?.45:1);d.DrawRoundedRectangle(Color("#25272A"),new Pen(selected?Brushes.White:Color("#6E9B91"),selected?2:1),new Rect(p.X,p.Y,132,88),3,3);
            string[] labelColors=["#6E9B91","#9CC4BA","#4A766C","#B5D3CC","#3E5F58","#7FA89F"];
            d.DrawRectangle(Color(labelColors[n?.GraphLabel??0]),null,new Rect(p.X+1,p.Y+1,130,3));
            var type=p.NodeId==StudioNodeGraph.Source?"输入":p.NodeId==StudioNodeGraph.Output?"输出":n?.Type==ColorStudioNodeType.GraphMix?"⊕ 混合":"◐ 调色";
            Text(d,type+(n is null?"":" · "+(++index).ToString("00")),new(p.X+6,p.Y+6),10,Color("#9CC4BA"));
            if(n is not null)
            {
                var area=new Rect(p.X+7,p.Y+25,n.LocalMask is null?116:82,40);var thumb=Thumbnail?.Invoke(n.Id);
                d.DrawRectangle(Color("#111214"),null,area);if(thumb is not null)DrawImageFit(d,thumb,area);else Text(d,"等待实际输出",new(area.X+4,area.Y+12),9,Color("#777D7B"));
                if(n.LocalMask is not null){var maskArea=new Rect(p.X+94,p.Y+25,30,40);d.DrawRectangle(Brushes.Black,new Pen(Color("#7FA89F"),.7),maskArea);var mask=MaskThumbnail?.Invoke(n.Id);if(mask is not null)DrawImageFit(d,mask,maskArea);}
                var blend=n.Blend switch{StudioLayerBlend.Normal=>"正常",StudioLayerBlend.Multiply=>"正片叠底",StudioLayerBlend.Screen=>"滤色",StudioLayerBlend.Darken=>"变暗",StudioLayerBlend.Lighten=>"变亮",_=>n.Blend.ToString()};
                var strength=CardLabel(n.Opacity.ToString("P0"),45,dpi);
                d.DrawText(strength,new(p.X+111-strength.Width,p.Y+6));
                if(n.IsLocked)Text(d,"▣",new(p.X+116,p.Y+7),9,Brushes.White);
                var mode=CardLabel(blend,56,dpi);
                d.DrawText(CardLabel(n.Name,116-mode.Width,dpi),new(p.X+6,p.Y+69));
                d.DrawText(mode,new(p.X+126-mode.Width,p.Y+69));
            }
            else Text(d,type,new(p.X+12,p.Y+37),12);
            if(p.NodeId!=StudioNodeGraph.Source)foreach(var port in InputPorts(p.NodeId)){d.DrawEllipse(Color("#9CC4BA"),new Pen(Color("#17171A"),1),Port(p,false,port),4,4);if(port!="rgb")Text(d,port=="base"?"底":"层",new(p.X+5,p.Y+(port=="base"?13:39)),8);}
            if(p.NodeId!=StudioNodeGraph.Output)d.DrawEllipse(Color("#9CC4BA"),new Pen(Color("#17171A"),1),Port(p,true),4,4);
            d.Pop();
        }
        if(boxSelecting)d.DrawRectangle(new SolidColorBrush(System.Windows.Media.Color.FromArgb(35,156,196,186)),new Pen(Color("#9CC4BA"),1/zoom),new Rect(World(start),World(screen)));
        if(stageError is not null)Text(d,stageError,new(8,8),11,Brushes.OrangeRed);
        d.Pop();
    }
    private void DrawCommittedStage(DrawingContext d,DevelopedStageProjection stage)
    {
        // Independent read-only execution lane, never edges/ports in the editable graph.
        var outline=new Pen(Color("#767A7D"),1){DashStyle=DashStyles.Dash};d.DrawRoundedRectangle(Color("#1D1F22"),outline,new Rect(8,26,174,166),5,5);Text(d,"显影流程 · 只读",new(16,30),11,Color("#A6A6AB"));
        string[] labels=["冻结输入","即时胶片响应","照片窗口调整","纸框与成品"];
        for(int i=0;i<4;i++){var rect=new Rect(18,54+i*32,154,24);d.DrawRoundedRectangle(Color("#333638"),new Pen(stageSelected?Color("#929B9C"):Color("#606568"),.7),rect,10,10);Text(d,labels[i],new(rect.X+9,rect.Y+4),11,Color("#C0C3C3"));if(i<3)d.DrawLine(new Pen(Color("#767A7D"),.6),new(95,rect.Bottom),new(95,rect.Bottom+8));}
        // Editable photo-window nodes remain a separate lane and retain their actual data.
        d.PushTransform(new TranslateTransform(208,0));var graph=editor.GraphView;var by=graph.Positions.ToDictionary(p=>p.NodeId);foreach(var edge in graph.Edges)DrawEdge(d,Port(by[edge.From],true),Port(by[edge.To],false,edge.Input),Color("#6E9B91"));foreach(var position in graph.Positions){var node=editor.AdjustmentNodes.FirstOrDefault(n=>n.Id==position.NodeId);d.DrawRoundedRectangle(Color("#2E4440"),new Pen(Color("#6E9B91"),1),new Rect(position.X,position.Y,132,88),3,3);Text(d,node?.Name??(position.NodeId==StudioNodeGraph.Source?"输入":"输出"),new(position.X+7,position.Y+12),11);if(position.NodeId!=StudioNodeGraph.Source)foreach(var port in InputPorts(position.NodeId))d.DrawEllipse(Color("#9CC4BA"),null,Port(position,false,port),4,4);if(position.NodeId!=StudioNodeGraph.Output)d.DrawEllipse(Color("#9CC4BA"),null,Port(position,true),4,4);}d.Pop();
    }
    private static void DrawImageFit(DrawingContext d,ImageSource image,Rect box)
    {double ratio=image.Width/Math.Max(1,image.Height);double w=Math.Min(box.Width,box.Height*ratio),h=w/ratio;d.DrawImage(image,new Rect(box.X+(box.Width-w)/2,box.Y+(box.Height-h)/2,w,h));}
    private static void DrawEdge(DrawingContext d,Point a,Point b,Brush brush)
    {
        var g=new StreamGeometry();using(var c=g.Open()){c.BeginFigure(a,false,false);double bend=Math.Max(30,Math.Abs(b.X-a.X)*.45);c.BezierTo(new(a.X+bend,a.Y),new(b.X-bend,b.Y),b,true,false);}g.Freeze();d.DrawGeometry(null,new Pen(brush,1.5),g);
    }
    private StudioGraphEdge? EdgeAt(Point p,Guid? exclude=null)
    {
        var graph=editor.GraphView;var by=graph.Positions.ToDictionary(p=>p.NodeId);
        foreach(var e in graph.Edges.Where(e=>e.From!=exclude&&e.To!=exclude))
        {
            var a=Port(by[e.From],true);var b=Port(by[e.To],false,e.Input);double bend=Math.Max(30,Math.Abs(b.X-a.X)*.45);
            for(int i=0;i<=30;i++){double t=i/30d,u=1-t;var q=new Point(u*u*u*a.X+3*u*u*t*(a.X+bend)+3*u*t*t*(b.X-bend)+t*t*t*b.X,u*u*u*a.Y+3*u*u*t*a.Y+3*u*t*t*b.Y+t*t*t*b.Y);if((p-q).Length<10/zoom)return e;}
        }return null;
    }
    private void Down(object sender,MouseButtonEventArgs e)
    {
        Focus();var w=World(e.GetPosition(this));if(stageError is not null){e.Handled=true;return;}if(Stage is not null&&SelectStageAt(RawWorld(e.GetPosition(this)))){e.Handled=true;return;}stageSelected=false;var graph=editor.GraphView;var hit=Hit(w);
        if(e.ChangedButton==MouseButton.Right){if(hit is not null&&!selectedIds.Contains(hit.NodeId))SelectNode(hit.NodeId,false);OpenMenu(e.GetPosition(this),EdgeAt(w));e.Handled=true;return;}
        if(e.ChangedButton!=MouseButton.Left&&e.ChangedButton!=MouseButton.Middle)return;
        before=graph;start=e.GetPosition(this);moved=false;
        if(e.ChangedButton==MouseButton.Left&&hit is null&&(Keyboard.Modifiers&ModifierKeys.Shift)!=0){boxSelecting=true;screen=start;if((Keyboard.Modifiers&ModifierKeys.Control)==0)selectedIds.Clear();CaptureMouse();e.Handled=true;InvalidateVisual();return;}
        foreach(var p in graph.Positions)
        {
            if(p.NodeId!=StudioNodeGraph.Output&&(Port(p,true)-w).Length<9/zoom){wire=p.NodeId;wireFromOutput=true;screen=start;CaptureMouse();e.Handled=true;return;}
            if(p.NodeId!=StudioNodeGraph.Source)foreach(var port in InputPorts(p.NodeId))if((Port(p,false,port)-w).Length<9/zoom){wire=p.NodeId;wireInput=port;wireFromOutput=false;screen=start;CaptureMouse();e.Handled=true;return;}
        }
        if(hit is not null&&e.ChangedButton==MouseButton.Left){if((Keyboard.Modifiers&ModifierKeys.Control)!=0){SelectNode(hit.NodeId,true);e.Handled=true;return;}if(!selectedIds.Contains(hit.NodeId))SelectNode(hit.NodeId,false);else editor.SelectedAdjustmentNode=editor.AdjustmentNodes.FirstOrDefault(n=>n.Id==hit.NodeId);if(selectedIds.Count<=1&&TryOpenMaskAt(w)){e.Handled=true;return;}if(editor.SelectedAdjustmentNode?.IsLocked!=true){moving=hit.NodeId;initial=new(hit.X,hit.Y);}}
        else{panning=true;initial=pan;}
        CaptureMouse();InvalidateVisual();e.Handled=true;
    }
    private StudioNodeGraph? dragGraph;
    private void Move(object sender,MouseEventArgs e)
    {
        screen=e.GetPosition(this);if(!IsMouseCaptured)return;var delta=screen-start;moved|=delta.Length>3;
        if(boxSelecting){InvalidateVisual();}
        else if(panning){pan=initial+delta;InvalidateVisual();}
        else if(moving is{} id&&moved){dragGraph=StudioGraphSelection.Move(editor.AdjustmentStack with{Graph=before},selectedIds.Count>0?selectedIds:[id],delta.X/zoom,delta.Y/zoom);}
        InvalidateVisual();
    }
    private void Up(object sender,MouseButtonEventArgs e)
    {
        if(!IsMouseCaptured)return;
        if(boxSelecting){SelectBox(new Rect(World(start),World(e.GetPosition(this))),true);}
        else if(wire is{} id)
        {
            var w=World(e.GetPosition(this));
            if(wireFromOutput){foreach(var target in editor.GraphView.Positions.Where(p=>p.NodeId!=id&&p.NodeId!=StudioNodeGraph.Source))foreach(var port in InputPorts(target.NodeId))if((Port(target,false,port)-w).Length<12/zoom){editor.CommitGraph(before.Connect(id,target.NodeId,port));goto Connected;}}
            else{var target=editor.GraphView.Positions.FirstOrDefault(p=>p.NodeId!=id&&p.NodeId!=StudioNodeGraph.Output&&(Port(p,true)-w).Length<12/zoom);if(target is not null)editor.CommitGraph(before.Connect(target.NodeId,id,wireInput));}
            Connected:;

        }
        else if(moving is{} node&&moved&&dragGraph is{} changed)
        {
            var edge=IsMix(node)||selectedIds.Count>1?null:EdgeAt(World(e.GetPosition(this)),node);if(edge is not null)try{changed=changed.Insert(node,edge);}catch(System.IO.InvalidDataException){edge=null;}editor.CommitGraph(changed,edge is not null);
        }
        else if(panning)LayoutChanged?.Invoke();
        moving=null;wire=null;panning=false;boxSelecting=false;dragGraph=null;ReleaseMouseCapture();InvalidateVisual();e.Handled=true;
    }
    private void Wheel(object sender,MouseWheelEventArgs e){ZoomAt(e.GetPosition(this),e.Delta);e.Handled=true;}
    private void Keys(object sender,KeyEventArgs e)
    {
        if(Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase or PasswordBox)return;
        if(stageSelected||stageError is not null){e.Handled=true;return;}
        if(e.Key==Key.Escape){NodePreviewRequested?.Invoke(null);e.Handled=true;return;}
        if(e.Key==Key.P&&Keyboard.Modifiers==ModifierKeys.None){NodePreviewRequested?.Invoke(editor.SelectedAdjustmentNode?.Id);e.Handled=true;return;}
        if(HandleSelectionKey(e.Key,Keyboard.Modifiers)){e.Handled=true;return;}

        if(Keyboard.Modifiers==ModifierKeys.Alt&&e.SystemKey==Key.O){ToolTip="外部反向蒙版节点尚未实现";e.Handled=true;return;}
        if(Keyboard.Modifiers==ModifierKeys.Alt&&e.SystemKey==Key.S){editor.AddGraphSerialNode("BasicTone");e.Handled=true;return;}
        if(Keyboard.Modifiers==ModifierKeys.Alt&&e.SystemKey is Key.P or Key.L)
        { if(e.SystemKey==Key.L)editor.AddLayerGraphBranch();else editor.AddParallelGraphBranch();e.Handled=true;return; }
        if(Keyboard.Modifiers==ModifierKeys.None&&e.Key==Key.F2){Rename();e.Handled=true;}
        else if(Keyboard.Modifiers==ModifierKeys.None&&e.Key==Key.Delete){DeleteSelectedNodes();e.Handled=true;}
        else if(Keyboard.Modifiers==ModifierKeys.Control&&e.Key==Key.D){editor.ToggleAdjustmentNodeCommand.Execute(null);e.Handled=true;}
    }
    public void ExecuteGraphKey(Key key,ModifierKeys modifiers)
    {if(Stage is not null||stageSelected||stageError is not null)return;if(HandleSelectionKey(key,modifiers))return;if(key==Key.F2)Rename();else if(key==Key.Delete)DeleteSelectedNodes();else if(key==Key.D&&modifiers==ModifierKeys.Control)editor.ToggleAdjustmentNodeCommand.Execute(null);}
    public void Rename()
    {
        if(editor.SelectedAdjustmentNode is not{IsLocked:false} node||Parent is not Panel host)return;
        var dialog=new TextBox{Text=node.Name,Width=190,Height=28,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(12),ToolTip="Enter保存；Esc取消"};host.Children.Add(dialog);Panel.SetZIndex(dialog,99);rename=dialog;
        void Close(){host.Children.Remove(dialog);rename=null;Focus();}
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){editor.SelectedNodeName=dialog.Text;Close();e.Handled=true;}else if(e.Key==Key.Escape){Close();e.Handled=true;}};dialog.LostKeyboardFocus+=(_,_)=>{if(rename==dialog)Close();};dialog.Focus();dialog.SelectAll();
    }
    private void OpenMenu(Point p,StudioGraphEdge? edge)
    {
        var menu=new ContextMenu();void Add(string title,Action run,bool enabled=true,string? why=null){var i=new MenuItem{Header=title,IsEnabled=enabled,ToolTip=why};i.Click+=(_,_)=>run();menu.Items.Add(i);}
        var addNode=new MenuItem{Header="添加节点"};foreach(var (group,items) in NodeLibrary){var category=new MenuItem{Header=group};foreach(var (name,id) in items){var item=new MenuItem{Header=name,IsEnabled=Available(id)};item.ToolTip=LibraryHint(name,id);item.Click+=(_,_)=>ExecuteLibraryItem(id);category.Items.Add(item);}addNode.Items.Add(category);}menu.Items.Add(addNode);
        Add("临时查看本节点输出  P",()=>NodePreviewRequested?.Invoke(editor.SelectedAdjustmentNode?.Id),editor.SelectedAdjustmentNode is not null);Add("恢复最终画面  Esc",()=>NodePreviewRequested?.Invoke(null));
        Add("自动排列节点",()=>editor.AutoArrangeGraph());
        Add("添加串行节点 · 基础",()=>editor.AddGraphSerialNode("BasicTone"));
        Add("添加并行节点",()=>editor.AddParallelGraphBranch(),editor.SelectedNodeEditable);
        var fanIn=new MenuItem{Header="多路等权并行",IsEnabled=editor.SelectedNodeEditable};
        foreach(int count in Enumerable.Range(3,6))
        {
            var item=new MenuItem {Header=$"{count} 路",IsEnabled=editor.AdjustmentNodes.Count+2*(count-1)<=64};
            item.Click+=(_,_)=>editor.AddParallelInputs(count);fanIn.Items.Add(item);
        }
        menu.Items.Add(fanIn);
        Add("添加图层混合节点",()=>editor.AddLayerGraphBranch(),editor.SelectedNodeEditable);Add("添加外部节点",()=>{},false,"外部反向蒙版节点尚未实现");menu.Items.Add(new Separator());
        Add("启用 / 旁路  Ctrl+D",()=>editor.ToggleAdjustmentNodeCommand.Execute(null),editor.SelectedAdjustmentNode is not null);
        Add("复制选中子图  Ctrl+C",CopySelectedNodes,selectedIds.Count>0);Add("粘贴子图  Ctrl+V",()=>PasteSelectedNodes());Add("重置本节点",editor.ResetGraphNode,editor.SelectedNodeEditable);Add("复制本节点参数",editor.CopyGraphSettings,editor.SelectedAdjustmentNode is not null);Add("粘贴本节点参数",editor.PasteGraphSettings,editor.SelectedNodeEditable);
        Add("重命名  F2",Rename,editor.SelectedNodeEditable);Add("复制节点",()=>editor.DuplicateGraphNode(),editor.SelectedNodeEditable);
        Add("锁定 / 解除锁定",()=>editor.SelectedNodeLocked=!editor.SelectedNodeLocked,editor.SelectedAdjustmentNode is{SystemLocked:false});
        Add("编辑画笔蒙版",()=>RequestMask?.Invoke(),editor.SelectedNodeEditable);Add("反相蒙版",editor.InvertLocalMask,editor.SelectedNodeEditable);Add("AI 主体 / 天空 / 皮肤",()=>{},false,"未接生产分割模型");
        if(edge is not null)Add("断开此连线 · 输出失连时保留原图",()=>editor.CommitGraph(editor.GraphView.Disconnect(edge)));
        var labels=new MenuItem{Header="节点颜色标签"};foreach(int label in Enumerable.Range(0,6)){var item=new MenuItem{Header="● 标签 "+(label+1),Foreground=Color(new[]{"#6E9B91","#9CC4BA","#4A766C","#B5D3CC","#3E5F58","#7FA89F"}[label])};item.Click+=(_,_)=>editor.SetGraphLabel(label);labels.Items.Add(item);}menu.Items.Add(labels);
        Add("删除选中节点  Del",()=>DeleteSelectedNodes(),selectedIds.Count>0);menu.PlacementTarget=this;menu.IsOpen=true;
    }
    internal bool TryOpenMaskAt(Point world)
    {
        var hit=Hit(world);if(hit is null)return false;
        var node=editor.AdjustmentNodes.FirstOrDefault(n=>n.Id==hit.NodeId);
        if(node?.LocalMask is null||!new Rect(hit.X+94,hit.Y+25,30,40).Contains(world))return false;
        editor.SelectedAdjustmentNode=node;
        if(!node.IsLocked&&editor.SelectedNodeEditable)RequestMask?.Invoke();
        else ToolTip="节点已锁定，不能编辑蒙版";
        return true;
    }
    private static readonly (string Group,(string Name,string Id)[] Items)[] NodeLibrary = new[]{("◐ 调色",new[]{("基础 / 曝光","BasicTone"),("白平衡","WhiteBalance"),("RGB 曲线","Curve"),("色轮","ColorBalance"),("取样颜色编辑（旧版）","ColorRange"),("色阶","Levels"),("肤色","SkinTone"),("细节","Details")}), ("▦ 透明图层",new[]{("画笔 / 修复 / 仿制","disabled:尚未接透明图层引擎")}), ("■ 填充",new[]{("纯色 / 渐变","disabled:填充节点尚未准入")}), ("⊕ 混合",new[]{("并行 / 图层混合","parallel"),("三路等权并行","parallel3"),("叠加上层","layer")}), ("◌ 外部",new[]{("反向蒙版","disabled:尚未实现")}), ("▣ 即时胶片",new[]{("显影结果","disabled:请在即时胶片页显影，保留系统锁定配方")})};
    private bool Available(string id)=>!id.StartsWith("disabled:",StringComparison.Ordinal) &&
        (!editor.IsLinearGraph || id is "BasicTone" or "WhiteBalance" or "Curve" or "parallel" or "parallel3" or "layer");
    private string LibraryHint(string name,string id)=>id.StartsWith("disabled:",StringComparison.Ordinal)?id[9..]:
        Available(id)?name:"此工具尚未适配所选线性工作空间";
    private void ExecuteLibraryItem(string id){if(id.StartsWith("disabled:"))return;if(id=="parallel")editor.AddParallelGraphBranch();else if(id=="parallel3")editor.AddParallelInputs(3);else if(id=="layer")editor.AddLayerGraphBranch();else editor.AddGraphSerialNode(id);}
    public event Action? RequestMask;
    public void OpenLibrary(FrameworkElement anchor)
    {
        var menu=new ContextMenu{PlacementTarget=anchor,StaysOpen=true};var panel=new StackPanel{Width=242};var search=new TextBox{Margin=new Thickness(4),ToolTip="搜索节点"};panel.Children.Add(search);var list=new StackPanel();panel.Children.Add(list);
        void Populate(){list.Children.Clear();foreach(var (group,items) in NodeLibrary){var matched=items.Where(x=>(group+x.Item1).Contains(search.Text,StringComparison.CurrentCultureIgnoreCase)).ToArray();if(matched.Length==0)continue;list.Children.Add(new TextBlock{Text=group,Foreground=Color("#9CC4BA"),Margin=new Thickness(6)});foreach(var (name,id) in matched){var b=new Button{Content=name,IsEnabled=Available(id),ToolTip=LibraryHint(name,id),HorizontalContentAlignment=HorizontalAlignment.Left};b.Click+=(_,_)=>{ExecuteLibraryItem(id);menu.IsOpen=false;};list.Children.Add(b);}}}
        search.TextChanged+=(_,_)=>Populate();Populate();menu.Items.Add(new MenuItem{Header=panel,StaysOpenOnClick=true});menu.IsOpen=true;search.Focus();
    }
}
