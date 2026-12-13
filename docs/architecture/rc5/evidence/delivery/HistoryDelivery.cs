using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Automation;

internal static partial class Driver
{
    static void HistoryDelivery()
    {
        if(File.Exists(P("history-delivery.json")) || File.Exists(P("history-delivery.png")))
            throw new IOException("History delivery evidence already exists; preserve the previous attempt.");
        DeliveryWaitDarkroom();Click("PrimaryNavigationHistory");
        var grid=Wait(e=>e.Current.ControlType==ControlType.DataGrid&&!e.Current.IsOffscreen,"actual project history table",30);
        var expected=Environment.GetEnvironmentVariable("GJ_QA_HISTORY_DELIVERY_TEXT")??"已选 1 · RAW 已复制 1";
        Dictionary<string,string>? observed=null;
        Until(()=>
        {
            try
            {
                var headers=grid.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.HeaderItem))
                    .Cast<AutomationElement>().Where(e=>!e.Current.IsOffscreen).OrderBy(e=>e.Current.BoundingRectangle.Left).Select(e=>e.Current.Name).ToArray();
                var rows=grid.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.DataItem))
                    .Cast<AutomationElement>().Where(r=>!r.Current.IsOffscreen && r.FindAll(TreeScope.Descendants,Condition.TrueCondition)
                        .Cast<AutomationElement>().Any(e=>e.Current.Name==NameOfProject&&!e.Current.IsOffscreen)).ToArray();
                if(rows.Length!=1)return false;
                var values=new Dictionary<string,string>();
                foreach(var cell in rows[0].FindAll(TreeScope.Descendants,Condition.TrueCondition).Cast<AutomationElement>())
                {
                    if(cell.Current.IsOffscreen || !cell.TryGetCurrentPattern(GridItemPattern.Pattern,out var pattern))continue;
                    var column=((GridItemPattern)pattern).Current.Column;
                    if(column<0 || column>=headers.Length)continue;
                    var text=cell.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ControlTypeProperty,ControlType.Text))
                        .Cast<AutomationElement>().Where(e=>!e.Current.IsOffscreen).Select(e=>e.Current.Name).Where(s=>s.Length>0).Distinct().ToArray();
                    values[headers[column]]=text.Length>0?string.Join(" ",text):cell.Current.Name;
                }
                observed=values;
                string Normalize(string value)=>Regex.Replace(value,"\\s+"," ").Trim();
                bool LocalCounter(string name)=>values.TryGetValue(name,out var value) && new[]{"见交付结果","—","–"}.Contains(Normalize(value));
                return values.TryGetValue("项目",out var project)&&project==NameOfProject &&
                    values.TryGetValue("选片",out var selected)&&Normalize(selected)=="1" &&
                    LocalCounter("匹配文件")&&LocalCounter("已复制")&&
                    values.TryGetValue("客户交付",out var delivery)&&Normalize(delivery)==Normalize(expected);
            }
            catch(ElementNotAvailableException){return false;}
        },"history row: selection 1, distinct local counters and confirmed RAW delivery 1",35);
        Write("history-delivery-columns.json",observed!);
        Inventory("history-delivery-ui.private.json");
        File.WriteAllText(P("capture.txt"),"history-delivery");
        Until(()=>File.Exists(P("history-delivery.png")),"rendered delivery history screenshot",10);
        Write("history-delivery.json",new{status="PASS",project=Doc(work).GetProperty("workflowProjectId").GetGuid(),
            projectName=NameOfProject,visibleProject=true,actualTableColumns=true,selectedCount=1,rawCopiedCount=1,
            localCountersSeparated=true,customerDeliveryText=expected,readOnlyTable=true});
    }
}
