using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Automation;

internal static partial class Driver
{
    static string gradeName="客户送选纹理亮版";
    static bool MemoryProfile => Environment.GetEnvironmentVariable("SONY_MEMORY_PROFILE") == "1";
    static void MemoryMark(string value) { if (MemoryProfile) Mark(value); }
    static JsonElement Doc(string file) { using var json=JsonDocument.Parse(File.ReadAllBytes(file));return json.RootElement.Clone(); }
    static void UpperSave(string checkpoint, Func<JsonElement,bool> match)
    {
        var missing=!File.Exists(work); var time=File.GetLastWriteTimeUtc(work);
        InvokeVisibleId("PhotoExport",ControlType.Button);Click("保存项目 / 重试保存");
        if(missing) PickSave(work);
        Until(()=>{
            if(!File.Exists(work) || File.GetLastWriteTimeUtc(work)==time)return false;
            try {var bytes=File.ReadAllBytes(work);using var doc=JsonDocument.Parse(bytes);if(!match(doc.RootElement))return false; File.WriteAllBytes(P(checkpoint+".json"),bytes);return true;}catch(IOException){return false;}
        },"saved edit/identity: "+checkpoint,40);
    }
    static void PickSave(string path)
    {
        nint dialog=0,edit=0,ok=0;
        Until(()=>{dialog=Windows().FirstOrDefault(h=>Cls(h)=="#32770");if(dialog==0)return false;
            EnumChildWindows(dialog,(h,_)=>{if(Cls(h)=="Edit")for(var p=h;p!=0&&p!=dialog;p=GetParent(p))if(GetDlgCtrlID(p)==1001){edit=h;break;}
                if(Cls(h)=="Button"&&GetDlgCtrlID(h)==1)ok=h;return true;},0);return edit!=0&&ok!=0;},"visible save dialog");
        if(SendMessageTimeout(edit,12,0,path,2,2000,out _)==0)throw new IOException("save filename rejected");
        var b=new System.Text.StringBuilder(4096);ReadText(edit,13,b.Capacity,b,2,1000,out _);if(b.ToString()!=path)throw new IOException("save filename mismatch");
        PostMessage(dialog,0x111,1,ok);Until(()=>!Windows().Contains(dialog),"save dialog completion");
    }
    static JsonElement UpperPhoto(JsonElement d,string label) => d.GetProperty("targets").EnumerateArray().Single(t=>string.Equals(t.GetProperty("path").GetString(),P("sources/"+label+"/FRAME.ARW"),StringComparison.OrdinalIgnoreCase));
    static JsonElement ActiveVersion(JsonElement t)=>t.GetProperty("editVersions").EnumerateArray().Single(v=>v.GetProperty("id").GetGuid()==t.GetProperty("activeEditVersionId").GetGuid());
    static AutomationElement[] UpperCards()
    {
        var strip=VisibleName("PhotoStrip",ControlType.List);return strip.FindAll(TreeScope.Children,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.ListItem)).Cast<AutomationElement>().ToArray();
    }
    static AutomationElement UpperCard(string label)
    {
        var cards=UpperCards();var doc=Doc(work);var target=UpperPhoto(doc,label);var targets=doc.GetProperty("targets").EnumerateArray().ToArray();int i=Array.FindIndex(targets,t=>t.GetProperty("id").GetGuid()==target.GetProperty("id").GetGuid());if(cards.Length!=2||i<0)throw new IOException("filmstrip identity missing");return cards[i];
    }
    static void OpenUpperPhoto(AutomationElement card)
    {
        var imageButton=card.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button)).Cast<AutomationElement>()
            .Where(x=>!x.Current.IsOffscreen && x.Current.BoundingRectangle.Height>35 && x.Current.BoundingRectangle.Width>60)
            .OrderByDescending(x=>x.Current.BoundingRectangle.Width*x.Current.BoundingRectangle.Height).First();
        ((InvokePattern)imageButton.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    }
    static void RateUpper(string label,int stars)
    {
        var card=UpperCard(label);
        MemoryMark("switch filmstrip to " + label);OpenUpperPhoto(card);
        if (MemoryProfile)
        {
            var image = ObservePhoto("memory-switch-" + label, label);
            var size = image.GetProperty("originalSize").EnumerateArray().Select(v => v.GetInt32()).ToArray();
            MemoryMark($"filmstrip {label} pixels visible {size[0]}x{size[1]}");
        }
        var buttons=card.FindAll(TreeScope.Descendants,new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Button),new PropertyCondition(AutomationElement.NameProperty,"★"))).Cast<AutomationElement>().Where(x=>!x.Current.IsOffscreen).ToArray();if(buttons.Length!=5)throw new InvalidDataException("rating control count: "+buttons.Length);
        ((InvokePattern)buttons[stars-1].GetCurrentPattern(InvokePattern.Pattern)).Invoke();
        UpperSave("stars-"+label,d=>UpperPhoto(d,label).GetProperty("sessionRating").GetInt32()==stars&&d.GetProperty("activeTargetId").GetGuid()==UpperPhoto(d,label).GetProperty("id").GetGuid());
        if (Environment.GetEnvironmentVariable("SONY_COMPOSITION") == "1")
            _ = ObservePhoto("composition-" + label);
    }
    static JsonElement ObservePhoto(string tag, string? expectedLabel = null)
    {
        JsonElement snapshot = default;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            var key = tag + "-" + Guid.NewGuid().ToString("N");
            var request = P("snap-request.txt");
            File.WriteAllText(request + ".tmp", key);
            File.Move(request + ".tmp", request, true);
            var result = P("snap-" + key + ".json");
            Until(() => File.Exists(result), "read-only photo pixel observation " + tag, 55);
            snapshot = Doc(result);
            if (expectedLabel is null || string.Equals(snapshot.GetProperty("targetPath").GetString(), P($"sources/{expectedLabel}/FRAME.ARW"), StringComparison.OrdinalIgnoreCase))
                return snapshot;
            Thread.Sleep(125);
        }
        throw new IOException("A different photo remained visible after selecting " + expectedLabel);
    }
    static void PickUpperBoth()
    {
        foreach(var card in UpperCards()){var check=card.FindFirst(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.CheckBox));var toggle=(TogglePattern)check.GetCurrentPattern(TogglePattern.Pattern);if(toggle.Current.ToggleState==ToggleState.Off)toggle.Toggle();}
    }
    static void ManualTail()
    {
        VisibleName("PhotoStrip",ControlType.List);
        OpenUpperPhoto(UpperCard("B"));
        var layout=Doc(work).GetProperty("targets").EnumerateArray().ToArray();
        int b=Array.FindIndex(layout,t=>t.GetProperty("id").GetGuid()==UpperPhoto(Doc(work),"B").GetProperty("id").GetGuid());
        if(b<0||layout.Length!=2)throw new InvalidDataException("wrong tail project");
        DeliveryCheckPhoto(1-b,true);DeliveryCheckPhoto(b,false);
        bool ManualState(JsonElement d)=>DeliveryDarkMain(d)&&UpperPhoto(d,"A").GetProperty("selected").GetBoolean()&&!UpperPhoto(d,"B").GetProperty("selected").GetBoolean()&&d.GetProperty("activeTargetId").GetGuid()==UpperPhoto(d,"B").GetProperty("id").GetGuid();
        UpperSave("manual-before",ManualState);
        DeliveryExport("a-control",false);DeliveryExport("manual-customer",true);
        UpperSave("manual-final",ManualState);
    }
    static void EditReopened()
    {
        var before=Doc(work);var b=UpperPhoto(before,"B"); if(UpperPhoto(before,"A").GetProperty("sessionRating").GetInt32()!=4||b.GetProperty("sessionRating").GetInt32()!=5)throw new InvalidDataException("ratings lost after restart");
        VisibleName("PhotoStrip",ControlType.List);var card=UpperCard("B");MemoryMark("switch reopened filmstrip to B");OpenUpperPhoto(card);
        var unchanged=ObservePhoto("texture-before", MemoryProfile ? "B" : null);
        MemoryMark("reopened filmstrip B pixels visible");
        MemoryMark("copy reopened B variant");Press("复制 F3"); Press("文件与编辑操作");Click("变体与历史");
        var name=Wait(e=>!e.Current.IsOffscreen&& e.Current.ControlType==ControlType.Edit && e.Current.HelpText.Contains("当前变体新名称"),"rename active variant");
        ((ValuePattern)name.GetCurrentPattern(ValuePattern.Pattern)).SetValue(gradeName);Press("重命名");
        MemoryMark("set bright B as main variant");Press("设主变体");
        Press("文件与编辑操作");Click("所有现有调整工具");
        var slider=Wait(e=>Name(e,"CompactStudioSlider-BasicTone-exposure")&&e.Current.IsEnabled,"exposure slider",28);
        if(slider.Current.IsOffscreen)slider.SetFocus();Until(()=>!slider.Current.IsOffscreen,"visible exposure on texture RAW");
        var exposure=(RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);var prior=exposure.Current.Value;
        MemoryMark("adjust B exposure to +1.25 EV");exposure.SetValue(1.25);Until(()=>Math.Abs(exposure.Current.Value-1.25)<.001,"bright exposure accepted");
        PickUpperBoth();UpperSave("before-publication",d=>ActiveVersion(UpperPhoto(d,"B")).GetProperty("name").GetString()==gradeName && d.GetProperty("targets").EnumerateArray().All(t=>t.GetProperty("selected").GetBoolean()));
        var bright=ObservePhoto("texture-after");for(int i=0;i<8 && bright.GetProperty("rgb").GetRawText()==unchanged.GetProperty("rgb").GetRawText();i++){Thread.Sleep(350);bright=ObservePhoto("texture-after-"+i);}
        if(bright.GetProperty("rgb").GetRawText()==unchanged.GetProperty("rgb").GetRawText())throw new InvalidDataException("preview did not visibly change after exposure");
        MemoryMark("bright B pixels visible");
        if(File.Exists(P("brightness.json")))throw new IOException("Brightness checkpoint already recorded");
        Write("brightness.json",new{prior,after=exposure.Current.Value,beforeRgb=unchanged.GetProperty("rgb"),afterRgb=bright.GetProperty("rgb"),beforeFrame=unchanged,afterFrame=bright});
    }
}
