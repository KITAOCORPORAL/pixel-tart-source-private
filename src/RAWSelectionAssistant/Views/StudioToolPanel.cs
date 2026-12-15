using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Data;
using System.Windows.Markup;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.Views;

/// <summary>Editors of the Core parameter contract. Values always live in the editor's adjustment stack.</summary>
public sealed class StudioToolPanel : StackPanel
{
    private const string CompactTemplate = """
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Expander">
         <StackPanel><Grid MinHeight="25"><Grid.ColumnDefinitions><ColumnDefinition Width="20"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
          <ToggleButton IsChecked="{Binding IsExpanded,RelativeSource={RelativeSource TemplatedParent},Mode=TwoWay}" Background="Transparent" BorderThickness="0" FocusVisualStyle="{DynamicResource PixelTart.Focus}">
           <ToggleButton.Template><ControlTemplate TargetType="ToggleButton"><Border x:Name="Surface" Background="Transparent"><Path x:Name="Arrow" Data="M0,0 L4,4 0,8" Stroke="{DynamicResource TextSecondaryBrush}" StrokeThickness="1.5" Width="8" Height="8" VerticalAlignment="Center" HorizontalAlignment="Center" RenderTransformOrigin=".5,.5"/></Border><ControlTemplate.Triggers><Trigger Property="IsChecked" Value="True"><Setter TargetName="Arrow" Property="RenderTransform"><Setter.Value><RotateTransform Angle="90"/></Setter.Value></Setter></Trigger><Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Surface" Property="Background" Value="{DynamicResource SurfaceHoverBrush}"/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template>
          </ToggleButton><ContentPresenter Grid.Column="1" ContentSource="Header" VerticalAlignment="Center"/>
         </Grid><ContentPresenter x:Name="Body" ContentSource="Content" Visibility="Collapsed"/></StackPanel>
         <ControlTemplate.Triggers><Trigger Property="IsExpanded" Value="True"><Setter TargetName="Body" Property="Visibility" Value="Visible"/></Trigger><Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".45"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
        """;
    public static readonly DependencyProperty NodeTypesProperty = DependencyProperty.Register(nameof(NodeTypes), typeof(string), typeof(StudioToolPanel), new PropertyMetadata("", Rebuild));
    public string NodeTypes { get => (string)GetValue(NodeTypesProperty); set => SetValue(NodeTypesProperty, value); }
    public static readonly DependencyProperty CompactRowsProperty=DependencyProperty.Register(nameof(CompactRows),typeof(bool),typeof(StudioToolPanel),new PropertyMetadata(false,Rebuild));
    public bool CompactRows {get=>(bool)GetValue(CompactRowsProperty);set=>SetValue(CompactRowsProperty,value);}
    public static readonly DependencyProperty ParameterKeysProperty=DependencyProperty.Register(nameof(ParameterKeys),typeof(string),typeof(StudioToolPanel),new PropertyMetadata("",Rebuild));
    public string ParameterKeys {get=>(string)GetValue(ParameterKeysProperty);set=>SetValue(ParameterKeysProperty,value);}
    private TetherReferenceModeViewModel? _editor;
    private bool _refreshing;
    private readonly List<(ColorStudioToolParameter Parameter, Slider Slider, StudioNumericEditor Number)> _fields = [];
    private readonly List<(ColorStudioNodeType Type, CheckBox Toggle)> _toggles = [];
    private readonly Dictionary<string, bool> _expanded = [];
    private readonly List<FrameworkElement> _graphics = [];
    public StudioToolPanel()
    {
        DataContextChanged += (_, _) => BindEditor();
        Loaded += (_, _) => BindEditor();
        Unloaded += (_, _) => { if (_editor is not null) PropertyChangedEventManager.RemoveHandler(_editor,Changed,string.Empty); _editor = null; };
    }
    private void BindEditor()
    {
        var editor = (DataContext as ReferenceColorWorkspaceViewModel)?.Editor ?? DataContext as TetherReferenceModeViewModel;
        if (ReferenceEquals(editor, _editor)) return;
        if (_editor is not null) PropertyChangedEventManager.RemoveHandler(_editor,Changed,string.Empty);
        _editor = editor;
        if (_editor is not null) PropertyChangedEventManager.AddHandler(_editor,Changed,string.Empty);
        Build();
    }
    private static void Rebuild(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((StudioToolPanel)d).Build();
    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TetherReferenceModeViewModel.EditTargetIdentity))
            foreach (var field in _fields) field.Number.RestoreCommitted();
        if (e.PropertyName is nameof(TetherReferenceModeViewModel.AdjustmentStack) or nameof(TetherReferenceModeViewModel.SelectedAdjustmentNode) or nameof(TetherReferenceModeViewModel.LinearDocumentEditing)) Refresh();
    }
    private void Build()
    {
        Children.Clear(); _fields.Clear(); _toggles.Clear(); _graphics.Clear();
        if(CompactRows&&NodeTypes=="ColorBalance"&&string.IsNullOrEmpty(ParameterKeys)){BuildCompactColorWheels();Refresh();return;}
        foreach (var id in NodeTypes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (!Enum.TryParse<ColorStudioNodeType>(id, out var type)) continue;
            var heading = new DockPanel { MinHeight = 25, LastChildFill = true };
            var enabled = new CheckBox { IsChecked = true, VerticalAlignment = VerticalAlignment.Center };
            Text(enabled, ContentControl.ContentProperty, TetherReferenceModeViewModel.ToolName(type));
            enabled.Checked += (_, _) => { if (!_refreshing) _editor?.SetToolEnabled(type, true); };
            enabled.Unchecked += (_, _) => { if (!_refreshing) _editor?.SetToolEnabled(type, false); };
            _toggles.Add((type, enabled));
            var nodeBody = new StackPanel();
            if (type == ColorStudioNodeType.SkinTone)
            {
                var sample = new Button { Content = "从照片取样肤色目标", Margin = new Thickness(2, 2, 2, 4),
                    ToolTip = "读取当前肤色节点之前的 sRGB 颜色，设置范围中心与目标。三轴均匀度保持不变。" };
                System.Windows.Automation.AutomationProperties.SetAutomationId(sample, "SampleSkinToneTarget");
                sample.Click += (_, _) =>
                {
                    if (_editor is { ReadOnlyTarget: false, LinearDocumentEditing: false,
                        SelectedAdjustmentNode: { Type: ColorStudioNodeType.SkinTone, IsLocked: false } })
                        _editor.StartSamplingCommand.Execute("肤色目标");
                };
                sample.SetBinding(IsEnabledProperty, new Binding("SelectedNodeEditable") { Source = _editor });
                nodeBody.Children.Add(sample);
            }
            var nodeSection = Section(type.ToString(), heading, nodeBody, true); Children.Add(nodeSection);
            var parameters = ColorStudioToolCatalog.GetParameters(type).Where(p=>string.IsNullOrEmpty(ParameterKeys)||ParameterKeys.Split(',').Contains(p.Key));
            if(CompactRows&&!string.IsNullOrEmpty(ParameterKeys)) parameters=parameters.OrderBy(p=>Array.IndexOf(ParameterKeys.Split(','),p.Key));
            var groups = parameters.GroupBy(p => p.Group).ToArray();
            foreach (var group in groups)
            {
                var body = new StackPanel { Margin = new Thickness(2, 1, 2, CompactRows?0:3) };
                if (type == ColorStudioNodeType.ColorBalance)
                {
                    var wheel = new StudioColorBalanceWheel(() => _editor, group.Single(p => p.Key.EndsWith("_hue")), group.Single(p => p.Key.EndsWith("_amount")));
                    body.Children.Add(wheel); _graphics.Add(wheel);
                }
                if (type == ColorStudioNodeType.Levels)
                {
                    var channel = group.First().Key.Split('_')[0];
                    var graph = new StudioLevelsGraph(() => _editor, channel);
                    body.Children.Add(graph); _graphics.Add(graph);
                }
                var reset = new Button { Height = 24, MinHeight = 24, HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(6, 0, 0, 0), Focusable = true };
                reset.Content = new System.Windows.Shapes.Path { Data = Geometry.Parse("M 7,4 L 3,8 L 7,12 M 3,8 L 12,8 C 19,8 19,17 12,17"),
                    StrokeThickness = 1.5, Width = 18, Height = 18, Stretch = Stretch.Uniform };
                ((System.Windows.Shapes.Path)reset.Content).SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "TextSecondaryBrush");
                Text(reset, ToolTipProperty, "复位本组");
                Text(reset, System.Windows.Automation.AutomationProperties.NameProperty, "复位本组");
                reset.SetResourceReference(StyleProperty, "PixelTart.Button.Ghost");
                reset.Click += (_, _) => _editor?.ResetToolGroup(type, group.Key);
                DockPanel.SetDock(reset, Dock.Right);
                if (groups.Length == 1) { heading.Children.Add(reset); nodeBody.Children.Add(body); }
                else
                {
                    var groupHeader = new DockPanel { MinHeight = 25, LastChildFill = true }; groupHeader.Children.Add(reset);
                    var title = new TextBlock { VerticalAlignment = VerticalAlignment.Center }; Text(title, TextBlock.TextProperty, group.Key); groupHeader.Children.Add(title);
                    nodeBody.Children.Add(Section(type + ":" + group.Key, groupHeader, body, type is ColorStudioNodeType.BasicTone));
                }
                foreach (var parameter in group)
                {
                    var row = new DockPanel { Margin = new Thickness(0, 1, 0, 0) };
                    var number = new StudioNumericEditor(
                        () => _editor?.ToolValue(parameter) ?? parameter.DefaultValue,
                        value => _editor?.SetToolParameter(parameter, value), parameter.Minimum, parameter.Maximum, () => _editor?.EditTargetIdentity)
                        { Width = 68, Height = 25, MinHeight = 25, Padding = new Thickness(4, 1, 4, 1), TextAlignment = TextAlignment.Right, Tag = parameter.Key };
                    Text(number, ToolTipProperty, "Enter 保存，Esc 取消", $"{parameter.Minimum}–{parameter.Maximum} {parameter.Unit} · {{0}}");
                    Text(number, System.Windows.Automation.AutomationProperties.NameProperty, parameter.Label);
                    DockPanel.SetDock(number, Dock.Right); row.Children.Add(number);
                    var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
                    Text(label, TextBlock.TextProperty, parameter.Label, "{0}" + (parameter.Unit.Length > 0 ? " · " + parameter.Unit : "")); row.Children.Add(label);
                    body.Children.Add(row);
                    var slider = new Slider { Minimum = parameter.Minimum, Maximum = parameter.Maximum, SmallChange = parameter.Step, LargeChange = parameter.Step * 10, Value = parameter.DefaultValue, Margin = new Thickness(0, 0, 0, 1), IsMoveToPointEnabled = true };
                    slider.SetResourceReference(StyleProperty, "PixelTart.Slider");
                    if (type == ColorStudioNodeType.WhiteBalance)
                    {
                        var gradient = new LinearGradientBrush();
                        gradient.StartPoint = new Point(0, .5); gradient.EndPoint = new Point(1, .5);
                        gradient.GradientStops.Add(new GradientStop(parameter.Key == "temperature" ? Color.FromRgb(66, 123, 218) : Color.FromRgb(74, 168, 92), 0));
                        gradient.GradientStops.Add(new GradientStop(Color.FromRgb(143, 147, 144), .5));
                        gradient.GradientStops.Add(new GradientStop(parameter.Key == "temperature" ? Color.FromRgb(231, 163, 66) : Color.FromRgb(201, 92, 168), 1));
                        gradient.Freeze(); slider.Background = gradient;
                        slider.Template = (ControlTemplate)XamlReader.Parse("""
                            <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
                             <Grid Height="28"><Border Height="6" Background="{TemplateBinding Background}" CornerRadius="3"/>
                              <Track x:Name="PART_Track" VerticalAlignment="Center"><Track.DecreaseRepeatButton><RepeatButton Command="{x:Static Slider.DecreaseLarge}" Opacity="0"/></Track.DecreaseRepeatButton>
                               <Track.Thumb><Thumb Width="14" Height="20"><Thumb.Template><ControlTemplate TargetType="Thumb"><Border Background="{DynamicResource ControlThumbBrush}" BorderBrush="{DynamicResource TextPrimaryBrush}" BorderThickness="1" CornerRadius="3"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                               <Track.IncreaseRepeatButton><RepeatButton Command="{x:Static Slider.IncreaseLarge}" Opacity="0"/></Track.IncreaseRepeatButton></Track>
                             </Grid><ControlTemplate.Triggers><Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value=".45"/></Trigger></ControlTemplate.Triggers>
                            </ControlTemplate>
                            """);
                    }
                    slider.Tag = parameter.Key; Text(slider, System.Windows.Automation.AutomationProperties.NameProperty, parameter.Label);
                    const string clippingTip = "按住 Alt 查看 sRGB 输出裁切（通道达到输出端点时着色）";
                    var exposureDragEnabled = CompactRows && type == ColorStudioNodeType.BasicTone && parameter.Key == "exposure";
                    // Every continuous tool drag uses one history transaction and the
                    // existing serial interactive pump; discrete edits keep their debounce.
                    {
                        if (exposureDragEnabled) slider.ToolTip = clippingTip;
                        TetherReferenceModeViewModel? dragEditor = null;
                        slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) =>
                        {
                            if (_editor is { } editor && editor.BeginExposureDrag()) dragEditor = editor;
                        }), true);
                        void FinishExposureDrag()
                        {
                            dragEditor?.EndExposureDrag();
                            dragEditor = null;
                        }
                        slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => FinishExposureDrag()), true);
                        slider.Unloaded += (_, _) => FinishExposureDrag();
                    }
                    slider.ValueChanged += (_, _) =>
                    {
                        if (_refreshing) return;
                        try { _editor?.SetToolParameter(parameter, slider.Value); slider.ToolTip = exposureDragEnabled ? clippingTip : null; }
                        catch (ArgumentException error) { slider.ToolTip = error.Message; Refresh(); }
                    };
                    slider.MouseDoubleClick += (_, e) => { _editor?.SetToolParameter(parameter, parameter.DefaultValue); e.Handled = true; };
                    body.Children.Add(slider); _fields.Add((parameter, slider, number));
                }
            }
            heading.Children.Add(enabled);
        }
        if(CompactRows)MakeCompact();
        Refresh();
    }
    private void BuildCompactColorWheels()
    {
        var parameters=ColorStudioToolCatalog.GetParameters(ColorStudioNodeType.ColorBalance).ToArray();
        var grid=new UniformGrid{Columns=2,Margin=new Thickness(0,2,0,0)};
        foreach(var (key,label) in new[]{("shadows","暗部"),("midtones","中间调"),("highlights","高光"),("master","偏移")})
        {
            var hue=parameters.Single(p=>p.Key==key+"_hue");var amount=parameters.Single(p=>p.Key==key+"_amount");
            var cell=new StackPanel{Margin=new Thickness(3,2,3,3),MinWidth=112};
            var title=new DockPanel();var reset=new Button{Content="复位",Height=22,MinHeight=0,Padding=new Thickness(3,0,3,0),ToolTip="复位"+label};System.Windows.Automation.AutomationProperties.SetName(reset,"复位"+label+"色轮");reset.Click+=(_,_)=>_editor?.ResetToolGroup(ColorStudioNodeType.ColorBalance,hue.Group);DockPanel.SetDock(reset,Dock.Right);title.Children.Add(reset);title.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center});cell.Children.Add(title);
            var wheel=new StudioColorBalanceWheel(()=>_editor,hue,amount){Height=112,Margin=new Thickness(0,2,0,2)};wheel.SetBinding(IsEnabledProperty,new Binding("Editor.SelectedNodeEditable"));reset.SetBinding(IsEnabledProperty,new Binding("Editor.SelectedNodeEditable"));System.Windows.Automation.AutomationProperties.SetName(wheel,label+"色轮");cell.Children.Add(wheel);_graphics.Add(wheel);
            foreach(var parameter in new[]{hue,amount})
            {
                var line=new DockPanel{Height=24};var labelText=new TextBlock{Text=parameter.Label,Width=38,VerticalAlignment=VerticalAlignment.Center};line.Children.Add(labelText);
                var number=new StudioNumericEditor(()=>_editor?.ToolValue(parameter)??parameter.DefaultValue,value=>_editor?.SetToolParameter(parameter,value),parameter.Minimum,parameter.Maximum,()=>_editor?.EditTargetIdentity){Width=58,Height=23,MinHeight=0,TextAlignment=TextAlignment.Right,Padding=new Thickness(3,0,3,0),Foreground=Brushes.Gainsboro,Background=new SolidColorBrush(Color.FromRgb(38,40,41)),BorderThickness=new Thickness(1),BorderBrush=Brushes.DimGray};number.Style=new Style(typeof(TextBox));System.Windows.Automation.AutomationProperties.SetName(number,label+parameter.Label);line.Children.Add(number);cell.Children.Add(line);
                var proxy=new Slider{Minimum=parameter.Minimum,Maximum=parameter.Maximum};_fields.Add((parameter,proxy,number));
            }
            grid.Children.Add(cell);
        }
        Children.Add(grid);
    }
    private void MakeCompact()
    {
        // Presentation-only dense rows; continue using the existing slider/number callbacks.
        foreach(var field in _fields)
        {
            if(field.Slider.Parent is not Panel body||field.Number.Parent is not DockPanel row)continue;
            var label=row.Children.OfType<TextBlock>().FirstOrDefault();if(label is null)continue;
            int index=body.Children.IndexOf(row);body.Children.Remove(field.Slider);body.Children.Remove(row);
            row.Children.Remove(field.Number);row.Children.Remove(label);
            System.Windows.Automation.AutomationProperties.SetAutomationId(field.Number,"CompactStudioValue-"+field.Parameter.NodeType+"-"+field.Parameter.Key);
            System.Windows.Automation.AutomationProperties.SetAutomationId(field.Slider,"CompactStudioSlider-"+field.Parameter.NodeType+"-"+field.Parameter.Key);
            var line=new Grid{Height=22,Margin=new Thickness(0)};
            line.ColumnDefinitions.Add(new(){Width=new GridLength(87)});line.ColumnDefinitions.Add(new());line.ColumnDefinitions.Add(new(){Width=new GridLength(44)});
            label.FontSize=11;label.Text=label.Text.Split(" · ")[0];label.TextWrapping=TextWrapping.NoWrap;line.Children.Add(label);
            if(TryFindResource(typeof(Slider))is Style compactSlider){field.Slider.ClearValue(StyleProperty);field.Slider.Style=compactSlider;}
            field.Slider.Height=20;field.Slider.Margin=new Thickness(5,0,5,0);Grid.SetColumn(field.Slider,1);line.Children.Add(field.Slider);
            field.Number.ClearValue(StyleProperty);field.Number.Style=new Style(typeof(TextBox));field.Number.Background=Brushes.Transparent;field.Number.BorderThickness=new Thickness(0);field.Number.Foreground=new SolidColorBrush(Color.FromRgb(215,215,220));field.Number.TextAlignment=TextAlignment.Right;
            field.Number.Height=20;field.Number.MinHeight=20;field.Number.Width=42;field.Number.FontSize=10;field.Number.Padding=new Thickness(2,0,2,0);Grid.SetColumn(field.Number,2);line.Children.Add(field.Number);
            body.Children.Insert(Math.Min(index,body.Children.Count),line);
        }
        if(Children.OfType<Expander>().FirstOrDefault() is{} outer&&outer.Content is Panel content)
        {var elements=content.Children.Cast<UIElement>().ToArray();content.Children.Clear();Children.Remove(outer);foreach(var item in elements)
          {
            if(item is Expander group&&group.Content is Panel body)
            {var rows=body.Children.Cast<UIElement>().ToArray();body.Children.Clear();foreach(var row in rows)Children.Add(row);}
            else Children.Add(item);
          }}
    }
    private Expander Section(string id, object header, object content, bool expanded)
    {
        var section = new Expander { Header = header, Content = content, Tag = id, IsExpanded = _expanded.GetValueOrDefault(id, expanded), Margin = new Thickness(0, 2, 0, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        section.SetResourceReference(StyleProperty, "PixelTart.Section");
        section.Template = (ControlTemplate)XamlReader.Parse(CompactTemplate);
        if (header is FrameworkElement headerElement) headerElement.MouseLeftButtonDown += (_, e) =>
        {
            for (var current = e.OriginalSource as DependencyObject; current is not null && !ReferenceEquals(current, headerElement); current = VisualTreeHelper.GetParent(current))
                if (current is ButtonBase) return;
            section.IsExpanded = !section.IsExpanded; e.Handled = true;
        };
        section.Expanded += (_, e) => { if (ReferenceEquals(e.OriginalSource, section)) _expanded[id] = true; };
        section.Collapsed += (_, e) => { if (ReferenceEquals(e.OriginalSource, section)) _expanded[id] = false; };
        return section;
    }
    internal static void Text(FrameworkElement element, DependencyProperty property, string key, string? format = null) =>
        element.SetBinding(property, new Binding("[" + key + "]") { Source = StudioLocalizationService.Current, StringFormat = format });
    private void Refresh()
    {
        _refreshing = true;
        try
        {
            foreach (var field in _fields)
            {
                var value = _editor?.ToolValue(field.Parameter) ?? field.Parameter.DefaultValue;
                field.Slider.Value = value;
                field.Number.RefreshCommitted();
                bool supported=_editor?.LinearDocumentEditing!=true||(field.Parameter.NodeType==ColorStudioNodeType.WhiteBalance&&(field.Parameter.Key is "temperature" or "tint"))||(field.Parameter.NodeType==ColorStudioNodeType.BasicTone&&(field.Parameter.Key is "exposure" or "contrast" or "highlights" or "shadows" || _editor.IsLinearGraph && field.Parameter.Key is "whites" or "blacks" or "saturation"));field.Slider.IsEnabled=supported&&_editor?.ReadOnlyTarget!=true&&_editor?.ToolNode(field.Parameter.NodeType)?.IsLocked!=true;field.Number.IsEnabled=field.Slider.IsEnabled;if(!supported){field.Slider.ToolTip="此工作域暂不支持此项";field.Number.ToolTip="此工作域暂不支持此项";}else if(_editor?.LinearDocumentEditing==true&&field.Parameter.NodeType==ColorStudioNodeType.WhiteBalance){field.Slider.ToolTip="按当前工作空间白点做相对调整。相机白平衡在 RAW 基础白平衡中设置。";}
            }
            foreach (var (type, toggle) in _toggles) toggle.IsChecked = _editor?.ToolNode(type)?.Enabled != false;
            foreach (var graphic in _graphics) graphic.InvalidateVisual();
        }
        finally { _refreshing = false; }
    }
}
