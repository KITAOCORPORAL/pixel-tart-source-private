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
        // Explicit new-recipe opt-in; opening or viewing a legacy node never changes its version.
        sample.ContextMenu=new ContextMenu();
        foreach (var (label, version) in new[]
        {
            ("使用原版肤色算法", 1),
            ("使用 V2.1 · 保护中性灰和细纹", SkinToneV2.BoundaryProtectedVersion),
            ("使用早期 V2 · 兼容已有调整", 2)
        })
        {
            var item=new MenuItem{Header=label};
            sample.ContextMenu.Opened+=(_,_)=>item.IsEnabled=version==1||_editor is {RawLocalEditing:false,LinearDocumentEditing:false,IsLinearGraph:false};
            System.Windows.Automation.AutomationProperties.SetAutomationId(item,"SkinAlgorithmV"+version);
            item.Click+=(_,_)=>
            {
                if(_editor is not {ReadOnlyTarget:false,LinearDocumentEditing:false,IsLinearGraph:false,SelectedAdjustmentNode:{Type:ColorStudioNodeType.SkinTone,IsLocked:false}})return;
                if(version!=1&&_editor.RawLocalEditing)return;
                _editor.SetToolParameter(new(ColorStudioNodeType.SkinTone,"肤色算法","skin_version","算法版本",1,SkinToneV2.BoundaryProtectedVersion,1),version);
            };
            sample.ContextMenu.Items.Add(item);
        }
        sample.Click+=(_,_)=>{if(_editor is {ReadOnlyTarget:false,LinearDocumentEditing:false,SelectedAdjustmentNode:{Type:ColorStudioNodeType.SkinTone,IsLocked:false}})_editor.StartSamplingCommand.Execute("肤色目标");};
        sample.SetBinding(IsEnabledProperty,new Binding("SelectedNodeEditable"){Source=_editor});_skinSampleButtons.Add(sample);
        return sample;
    }
    private void RefreshSkinSafety()
    {
        bool selected=_editor?.SelectedAdjustmentNode?.Type==ColorStudioNodeType.SkinTone;
        double amount=selected?_editor!.SelectedAdjustmentNode!.NumericParameters.GetValueOrDefault("lightness_uniformity"):0;
        bool version2=selected&&SkinToneV2.Enabled(_editor!.SelectedAdjustmentNode!);
        bool protectedEdges=version2&&_editor!.SelectedAdjustmentNode!.NumericParameters.GetValueOrDefault("skin_version")==SkinToneV2.BoundaryProtectedVersion;
        bool risk=selected&&!version2&&amount>=50;
        var language=StudioLocalizationService.Current.Language;
        bool english=language=="en-US";bool traditional=language=="zh-TW";
        string scope=english?"Legacy encoded sRGB / OKLab sampled-color adjustment, not person recognition. Similar clothing/background colors also change. Create a local brush mask and inspect shadows, highlights and fabric.":traditional?"舊版編碼 sRGB / OKLab 的取樣顏色調整，不是人物辨識；同色衣物和背景也會改變。先建立局部筆刷遮罩，再檢查陰影、高光和衣料。":SkinScope;
        if(version2)scope=english?"V2 encoded sRGB / OKLab. Low-frequency lightness adjustment preserves source texture; not person recognition. Similar clothing/background colors may change. Use a local mask and inspect at 100%.":traditional?"V2 編碼 sRGB / OKLab。低頻明度調整保留來源細節；不是人物辨識，同色衣物背景仍可能改變。請使用局部遮罩並在100%檢查。":"V2 编码 sRGB / OKLab。低频明度调整保留来源细节；不是人物识别，同色衣物背景仍可能改变。请使用局部蒙版并在100%检查。";
        var warning=risk?"明度均匀≥50：可能压低细纹，并增强阴影或高光附近噪点。先建立局部蒙版并在100%检查。": "明度均匀会同时改变明暗细节；建议先建立局部蒙版。";
        if(english)warning=risk?"Lightness uniformity >=50 can flatten fine texture and amplify shadow/highlight noise. Use a local mask and inspect at 100%.":"Lightness uniformity also changes texture. Apply a local mask first.";
        if(traditional)warning=risk?"明度均勻≥50：可能壓低細紋並增強陰影/高光附近雜訊；先建立局部遮罩並在100%檢查。":"明度均勻也會改變明暗細節；建議先建立局部遮罩。";
        if(version2)warning=english?"Right-click to choose the original algorithm or V2. Existing recipes are never migrated automatically.":traditional?"右鍵選擇原版或 V2；舊配方不會自動遷移。":"右键选择原版或 V2；旧配方不会自动迁移。";
        if (version2 && !protectedEdges)
            warning=english?"Early V2 may affect adjacent grays. Right-click for V2.1.":traditional?"早期 V2 可能影響鄰近灰色，右鍵可選 V2.1。":"早期 V2 可能影响邻近灰色，右键可选 V2.1。";
        foreach(var button in _skinSampleButtons)
        {
            button.Content=protectedEdges?"从照片取样肤色目标 · V2.1":version2?"从照片取样肤色目标 · V2":risk?"从照片取样肤色目标  ⚠":"从照片取样肤色目标";
            button.ToolTip=scope+"\n"+warning+(version2?"":english?" Right-click to explicitly select V2.1.":traditional?" 右鍵可明確選擇 V2.1。":" 右键可显式选择 V2.1。");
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
