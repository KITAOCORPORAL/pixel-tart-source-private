using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.ViewModels;
using RAWSelectionAssistant.Services;

namespace RAWSelectionAssistant.Views;

public sealed class StudioCurveEditor : StackPanel
{
    private readonly CurveSurface _surface;
    internal bool CancelPointerGesture() => _surface.CancelPointerGesture();
    public static readonly DependencyProperty CompactProperty=DependencyProperty.Register(nameof(Compact),typeof(bool),typeof(StudioCurveEditor),new PropertyMetadata(false,(d,e)=>((StudioCurveEditor)d).SetCompact((bool)e.NewValue)));
    public bool Compact{get=>(bool)GetValue(CompactProperty);set=>SetValue(CompactProperty,value);}
    private void SetCompact(bool value)
    {
        _surface.Height=value?265:235;
        _surface.Compact=value;
        Children[0].Visibility=value?Visibility.Collapsed:Visibility.Visible;
        _compactChannels.Visibility=value?Visibility.Visible:Visibility.Collapsed;
        foreach(var child in Children.OfType<FrameworkElement>().Skip(3))child.Visibility=value?Visibility.Collapsed:Visibility.Visible;
    }
    private readonly StackPanel _compactChannels=new(){Orientation=Orientation.Horizontal,Visibility=Visibility.Collapsed,Margin=new Thickness(0,1,0,1)};
    public StudioCurveEditor()
    {
        var channels = new ComboBox { ItemsSource = new[] { "RGB", "R", "G", "B" }, SelectedIndex = 0, Margin = new Thickness(0, 6, 0, 6) };
        Children.Add(channels);
        foreach(var (label,channel) in new[]{("RGB","rgb"),("红","r"),("绿","g"),("蓝","b"),("亮度","y")})
        {
            var button=new Button{Content=label,FontSize=10,Padding=new Thickness(5,0,5,0),Height=22};
            button.Tag=channel;
            button.Click+=(_,_)=>channels.SelectedIndex=channel switch {"r"=>1,"g"=>2,"b"=>3,"y"=>4,_=>0};
            _compactChannels.Children.Add(button);
        }
        Children.Add(_compactChannels); _surface = new CurveSurface { Height = 235, Margin = new Thickness(0) }; Children.Add(_surface);
        void ShowChannel()
        {
            _surface.Channel = channels.SelectedIndex switch {1=>"r",2=>"g",3=>"b",4=>"y",_=>"rgb"};
            foreach(var item in _compactChannels.Children.OfType<Button>())
                item.FontWeight=Equals(item.Tag,_surface.Channel)?FontWeights.Bold:FontWeights.Normal;
        }
        channels.SelectionChanged+=(_,_)=>ShowChannel();
        _surface.DomainChanged=linear=>
        {
            int selected=channels.SelectedIndex;
            channels.ItemsSource=linear?new[]{"RGB","R","G","B","亮度 Y"}:new[]{"RGB","R","G","B"};
            channels.SelectedIndex=selected>=0 && selected<channels.Items.Count?selected:0;
            ((Button)_compactChannels.Children[4]).Visibility=linear?Visibility.Visible:Visibility.Collapsed;
            _surface.ToolTip=linear?"PV8 · 平方根坐标。金线为 18% 中灰，中心为 1，右上角为 4。亮度 Y 等量调整三个通道。":null;
            ShowChannel();
        };
        _surface.DomainChanged(false);
        var actions = new WrapPanel();
        var reset = new Button { Margin = new Thickness(0, 5, 5, 5) }; StudioToolPanel.Text(reset, ContentControl.ContentProperty, "复位通道");
        reset.Click += (_, _) => _surface.Reset(); actions.Children.Add(reset);
        var remove = new Button { Margin = new Thickness(0, 5, 0, 5) }; StudioToolPanel.Text(remove, ContentControl.ContentProperty, "删除选中点");
        remove.Click += (_, _) => _surface.DeletePoint(); actions.Children.Add(remove); Children.Add(actions);
        var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 5, 0, 5) };
        StudioToolPanel.Text(hint, TextBlock.TextProperty, "点击增加控制点；拖动调整。Delete 删除内点，Esc 取消本次拖动。端点固定在 0 / 1 输入位置。"); Children.Add(hint);
    }
    private sealed class CurveSurface : FrameworkElement
    {
        private TetherReferenceModeViewModel? _editor;
        public bool Compact {get;set;}
        public Action<bool>? DomainChanged {get;set;}
        private bool _linear;
        private void UpdateDomain()
        {
            bool linear=_editor?.IsLinearGraph==true;
            if (_linear==linear) return;
            _linear=linear; _selected=-1; DomainChanged?.Invoke(linear);
        }
        private string _channel = "rgb";
        private int _selected = -1;
        private IReadOnlyList<ColorStudioToolProcessor.CurvePoint>? _before;
        public string Channel { get => _channel; set { _channel = value; _selected = -1; InvalidateVisual(); } }
        public CurveSurface()
        {
            Focusable = true; ClipToBounds = true;
            Loaded += (_, _) => { Attach(); PropertyChangedEventManager.AddHandler(StudioLocalizationService.Current, LanguageChanged, nameof(StudioLocalizationService.Language)); }; DataContextChanged += (_, _) => Attach();
            Unloaded += (_, _) => { if (_editor is not null) PropertyChangedEventManager.RemoveHandler(_editor,Changed,string.Empty); _editor = null; PropertyChangedEventManager.RemoveHandler(StudioLocalizationService.Current, LanguageChanged, nameof(StudioLocalizationService.Language)); };
            MouseLeftButtonDown += Down; MouseMove += Move; MouseLeftButtonUp += (_, _) => Finish();
            LostMouseCapture += (_, _) => { _editor?.CommitEditTransaction(); _before = null; };
            KeyDown += (_, e) => { if (e.Key == Key.Delete) { DeletePoint(); e.Handled = true; } else if (e.Key == Key.Escape && CancelPointerGesture()) e.Handled = true; };
        }
        internal bool CancelPointerGesture()
        {
            if (_before is null) return false;
            _editor?.CancelEditTransaction(); _before = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            InvalidateVisual(); return true;
        }
        private void LanguageChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();
        private void Attach()
        {
            var next = (DataContext as ReferenceColorWorkspaceViewModel)?.Editor;
            if (ReferenceEquals(next, _editor)) return;
            if (_editor is not null) PropertyChangedEventManager.RemoveHandler(_editor,Changed,string.Empty);
            _editor = next; if (_editor is not null) PropertyChangedEventManager.AddHandler(_editor,Changed,string.Empty); UpdateDomain(); InvalidateVisual();
        }
        private void Changed(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName is nameof(TetherReferenceModeViewModel.AdjustmentStack) or nameof(TetherReferenceModeViewModel.SelectedAdjustmentNode)) { UpdateDomain(); InvalidateVisual(); } }
        private IReadOnlyList<ColorStudioToolProcessor.CurvePoint> Points => ColorStudioToolProcessor.ReadCurve(_editor?.ToolNode(ColorStudioNodeType.Curve) ?? new(Guid.NewGuid(), ColorStudioNodeType.Curve, "曲线"), Channel);
        private Rect Plot => Compact ? new(1,1,Math.Max(1,ActualWidth-2),Math.Max(1,ActualHeight-2)) : new(20, 10, Math.Max(1, ActualWidth - 30), Math.Max(1,ActualHeight-34));
        private Point Screen(ColorStudioToolProcessor.CurvePoint p) => new(Plot.Left + p.X * Plot.Width, Plot.Bottom - p.Y * Plot.Height);
        private ColorStudioToolProcessor.CurvePoint Curve(Point p) => new(Math.Clamp((p.X - Plot.Left) / Plot.Width, 0, 1), Math.Clamp((Plot.Bottom - p.Y) / Plot.Height, 0, 1));
        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(new SolidColorBrush(Compact?Color.FromRgb(17,17,19):Color.FromRgb(18,22,24)), null, new Rect(RenderSize));
            var pen = new Pen(new SolidColorBrush(Color.FromRgb(53, 59, 63)), 1);
            for (var i = 0; i <= 4; i++) { var t = i / 4d; dc.DrawLine(pen, Screen(new(t, 0)), Screen(new(t, 1))); dc.DrawLine(pen, Screen(new(0, t)), Screen(new(1, t))); }
            if (_linear)
            {
                var gray=LinearCurveV1.MiddleGrayPosition;
                dc.DrawLine(new Pen(Brushes.DarkGoldenrod,1),Screen(new(gray,0)),Screen(new(gray,1)));
                dc.DrawLine(new Pen(Brushes.SlateGray,1),Screen(new(LinearCurveV1.WhitePosition,0)),Screen(new(LinearCurveV1.WhitePosition,1)));
            }
            var points = Points; var geometry = new StreamGeometry();
            using (var g = geometry.Open()) { g.BeginFigure(Screen(new(0, ColorStudioToolProcessor.EvaluateCurve(points, 0))), false, false); for (var i = 1; i <= 256; i++) { var x = i / 256d; g.LineTo(Screen(new(x, ColorStudioToolProcessor.EvaluateCurve(points, x))), true, false); } }
            var brush = Channel switch { "r" => Brushes.Coral, "g" => Brushes.LightGreen, "b" => Brushes.DodgerBlue, _ => Compact?Brushes.LightGray:Brushes.Turquoise };
            dc.DrawGeometry(null, new Pen(brush, Compact?1:2), geometry);
            for (var i = 0; i < points.Count; i++) dc.DrawEllipse(i == _selected ? Brushes.White : brush, new Pen(Brushes.Black, 1), Screen(points[i]), Compact?2:4, Compact?2:4);
            var text = StudioLocalizationService.Current;
            var label = _selected >= 0 && _selected < points.Count ? $"{text["输入"]} {points[_selected].X:0.###} → {text["输出"]} {points[_selected].Y:0.###}" : $"0                                   {text["输入"]} 1";
            if (_linear) label = _selected>=0 && _selected<points.Count
                ? $"Y/RGB  {4*points[_selected].X*points[_selected].X:0.###} → {4*points[_selected].Y*points[_selected].Y:0.###}"
                : "PV8    0       18%       1                  4";
            if (_linear && Compact && _selected>=0 && _selected<points.Count)
                dc.DrawText(new FormattedText(label,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),11,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip),new Point(6,5));
            if(!Compact)dc.DrawText(new FormattedText(label, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Brushes.LightGray, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(20, Plot.Bottom + 6));
        }
        private void Down(object sender, MouseButtonEventArgs e)
        {
            if (_editor is null) return;
            Focus(); var pos = e.GetPosition(this); if (!Plot.Contains(pos)) return;
            var list = Points.ToList(); _before = list.ToArray(); _editor.BeginEditTransaction();
            _selected = list.FindIndex(p => (Screen(p) - pos).Length < 9);
            if (_selected < 0)
            {
                if (list.Count >= 16) { _before = null; _editor.CommitEditTransaction(); return; }
                var p = Curve(pos); if (list.Any(x => Math.Abs(x.X - p.X) < .005)) { Finish(); return; }
                list.Add(p); list.Sort((a, b) => a.X.CompareTo(b.X)); _selected = list.IndexOf(p); _editor.SetCurvePoints(Channel, list);
            }
            CaptureMouse(); InvalidateVisual(); e.Handled = true;
        }
        private void Move(object sender, MouseEventArgs e)
        {
            if (!IsMouseCaptured || _selected < 0 || _editor is null) return;
            var list = Points.ToArray(); if (_selected >= list.Length) return;
            var p = Curve(e.GetPosition(this)); double x = _selected == 0 ? 0 : 1;
            if (_selected>0 && _selected<list.Length-1)
            {
                var left=list[_selected-1].X; var right=list[_selected+1].X;
                var margin=Math.Min(.001,(right-left)/2);
                x=right-left<=.002?(left+right)/2:Math.Clamp(p.X,left+margin,right-margin);
            }
            list[_selected] = new(x, p.Y); _editor.SetCurvePoints(Channel, list);
        }
        private void Finish() { _editor?.CommitEditTransaction(); _before = null; if (IsMouseCaptured) ReleaseMouseCapture(); }
        public void DeletePoint() { var points = Points; if (_selected <= 0 || _selected >= points.Count - 1) return; _editor?.SetCurvePoints(Channel, points.Where((_, i) => i != _selected).ToArray()); _selected = -1; InvalidateVisual(); }
        public void Reset() { _editor?.SetCurvePoints(Channel, new[] { new ColorStudioToolProcessor.CurvePoint(0, 0), new ColorStudioToolProcessor.CurvePoint(1, 1) }); _selected = -1; }
    }
}
