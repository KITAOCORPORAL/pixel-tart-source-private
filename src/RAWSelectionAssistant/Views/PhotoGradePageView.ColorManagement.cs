using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
namespace RAWSelectionAssistant.Views;
public partial class PhotoGradePageView
{
 private void OpenColorManagement(object sender,RoutedEventArgs e)
 {
  if(model is null)return;var vm=model;var panel=new StackPanel{Margin=new Thickness(16)};var window=new Window{Title="颜色管理 · 显式新变体",Width=540,Height=570,Owner=Window.GetWindow(this),Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},DataContext=vm};
  var status=new TextBlock{TextWrapping=TextWrapping.Wrap};status.SetBinding(TextBlock.TextProperty,new Binding("ColorManagementStatus"));panel.Children.Add(status);
  panel.Children.Add(new TextBlock{Text="输入配置 → 线性工作空间 → 输出 ICC",Margin=new Thickness(0,12,0,8),ToolTip="PV8 支持线性影调、相对白平衡、范围限定及并行节点"});
  panel.Children.Add(new TextBlock{Text="输出目标（实际转换像素并嵌入ICC）"});var output=new ComboBox{ItemsSource=vm.RgbOutputSpaces};output.SetBinding(ComboBox.SelectedItemProperty,new Binding("ManagedOutputSpace"){Mode=BindingMode.TwoWay});panel.Children.Add(output);
  AddLinearGraphControls(panel,window,vm);
  async Task CreateRgb(bool assign=false,bool linear=false)
  {
   panel.IsEnabled=false;
   try { await vm.CreateManagedColorVariantAsync(assign,linear); }
   finally { panel.IsEnabled=true; }
  }
  panel.Children.Add(new TextBlock{Text="当前 RGB 照片 · 另建 ICC 变体",Margin=new Thickness(0,12,0,4)});
  var convert=new Button{Content="依嵌入 ICC 新建 sRGB 编辑变体"};
  convert.Click+=async(_,_)=>await CreateRgb();panel.Children.Add(convert);
  var wide=new Button{Content="依嵌入 ICC 新建线性 ProPhoto 变体",ToolTip="使用 V2 线性工具，保留原版本。"};
  wide.Click+=async(_,_)=>await CreateRgb(linear:true);panel.Children.Add(wide);
#if WHOLE_APP_DIAGNOSTIC
  if(Environment.GetEnvironmentVariable("KITAO_RAW_WIDE_OUTPUT_RESEARCH")=="1"){var rawWide=new Button{Content="RAW宽色域研究变体（保留前端截断）"};rawWide.Click+=async(_,_)=>{rawWide.IsEnabled=false;try{await vm.CreateRawWideOutputResearchAsync();}finally{rawWide.IsEnabled=true;}};panel.Children.Add(rawWide);}
  var newTone=new Button{Content="以新版线性工具另建变体",ToolTip="改善极端组合的灰阶单调性和相对白平衡方向；旧变体不改"};newTone.Click+=async(_,_)=>await vm.CreateToneV2VariantAsync();panel.Children.Add(newTone);
#endif
  var update=new Button{Content="转换到目标配置（当前颜色变体输出）"};update.Click+=(_,_)=>vm.SetManagedOutputProfile();panel.Children.Add(update);
  var manual=new StackPanel();
  var assign=new ComboBox{ItemsSource=vm.RgbOutputSpaces};
  assign.SetBinding(ComboBox.SelectedItemProperty,new Binding("AssignedInputSpace"){Mode=BindingMode.TwoWay});manual.Children.Add(assign);
  var go=new Button{Content="按所选输入 ICC 重新解释并另建变体"};
  go.Click+=async(_,_)=>await CreateRgb(assign:true);manual.Children.Add(go);
  panel.Children.Add(new Expander{Header="手动指定输入 · 忽略照片内嵌配置",Content=manual,Margin=new Thickness(0,8,0,4)});
  var message=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,12,0,0)};message.SetBinding(TextBlock.TextProperty,new Binding("StatusText"));panel.Children.Add(message);var display=new CheckBox{Content="显式 SDR 显示ICC转换（确认系统未再次执行同一转换）",Margin=new Thickness(0,10,0,6),ToolTip="默认关闭；HDR/系统ACM未验证。文档sRGB→显示器设备RGB，未带ICC位图进入WPF；不影响照片或导出"};display.SetBinding(CheckBox.IsCheckedProperty,new Binding("ExplicitSdrDisplayColor"){Mode=BindingMode.TwoWay});panel.Children.Add(display);var monitor=new Button{Content="手动指定显示器ICC（留空用Windows关联）"};monitor.Click+=(_,_)=>{var picker=new Microsoft.Win32.OpenFileDialog{Filter="RGB ICC|*.icc;*.icm"};if(picker.ShowDialog(window)==true){try{vm.SetManualMonitorProfile(picker.FileName);}catch(Exception error){MessageBox.Show(window,error.Message,"显示ICC未应用");}}};panel.Children.Add(monitor);var auto=new Button{Content="恢复Windows显示器关联"};auto.Click+=(_,_)=>vm.SetManualMonitorProfile(null);panel.Children.Add(auto);window.ShowDialog();
 }
}
