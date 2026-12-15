using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.Views;
public partial class PhotoGradePageView
{
    private void AddLinearGraphControls(StackPanel panel, Window window, ReferenceColorWorkspaceViewModel vm)
    {
        var spaces=new[]{LinearGraphV8.Romm,LinearGraphV8.Ap1,LinearGraphV8.SRgb};
        var choice=new ComboBox{Name="LinearGraphSpace", ItemsSource=spaces.Select(ReferenceColorWorkspaceViewModel.LinearSpaceName),SelectedIndex=0,Margin=new(0,6,0,6)};
        var create=new Button{Name="CreateLinearGraphVariant",Content="从原片新建 PV8 线性变体",Padding=new(8),IsDefault=true};
        var block=new StackPanel{Margin=new(12)};
        block.Children.Add(new TextBlock{Text="线性节点 · 工作空间",FontSize=15,FontWeight=FontWeights.SemiBold});
        block.Children.Add(choice);
        block.Children.Add(new TextBlock{Text="保留构图与相机白平衡，从原片开始调色。支持 Bayer RAW 和不透明 RGB 照片。原有变体及客户确认记录保持不变。",TextWrapping=TextWrapping.Wrap,Margin=new(0,0,0,10)});
        block.Children.Add(create);
        create.Click+=async (_,_)=>
        {
            if(choice.SelectedIndex<0) return;
            panel.IsEnabled=false;
            try
            {
                if(await vm.CreateLinearGraphVariantAsync(spaces[choice.SelectedIndex]) && window.IsVisible)
                {
                    r53ParameterTab="基础"; EditModes.SelectedIndex=0;OpenR53Panel();ApplyR53Layout();window.Close();
                }
            }
            finally { panel.IsEnabled=true; }
        };
        panel.Children.Add(new Border{BorderBrush=new SolidColorBrush(Color.FromRgb(65,111,101)),BorderThickness=new(1),CornerRadius=new(5),Child=block,Margin=new(0,12,0,8)});
    }

    // A keyboard-accessible alternative to dragging small port targets. Only explicit fan-out graphs can
    // replace an incoming edge without disconnecting the chosen source from its other consumers.
    private void ConnectGraphInput(object sender,RoutedEventArgs args)
    {
        if(model?.Editor is not {HasProfessionalRouting:true,ReadOnlyTarget:false,SelectedAdjustmentNode:{IsLocked:false} selected} editor) return;
        var graph=editor.GraphView;
        var menu=new ContextMenu{PlacementTarget=(Button)sender,Placement=PlacementMode.Bottom};
        void Fill(ItemCollection items,string port)
        {
            var current=graph.Edges.SingleOrDefault(e=>e.To==selected.Id&&e.Input==port);
            void Add(Guid from,string label)
            {
                var item=new MenuItem{Header=label,IsChecked=current?.From==from};
                var next=graph.Connect(from,selected.Id,port);
                try { next.Freeze(editor.AdjustmentNodes); }
                catch(System.IO.InvalidDataException){return;} // a downstream node would create a cycle
                item.IsEnabled=current?.From!=from && !editor.AdjustmentNodes.Any(n=>n.IsLocked && (n.Id==from || n.Id==current?.From));
                item.Click+=(_,_)=>
                {
                    if(ReferenceEquals(model?.Editor,editor) && ReferenceEquals(editor.GraphView,graph) && editor.SelectedAdjustmentNode?.Id==selected.Id)
                        editor.CommitGraph(next);
                };
                items.Add(item);
            }
            Add(StudioNodeGraph.Source,"源图");
            int i=0;
            foreach(var node in editor.AdjustmentNodes)
            {
                i++; if(node.Id!=selected.Id) Add(node.Id,$"{i:00}  {node.Name}");
            }
        }
        if(selected.Type==ColorStudioNodeType.GraphMix)
        {
            foreach(var (label,port) in new[]{("底图","base"),("图层","layer")})
            {
                var sub=new MenuItem{Header=label};Fill(sub.Items,port);menu.Items.Add(sub);
            }
        }
        else Fill(menu.Items,"rgb");
        menu.IsOpen=true;
    }

    private void ShowLinearRange()
    {
        if(model?.Editor is not {IsLinearGraph:true,SelectedAdjustmentNode:{IsLocked:false} n,ReadOnlyTarget:false} editor)return;
        var panel=new StackPanel{Margin=new(18)};
        var dialog=new Window{Title="范围限定 · "+n.Name,Owner=Window.GetWindow(this),Content=panel,Width=420,
            SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize};
        var values=new Dictionary<string,double>();
        void Toggle(string key,string label)
        {
            bool on=n.NumericParameters.GetValueOrDefault(key)>0;
            var control=new CheckBox{Content=label,IsChecked=on,Margin=new(0,10,0,6),Name=key};
            values[key]=on?1:0;control.Click+=(_,_)=>values[key]=control.IsChecked==true?1:0;
            panel.Children.Add(control);
        }
        void Range(string key,string caption,double defaultValue,double max,double tick)
        {
            var label=new TextBlock{Text=caption,Width=84,VerticalAlignment=VerticalAlignment.Center};
            var amount=new TextBlock{Width=55,TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
            var slider=new Slider{Name=key,Minimum=0,Maximum=max,TickFrequency=tick,IsSnapToTickEnabled=true,
                SmallChange=tick,LargeChange=tick*5,Value=n.NumericParameters.GetValueOrDefault(key,defaultValue)};
            void Update(){values[key]=slider.Value;amount.Text=slider.Value.ToString("0.##");}
            Update(); slider.ValueChanged+=(_,_)=>Update();
            var row=new DockPanel{Margin=new(0,4,0,4)}; DockPanel.SetDock(amount,Dock.Right);
            row.Children.Add(label);row.Children.Add(amount);row.Children.Add(slider);panel.Children.Add(row);
        }
        Toggle("keyHueOn","按色相限定 · 近中性色自动减弱");
        Range("keyHue","中心色相 °",0,360,1);Range("keyRadius","左右范围 °",30,180,1);Range("keySoft","边界柔化 °",10,180,1);
        Toggle("keyYOn","按线性亮度限定 · 1 为参考白");
        Range("keyLow","下界",0,4,.01);Range("keyHigh","上界",1,4,.01);Range("keyFeather","边界柔化",.05,1,.01);
        var message=new TextBlock{Text="两种范围与该节点的笔刷蒙版取交集。",Margin=new(0,10,0,10)};
        panel.Children.Add(message);
        var buttons=new UniformGrid{Columns=2};var cancel=new Button{Content="取消",IsCancel=true};
        var apply=new Button{Content="应用到此节点",Name="ApplyLinearRange",IsDefault=true,Margin=new(8,0,0,0)};
        apply.Click+=(_,_)=>{if(values["keyLow"]>values["keyHigh"])message.Text="亮度下界应小于或等于上界。";
            else if(editor.SetLinearRange(n.Id,values))dialog.DialogResult=true;else message.Text="节点已变化或被锁定，未应用。";};
        buttons.Children.Add(cancel); buttons.Children.Add(apply);panel.Children.Add(buttons);dialog.ShowDialog();
    }
}
