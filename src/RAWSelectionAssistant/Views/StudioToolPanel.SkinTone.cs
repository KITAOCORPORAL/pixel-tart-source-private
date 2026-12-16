using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.ComponentModel;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Views;
public sealed partial class StudioToolPanel
{
    private readonly List<Button> _skinSampleButtons=[];
    private const string SkinScope="旧版编码 sRGB / OKLab 的取样颜色调整，不是人物识别；同色衣物和背景也会改变。先用画笔建立局部蒙版，再检查阴影、高光和衣料。";
    private void InitializeSkinSafetyLanguage()
    {
        Loaded+=(_,_)=>PropertyChangedEventManager.AddHandler(StudioLocalizationService.Current,SkinLanguageChanged,string.Empty);
        Unloaded+=(_,_)=>PropertyChangedEventManager.RemoveHandler(StudioLocalizationService.Current,SkinLanguageChanged,string.Empty);
    }
    private void SkinLanguageChanged(object? sender,PropertyChangedEventArgs e)=>RefreshSkinSafety();
    private Button BuildSkinSampleButton()
    {
        var sample=new Button{Content="从照片取样肤色目标",Margin=new Thickness(2,2,2,4),ToolTip=SkinScope};
        System.Windows.Automation.AutomationProperties.SetAutomationId(sample,"SampleSkinToneTarget");
        sample.Click+=(_,_)=>{if(_editor is {ReadOnlyTarget:false,LinearDocumentEditing:false,SelectedAdjustmentNode:{Type:ColorStudioNodeType.SkinTone,IsLocked:false}})_editor.StartSamplingCommand.Execute("肤色目标");};
        sample.SetBinding(IsEnabledProperty,new Binding("SelectedNodeEditable"){Source=_editor});_skinSampleButtons.Add(sample);
        return sample;
    }
    private void RefreshSkinSafety()
    {
        bool selected=_editor?.SelectedAdjustmentNode?.Type==ColorStudioNodeType.SkinTone;
        double amount=selected?_editor!.SelectedAdjustmentNode!.NumericParameters.GetValueOrDefault("lightness_uniformity"):0;
        bool risk=selected&&amount>=50;
        var language=StudioLocalizationService.Current.Language;
        bool english=language=="en-US";bool traditional=language=="zh-TW";
        string scope=english?"Legacy encoded sRGB / OKLab sampled-color adjustment, not person recognition. Similar clothing/background colors also change. Create a local brush mask and inspect shadows, highlights and fabric.":traditional?"舊版編碼 sRGB / OKLab 的取樣顏色調整，不是人物辨識；同色衣物和背景也會改變。先建立局部筆刷遮罩，再檢查陰影、高光和衣料。":SkinScope;
        var warning=risk?"明度均匀≥50：可能压低细纹，并增强阴影或高光附近噪点。先建立局部蒙版并在100%检查。": "明度均匀会同时改变明暗细节；建议先建立局部蒙版。";
        if(english)warning=risk?"Lightness uniformity >=50 can flatten fine texture and amplify shadow/highlight noise. Use a local mask and inspect at 100%.":"Lightness uniformity also changes texture. Apply a local mask first.";
        if(traditional)warning=risk?"明度均勻≥50：可能壓低細紋並增強陰影/高光附近雜訊；先建立局部遮罩並在100%檢查。":"明度均勻也會改變明暗細節；建議先建立局部遮罩。";
        foreach(var button in _skinSampleButtons)
        {
            button.Content=risk?"从照片取样肤色目标  ⚠":"从照片取样肤色目标";
            button.ToolTip=scope+"\n"+warning;
            System.Windows.Automation.AutomationProperties.SetName(button,"从照片取样肤色目标");
            System.Windows.Automation.AutomationProperties.SetHelpText(button,scope+" "+warning);
        }
        foreach(var field in _fields.Where(f=>f.Parameter.NodeType==ColorStudioNodeType.SkinTone))
        {
            string text=_editor?.LinearDocumentEditing==true?"此线性工作域尚未支持旧版肤色工具。":scope+(field.Parameter.Key=="lightness_uniformity"?"\n"+warning:"");
            field.Slider.ToolTip=text;field.Number.ToolTip=text;
            System.Windows.Automation.AutomationProperties.SetHelpText(field.Slider,text);
        }
    }
}
