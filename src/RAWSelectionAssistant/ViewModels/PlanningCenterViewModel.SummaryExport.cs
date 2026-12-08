using System.IO;
using System.Windows.Documents;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
namespace RAWSelectionAssistant.ViewModels;
public sealed partial class PlanningCenterViewModel
{
    public string SummaryExportStatus {get;private set;}="";
    public async Task<PlanningSummaryExportResult?> ExportPlanningSummaryDocxAsync(string path)
    {
        if (await CapturePlanningSummaryInputAsync() is not { } input) return null;
        var full=ValidatePlanningSummaryPath(input,path);
        var result=PlanningSummaryDocument.Export(PlanningReadableSummaryBuilder.Build(input),input.Document,full);
        SetPlanningSummaryStatus(result);
        return result;
    }

    internal async Task<PlanningSummaryInput?> CapturePlanningSummaryInputAsync()
    {
        if (GetLocalDeliveryTarget() is not { } target || !await FlushAsync()) return null;
        if (GetLocalDeliveryTarget() != target) throw new InvalidOperationException("策划已切换，请重新预览交付稿。");
        var stamp=CaptureLocalDeliveryStamp(target);
        // Read through the existing read-only ledger delegate. A disconnected/failed source is declared,
        // never replaced with an invented zero or old values for a different project.
        IReadOnlyList<FinanceTransaction> expenses=[];var expenseState="收支只读来源未连接；未读取账本";
        if(!IsPackageImported && ReadPlanningExpenses is{} readExpenses)
        {
            try{var values=await readExpenses(target.ProjectId)??throw new InvalidDataException("账本未返回读取结果。");expenses=values.Where(x=>x.ProjectId==target.ProjectId&&x.Kind==FinanceTransactionKind.Expense).DistinctBy(x=>x.Id).ToArray();expenseState=expenses.Count==0?"本次按项目只读读取成功；暂无实际支出；未修改账本":"本次按项目只读读取成功；未修改账本";}
            catch(Exception error)when(IsRecoverableProjectError(error)||error is InvalidOperationException){expenseState="本次账本读取失败；未使用旧缓存："+error.GetType().Name;}
        }
        if (!IsLocalDeliveryCurrent(stamp)) throw new InvalidOperationException("读取期间策划内容已变化，请保存后重新汇总。");
        // Bind only the root. The summary renderer validates each image and shows a missing-image
        // placeholder at its original position instead of failing the entire document.
        var source=stamp.Document;
        if (source.Package?.RichLayout is { } layout)
        {
            var images=layout.Images.Select(image=>image with { StorageRoot=target.PlanningRoot }).ToArray();
            source=source with { Package=source.Package with { RichLayout=layout with { Images=images } } };
        }
        source=PlanningProjectCopyStorage.Bind(source,target.PlanningRoot);
        return new(target.ProjectId,ProjectName,source,stamp.Summary??new(),stamp.Shots,stamp.Booking,expenses,expenseState,stamp.VisualLinks);
    }

    internal PlanningSummaryExportResult ExportPlanningSummaryPreview(PlanningSummaryInput input, FlowDocument document, int sections, List<string> warnings, string path)
    {
        var full=ValidatePlanningSummaryPath(input,path);
        var result=PlanningSummaryDocument.Export(document,sections,warnings,full);
        SetPlanningSummaryStatus(result);
        return result;
    }

    private string ValidatePlanningSummaryPath(PlanningSummaryInput input, string path)
    {
        if (ProjectId != input.ProjectId || PlanningDocumentId != input.Document.Package?.DocumentId)
            throw new InvalidOperationException("策划已切换，未导出旧项目。");
        var full=Path.GetFullPath(path);
        if(!string.Equals(Path.GetExtension(full),".docx",StringComparison.OrdinalIgnoreCase))throw new ArgumentException("15区汇总当前仅导出DOCX阅读快照。");
        if(File.Exists(full))throw new InvalidOperationException("汇总导出须选择新文件；已有DOCX保持不变，请另存新名称。");
        var source=input.Document;
        var external=source.Attachments.Select(a=>a.Path).Concat(source.References.Select(r=>r.Source.ExternalReference)).Concat(input.Shots.SelectMany(s=>s.References).Select(r=>r.ExternalReference)).Concat(source.Resources.Items.OfType<PlanningLight>().Select(l=>l.ReferencePath)).Concat((input.Expenses??[]).SelectMany(e=>e.AttachmentPaths));
        if(external.Where(p=>!string.IsNullOrWhiteSpace(p)&&Path.IsPathFullyQualified(p!)).Any(p=>string.Equals(Path.GetFullPath(p!),full,StringComparison.OrdinalIgnoreCase))||
           string.Equals(full,Path.Combine(_planning.StorageRoot,$"{input.ProjectId:N}.planning.json"),StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("汇总输出不能覆盖策划原文件或外部引用。");
        return full;
    }

    private void SetPlanningSummaryStatus(PlanningSummaryExportResult result)
    {
        SummaryExportStatus=$"15区汇总DOCX已导出；{result.Warnings.Count}项图片/固定快照警告。已保存画布PNG按版本顺序呈现；项目自有参考按安全图片规则呈现。普通附件列名称/状态；未导入外链不打包，不是可编辑画布或项目包。";
        OnPropertyChanged(nameof(SummaryExportStatus));
    }
}
