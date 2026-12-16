using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Views;
public partial class PhotoGradePageView
{
    private void ShowLinearQualifierDialog(ColorAdjustmentStackNode node)
    {
        if(model is not {} vm)return;var editor=vm.Editor;
        var original=editor.AdjustmentStack;var target=vm.ActiveTarget;var variant=target?.ActiveEditVersionId;
        var values=new Dictionary<string,double>{{"keyVersion",1}};
        var panel=new StackPanel{Margin=new(18)};var preview=new Image{Name="LinearQualifierMatte",Height=180,Stretch=Stretch.Uniform,Margin=new(0,8,0,8)};
        var status=new TextBlock{Name="LinearQualifierStatus",Text="黑白图显示此节点输入的实际选区；白色为选中。",TextWrapping=TextWrapping.Wrap};
        var dialog=new Window{Title="组合范围限定 · "+node.Name,Owner=Window.GetWindow(this),Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},Width=460,MaxHeight=850,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        CancellationTokenSource? active=null;long revision=0;
        async void Refresh()
        {
            active?.Cancel();var cancellation=new CancellationTokenSource();active=cancellation;long stamp=++revision;
            try
            {
                await Task.Delay(100,cancellation.Token);
                var bitmap=await vm.PreviewLinearQualifierAsync(node.Id,new Dictionary<string,double>(values),cancellation.Token);
                if(stamp==revision&&!cancellation.IsCancellationRequested&&dialog.IsVisible){preview.Source=bitmap;status.Text=bitmap is null?(vm.LinearQualifierUnavailableReason(node.Id) is {Length:>0} reason?reason:"当前节点或版本已变化；选区未显示。"):"实际节点输入 · 384长边检查代理 · 白色选中，黑色不选中";}
            }
            catch(OperationCanceledException){}
            catch(Exception e)when(e is InvalidOperationException or ArgumentException or System.IO.IOException or NotSupportedException){if(stamp==revision)status.Text="选区暂未生成："+e.Message;}
            finally{if(ReferenceEquals(active,cancellation))active=null;cancellation.Dispose();}
        }
        void Toggle(string key,string label)
        {
            var c=new CheckBox{Name=key,Content=label,IsChecked=node.NumericParameters.GetValueOrDefault(key)>0,Margin=new(0,10,0,4)};values[key]=c.IsChecked==true?1:0;c.Checked+=(_,_)=>{values[key]=1;Refresh();};c.Unchecked+=(_,_)=>{values[key]=0;Refresh();};panel.Children.Add(c);
        }
        void Range(string key,string label,double fallback,double maximum,double step)
        {
            var row=new DockPanel{Margin=new(0,3,0,3)};var title=new TextBlock{Text=label,Width=95,VerticalAlignment=VerticalAlignment.Center};var number=new TextBlock{Width=55,TextAlignment=TextAlignment.Right};DockPanel.SetDock(number,Dock.Right);
            var slider=new Slider{Name=key,Minimum=0,Maximum=maximum,Value=node.NumericParameters.GetValueOrDefault(key,fallback),TickFrequency=step,IsSnapToTickEnabled=true};values[key]=slider.Value;number.Text=slider.Value.ToString("0.##");slider.ValueChanged+=(_,_)=>{values[key]=slider.Value;number.Text=slider.Value.ToString("0.##");Refresh();};row.Children.Add(title);row.Children.Add(number);row.Children.Add(slider);panel.Children.Add(row);
        }
        panel.Children.Add(new TextBlock{Text="H × S × 线性亮度",FontSize=17,FontWeight=FontWeights.SemiBold});
        panel.Children.Add(new TextBlock{Text="应用后使用显式V1柔和羽化。取消保留原配方和旧版选区。",TextWrapping=TextWrapping.Wrap});
        Toggle("keyHueOn","启用色相 · 支持跨0°红色区间");Range("keyHue","中心色相 °",0,360,1);Range("keyRadius","左右范围 °",30,180,1);Range("keySoft","色相羽化 °",10,180,1);
        Toggle("keySOn","启用饱和范围");Range("keySLow","饱和下界",0,1,.01);Range("keySHigh","饱和上界",1,1,.01);Range("keySSoft","饱和羽化",.05,1,.01);
        Toggle("keyYOn","启用线性亮度 · 1为参考白");Range("keyLow","亮度下界",0,4,.01);Range("keyHigh","亮度上界",1,4,.01);Range("keyFeather","亮度羽化",.05,1,.01);
        Toggle("keyInvert","反选组合范围（之后与笔刷蒙版相交）");panel.Children.Add(preview);panel.Children.Add(status);
        var buttons=new UniformGrid{Columns=2,Margin=new(0,10,0,0)};var cancel=new Button{Content="取消",IsCancel=true};var apply=new Button{Name="ApplyLinearRange",Content="应用到此节点",IsDefault=true};
        apply.Click+=(_,_)=>{if(values["keyLow"]>values["keyHigh"]||values["keySLow"]>values["keySHigh"]){status.Text="下界应小于或等于上界。";return;}if(ReferenceEquals(original,editor.AdjustmentStack)&&ReferenceEquals(target,vm.ActiveTarget)&&target?.ActiveEditVersionId==variant&&editor.SetLinearRange(node.Id,values))dialog.DialogResult=true;else status.Text="节点已变化、只读或被锁定，未应用。";};
        buttons.Children.Add(cancel);buttons.Children.Add(apply);panel.Children.Add(buttons);dialog.Loaded+=(_,_)=>Refresh();dialog.Closed+=(_,_)=>{revision++;active?.Cancel();};dialog.ShowDialog();
    }
}
