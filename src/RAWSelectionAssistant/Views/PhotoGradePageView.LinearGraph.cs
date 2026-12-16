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
        if(model?.Editor is not {IsLinearGraph:true,SelectedAdjustmentNode:{IsLocked:false} node,ReadOnlyTarget:false})return;
        ShowLinearQualifierDialog(node);
    }
}
