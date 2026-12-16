using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace RAWSelectionAssistant.Views;
public partial class PhotoGradePageView
{
    private long projectScrollRevision;
    private async void ProjectFilmstripScrolled(object sender,ScrollChangedEventArgs e)
    {
        var revision=++projectScrollRevision;
        await Task.Delay(100);
        if(revision!=projectScrollRevision||!IsVisible||model is null)return;
        var items=new List<RAWSelectionAssistant.ViewModels.ReferenceTargetItem>();
        foreach(var index in Enumerable.Range(0,PhotoStrip.Items.Count))
            if(PhotoStrip.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem container&&container.IsVisible&&
                container.DataContext is RAWSelectionAssistant.ViewModels.ReferenceTargetItem target)items.Add(target);
        model.RequestVisibleProjectThumbnails(items);
    }

    private void R53LayerAction(object sender,RoutedEventArgs e)
    {
        if(model is null||sender is not Button{DataContext:RAWSelectionAssistant.Core.Services.Projects.ColorAdjustmentStackNode node,Tag:string action})return;
        model.Editor.SelectedAdjustmentNode=node;
        if(action=="visibility")model.Editor.ToggleAdjustmentNodeCommand.Execute(null);
        else if(action=="lock")model.Editor.SelectedNodeLocked=!node.IsLocked;
        else{R53Brush(sender,e);OpenR53Panel();}
        e.Handled=true;
    }
    private bool r53CompactPanelOpen,r53WidePanelOpen=true,r53NodesCollapsed,r53FilmCollapsed;
    private string r53ParameterTab="基础";
    private System.Windows.Controls.Primitives.UniformGrid? r53ParameterTabs;
    private void R53ToggleNodes(object s,RoutedEventArgs e){r53NodesCollapsed=!r53NodesCollapsed;ApplyR53Layout();SaveR54GraphLayout();}
    private void R53ToggleFilmstrip(object s,RoutedEventArgs e){r53FilmCollapsed=!r53FilmCollapsed;ApplyR53Layout();}
    private void R53OpenFilmPanel(object s,RoutedEventArgs e){EditModes.SelectedIndex=1;OpenR53Panel();}
    private void R53OpenLayerPanel(object s,RoutedEventArgs e){EditModes.SelectedIndex=0;OpenR53Panel();}
    private void OpenR53Panel(){r53CompactPanelOpen=r53WidePanelOpen=true;ApplyR53Layout();}
    private void R53FileActions(object s,RoutedEventArgs e)
    {
        var menu=new ContextMenu{PlacementTarget=(UIElement)s};
        if (model is { } studio)
        {
            var imports = new MenuItem { Header="导入与项目管理" };
            var folder = new MenuItem { Header="从本地文件夹打开…" };
            folder.Click += async (_,_) => await studio.ImportFolderAsync(); imports.Items.Add(folder);
            if (Window.GetWindow(this)?.DataContext is RAWSelectionAssistant.ViewModels.MainViewModel main)
            {
                var back=new MenuItem{Header="返回来源模块（保留原项目）",IsEnabled=main.CanReturnFromStudio};
                back.Click+=(_,_)=>main.ReturnFromStudio(); imports.Items.Add(back);
                imports.Items.Add(new MenuItem { Header="返回素材库 / 选择照片", Command=main.NavigateCommand, CommandParameter="AssetLibrary" });
                var photos=new MenuItem{Header="浏览当前摄影项目的素材"}; photos.Click+=(_,_)=>main.ShowProjectPhotos(); imports.Items.Add(photos);
                imports.Items.Add(new MenuItem { Header="从当前归片索引打开", Command=main.EditIndexedProjectCommand });
                imports.Items.Add(new MenuItem { Header="项目目录与模板…", Command=main.ChooseProjectFolderCommand });
                var retry=new MenuItem{Header="重试登记所选成片",IsEnabled=!studio.IsExporting};
                retry.Click+=async (_,_)=> await studio.RegisterOutputsAsync(studio.SelectedTargets.ToArray()); imports.Items.Add(retry);
                var deliver=new MenuItem{Header="最近导出的所选成片 → 压缩与交付…"};
                deliver.Click+=async (_,_)=> await main.SendStudioOutputsAsync(); imports.Items.Add(deliver);
            }
            imports.Items.Add(new MenuItem{Header="重新定位当前原片（核对内容）…",Command=studio.RelocateTargetCommand});
            var confirmed = new MenuItem { Header="选择已同步的客户照片" };
            confirmed.Click += async (_,_)=> await studio.SelectConfirmedPhotosAsync(); imports.Items.Add(confirmed);
            imports.Items.Add(new MenuItem{Header="发送客户选片…",Command=studio.PrepareOnlineSelectionCommand});
            menu.Items.Add(imports);
        }
        menu.Items.Add(new MenuItem{Header="导入照片…",Command=model?.ChooseTargetCommand});
        menu.Items.Add(new MenuItem{Header="打开项目…",Command=model?.OpenSessionCommand});
        menu.Items.Add(new MenuItem{Header="保存项目 / 重试保存",Command=model?.SaveSessionCommand});
        var export=new MenuItem{Header="导出主变体…"};export.Click+=(_,_)=>OpenExport(s,e);menu.Items.Add(export);
        var customerExport = new MenuItem { Header = "导出客户所选照片", Command = model?.ExportCustomerSelectionCommand };
        System.Windows.Automation.AutomationProperties.SetAutomationId(customerExport, "PhotoExportCustomerSelection");
        menu.Items.Add(customerExport);
        var close=new MenuItem{Header="退出暗室"};close.Click+=(_,_)=>{if(Window.GetWindow(this)?.DataContext is RAWSelectionAssistant.ViewModels.MainViewModel host)host.NavigateCommand.Execute("Workbench");else Window.GetWindow(this)?.Close();};menu.Items.Add(close);menu.IsOpen=true;
    }
    private void R53WorkspaceMenu(object s,RoutedEventArgs e)
    {
        var menu=new ContextMenu{PlacementTarget=(UIElement)s};
        foreach(var (name,command) in new[]{("复制调整",model?.CopyAdjustmentsCommand as System.Windows.Input.ICommand),("粘贴调整",model?.ApplyAdjustmentsCommand),("同步到所选照片",model?.PhotoGradeSyncStepCommand)})menu.Items.Add(new MenuItem{Header=name,Command=command});
        void Add(string title,Action action){var item=new MenuItem{Header=title};item.Click+=(_,_)=>action();menu.Items.Add(item);}
        Add("前后对比方式",()=>CompareMenu(s,e));Add("直方图 / 示波器",()=>{R53ToggleScopes(s,e);OpenR53Panel();});Add("面板布局",()=>PanelMenu(s,e));var guides=new MenuItem{Header="参考线"};foreach(var (title,index) in new[]{("无",0),("三分线",1),("中心十字",2)}){var guide=new MenuItem{Header=title};guide.Click+=(_,_)=>GuideChoice.SelectedIndex=index;guides.Items.Add(guide);}menu.Items.Add(guides);
        Add("变体与历史",()=>{EditModes.SelectedIndex=4;OpenR53Panel();});Add("二到四变体同步对比",()=>R53MultiCompare(s,e));Add("灯箱观片（固定变体）",()=>OpenViewingTable(s,e));Add("风格与方案",()=>{EditModes.SelectedIndex=3;OpenR53Panel();});Add("所有现有调整工具",()=>{r53ParameterTab="全部";EditModes.SelectedIndex=0;OpenR53Panel();});Add("新建线性变体 · PV8…",()=>OpenColorManagement(s,e));Add("颜色管理…",()=>OpenColorManagement(s,e));Add("帮助与诊断",()=>{r53ParameterTab="全部";EditModes.SelectedIndex=0;OpenR53Panel();DiagnosticsSection.IsExpanded=true;DiagnosticsSection.BringIntoView();});menu.IsOpen=true;
    }
    private void ApplyR53ParameterHierarchy(bool professional,bool film)
    {
        if(AdjustmentScroll.Content is not StackPanel group||R53SimpleLayers is null)return;
        if(r53ParameterTabs is null){r53ParameterTabs=new System.Windows.Controls.Primitives.UniformGrid{Columns=6,Margin=new Thickness(2)};foreach(var name in new[]{"色轮","曲线","范围","扭曲","HSL","基础"}){var button=new Button{Content=name,MinWidth=24,ToolTip=name=="扭曲"?"色彩扭曲器尚未实现":name=="范围"?"HSL范围限定器尚未实现；旧取样颜色编辑在HSL页。":name=="HSL"?"已有取样颜色编辑；不是独立HSL限定器。":name+"参数",IsEnabled=name is not ("扭曲" or "范围")};button.Click+=(_,_)=>{if(name=="范围"){ShowLinearRange();return;}SelectClosureNodeTool(name);ApplyR53Layout();};r53ParameterTabs.Children.Add(button);}group.Children.Insert(Math.Min(1,group.Children.Count),r53ParameterTabs);}
        if(group.Children.IndexOf(R53SimpleLayers)!=0){group.Children.Remove(R53SimpleLayers);group.Children.Insert(0,R53SimpleLayers);}
        if(group.Children.IndexOf(r53ParameterTabs)!=1){group.Children.Remove(r53ParameterTabs);group.Children.Insert(1,r53ParameterTabs);}
        R53SimpleLayerList.Visibility=professional||model?.Editor.HasProfessionalRouting==true?Visibility.Collapsed:Visibility.Visible;
        UpdateR54ProfessionalGroup(professional);
        r53ParameterTabs.Visibility=!professional&&model?.Editor.HasProfessionalRouting==true?Visibility.Collapsed:Visibility.Visible;
        r53ParameterTabs.Columns=professional?6:3;foreach(var tab in r53ParameterTabs.Children.OfType<Button>())tab.Visibility=professional||tab.Content is "基础" or "曲线" or "HSL"?Visibility.Visible:Visibility.Collapsed;
        var rangeTab=r53ParameterTabs.Children.OfType<Button>().First(b=>Equals(b.Content,"范围"));
        rangeTab.IsEnabled=model?.Editor is {IsLinearGraph:true,ReadOnlyTarget:false,SelectedAdjustmentNode:{IsLocked:false}};
        rangeTab.ToolTip=rangeTab.IsEnabled?"为此节点设置色相、饱和、亮度的组合范围、羽化与反选":"在可编辑的 PV8 线性变体中选择一个节点";
        UpdateNodeToolNotice(group,professional);
        R53SimpleLayers.Header=professional?"所选节点":"图层";
        if(R53SimpleLayers.Content is StackPanel header)foreach(var commands in header.Children.OfType<WrapPanel>())commands.Visibility=professional?Visibility.Collapsed:(!professional&&model?.Editor.HasProfessionalRouting==true?Visibility.Collapsed:Visibility.Visible);
        foreach(var button in r53ParameterTabs.Children.OfType<Button>())button.Background=new SolidColorBrush(Equals(button.Content,r53ParameterTab)?Color.FromRgb(48,68,62):Color.FromRgb(29,29,32));
        foreach(var section in group.Children.OfType<Expander>())
        {
            if(ReferenceEquals(section,R53SimpleLayers))continue;
            if(!professional&&model?.Editor.HasProfessionalRouting==true){section.Visibility=Visibility.Collapsed;continue;}
            var tag=section.Tag as string??"";
            var basic=tag is "AdjustmentScroll.1" or "AdjustmentScroll.2" or "AdjustmentScroll.5" or "AdjustmentScroll.6";
            var show=r53ParameterTab=="全部"||(!professional?(r53ParameterTab=="曲线"?tag=="AdjustmentScroll.4":r53ParameterTab=="HSL"?tag=="AdjustmentScroll.ColorRange":basic):r53ParameterTab switch{"曲线"=>tag=="AdjustmentScroll.4","色轮"=>tag=="AdjustmentScroll.7","HSL" or "范围"=>tag=="AdjustmentScroll.ColorRange",_=>basic});
            if(professional&&r53ParameterTab!="全部")
            {
                var type=model?.Editor.SelectedAdjustmentNode?.Type;
                show=ToolMatchesSelection()&&(type switch
                {
                    RAWSelectionAssistant.Core.Services.Projects.ColorStudioNodeType.BasicTone=>tag is "AdjustmentScroll.1" or "AdjustmentScroll.2" or "AdjustmentScroll.6",
                    RAWSelectionAssistant.Core.Services.Projects.ColorStudioNodeType.WhiteBalance=>tag=="AdjustmentScroll.5",
                    RAWSelectionAssistant.Core.Services.Projects.ColorStudioNodeType.Curve=>tag=="AdjustmentScroll.4",
                    RAWSelectionAssistant.Core.Services.Projects.ColorStudioNodeType.ColorBalance=>tag=="AdjustmentScroll.7",
                    RAWSelectionAssistant.Core.Services.Projects.ColorStudioNodeType.Levels=>tag=="AdjustmentScroll.3",
                    RAWSelectionAssistant.Core.Services.Projects.ColorStudioNodeType.ColorRange=>tag=="AdjustmentScroll.ColorRange",
                    RAWSelectionAssistant.Core.Services.Projects.ColorStudioNodeType.Details=>tag is "AdjustmentScroll.9" or "AdjustmentScroll.10" or "AdjustmentScroll.11",
                    RAWSelectionAssistant.Core.Services.Projects.ColorStudioNodeType.SkinTone=>tag=="AdjustmentScroll.8",
                    _=>false
                });
            }
            section.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            if(show)section.IsExpanded=true;
            section.IsEnabled=model?.Editor.SelectedAdjustmentNode?.Type!=RAWSelectionAssistant.Core.Services.Projects.ColorStudioNodeType.GraphMix;
        }
        foreach(var button in group.Children.OfType<Button>())button.Visibility=r53ParameterTab=="全部"?Visibility.Visible:Visibility.Collapsed;
        if(PhotographerCurve is not null)PhotographerCurve.Compact=true;
    }
}
