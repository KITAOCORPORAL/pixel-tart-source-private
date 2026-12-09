using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using RAWSelectionAssistant.Core.Services.Projects;
namespace RAWSelectionAssistant.Services;

public sealed record PlanningSummaryExportResult(string Path,int Sections,IReadOnlyList<string> Warnings);
internal sealed record PlanningSummaryWarningSummary(ICollection<string> Warnings, IReadOnlyList<string> WithoutPlacement);
internal sealed record PlanningSummaryCanvasImage(PlanningCanvasRevision Revision,Guid ProjectId,double Width,double Height,ICollection<string> Warnings)
{
    public Image Read()=>PlanningSummaryOwnedImage.ReadSnapshot(Revision,ProjectId,Width,Height);
    public string Failure(Exception error)
    {
        var message=$"[画布固定快照未呈现：版本 {Revision.RevisionId:D}；{error.Message} 未读取当前画布、源照片或其他版本替代。]";
        Warnings.Add(message);return message;
    }
}
public static class PlanningSummaryDocument
{
    public static FlowDocument Create(PlanningReadableSummary summary,PlanningDocument source,ICollection<string> warnings)
    {
        var document=new FlowDocument{FontFamily=new FontFamily("Microsoft YaHei UI"),FontSize=12,PageWidth=794,PageHeight=1123,PagePadding=new Thickness(48),ColumnWidth=double.PositiveInfinity};
        var page=(source.Package?.RichLayout?.Page??new PlanningPageLayout()).Validate();document.PageWidth=page.Width;document.PageHeight=page.Height;document.PagePadding=new Thickness(page.Left,page.Top,page.Right,page.Bottom);
        document.Tag=source.Package?.RichLayout?.HeaderFooter??new PlanningHeaderFooter();
        document.Blocks.Add(new Paragraph(new Run("摄影策划 · 15区汇总")){FontSize=22,FontWeight=FontWeights.Bold});
        Text($"项目 {summary.ProjectId:D} · 文档 {summary.DocumentId:D}");
        Text("只读阅读快照：按现有15区顺序。已保存的画布固定PNG按保存顺序呈现；经身份/Hash校验的项目自有PNG/JPEG参考副本可嵌入。外链和素材库原件仅列状态。不是可编辑画布或可搬迁项目包；普通附件仅列名称与状态，不嵌入DOCX。汇总不回写15区资源，原摄影DOCX往返合同不变。");
        var contentWidth=document.PageWidth-document.PagePadding.Left-document.PagePadding.Right;
        var contentHeight=document.PageHeight-document.PagePadding.Top-document.PagePadding.Bottom;
        var renderedSnapshots=new HashSet<Guid>();
        var warningsWithoutPlacement = new List<string>();
        for(int index=0;index<summary.Sections.Count;index++)
        {
            var section=summary.Sections[index];document.Blocks.Add(new Paragraph(new Run($"{index+1:00} {section.Name}")){FontSize=18,FontWeight=FontWeights.Bold,Tag=new PlanningBlockSemantic(document.Blocks.Count,"Heading1"),KeepWithNext=true});
            if(section.Entries.Count==0){Text("本区未填写内容。");continue;}
            foreach(var entry in section.Entries)
            {
                document.Blocks.Add(new Paragraph(new Run(entry.Title)){FontWeight=FontWeights.Bold,KeepWithNext=true});
                foreach(var field in entry.Fields)
                {
                    if(index==1&&field.Key=="内容"&&source.Package?.RichTextPackageBase64 is{} rich)
                    {AppendRich(rich,source.Package.RichLayout);continue;}
                    if(index==14&&field.Key=="内容"&&source.Package?.RichTextPackageBase64 is not null)Text("本区共用的持久富文本已在02文字完整列出；以下为原补充文档内容，不重复创建另一份正文。");
                    Text(field.Key+"："+field.Value,entry.CanvasRevision is not null||entry.CanvasRevisionId is not null);
                }
                if(entry.CanvasRevision is{} revision)
                {
                    if(renderedSnapshots.Add(revision.RevisionId))
                    {
                        if(index!=14)Text($"画布固定快照 · 版本 {revision.RevisionId:D} · 保存于 {revision.CapturedAt:yyyy-MM-dd HH:mm:ss zzz}",true);
                        document.Blocks.Add(new Paragraph(new InlineUIContainer(SnapshotImage(revision))){Margin=new Thickness(0,2,0,8)});
                    }
                    else Text("固定快照已在正文或灯位的明确关联位置呈现。");
                }
                else if(entry.CanvasRevisionId is Guid missingRevision)Text(MissingRevision(missingRevision));
            }
            foreach(var image in section.OwnedImages)AppendOwned(image);
            foreach(var copy in section.ProjectCopies)
            {
                Text("自有参考图："+Path.GetFileName(copy.OriginalPath)+" · 原引用ID "+copy.ReferenceId);
                try { var image=PlanningSummaryOwnedImage.ReadImported(copy,summary.ProjectId,summary.DocumentId??Guid.Empty,contentWidth,contentHeight); document.Blocks.Add(new Paragraph(new InlineUIContainer(image)){KeepWithNext=true}); }
                catch(Exception error)when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
                { var message="项目自有参考未呈现："+Path.GetFileName(copy.OriginalPath)+"；"+error.Message+"；未读取外部原件。";warnings.Add(message);Text(message); }
                Text("项目内："+copy.RelativePath+"；SHA-256："+copy.Sha256+"；原来源仅作记录："+copy.OriginalPath);
            }
        }
        document.Blocks.Add(new Paragraph{Tag=new PlanningSummaryWarningSummary(warnings,warningsWithoutPlacement)});
        return document;
        void Text(string value,bool keepWithNext=false)=>document.Blocks.Add(new Paragraph(new Run(value)){Margin=new Thickness(0,2,0,6),KeepWithNext=keepWithNext});
        Image SnapshotImage(PlanningCanvasRevision revision)=>new(){Tag=new PlanningSummaryCanvasImage(revision,summary.ProjectId,contentWidth,contentHeight,warnings)};
        string MissingRevision(Guid revisionId)
        {
            var message=$"[画布固定快照未呈现：版本 {revisionId:D}；关联的已保存版本不存在。未读取旧RTF嵌图、当前画布、源照片或其他版本替代。]";
            warnings.Add(message);return message;
        }
        Block ReplaceCanvasContent(Block original,Func<Inline> content)
        {
            var inserted=false;
            void Replace(InlineCollection inlines)
            {
                foreach(var inline in inlines.ToArray())
                    if(inline is Span span)Replace(span.Inlines);
                    else if(inline is InlineUIContainer{Child:Image image}&&image.Tag is not PlanningDocumentImage)
                    {
                        if(!inserted){inlines.InsertBefore(inline,content());inserted=true;}
                        inlines.Remove(inline);
                    }
            }
            void ReplaceBlocks(BlockCollection blocks)
            {
                foreach(var block in blocks.ToArray())
                {
                    var replacement=Rewrite(block);
                    if(!ReferenceEquals(replacement,block)){blocks.InsertBefore(block,replacement);blocks.Remove(block);}
                }
            }
            Block Rewrite(Block block)
            {
                if(block is Paragraph paragraph)Replace(paragraph.Inlines);
                else if(block is BlockUIContainer{Child:Image image}&&image.Tag is not PlanningDocumentImage)
                {
                    var replacement=new Paragraph{Margin=block.Margin,BreakPageBefore=block.BreakPageBefore};
                    if(!inserted){replacement.Inlines.Add(content());inserted=true;}return replacement;
                }
                else if(block is Table table)foreach(var group in table.RowGroups)foreach(var row in group.Rows)foreach(var cell in row.Cells)ReplaceBlocks(cell.Blocks);
                else if(block is List list)foreach(var item in list.ListItems)ReplaceBlocks(item.Blocks);
                else if(block is Section section)ReplaceBlocks(section.Blocks);
                return block;
            }
            var output=Rewrite(original);
            if(!inserted){if(output is Paragraph paragraph)paragraph.Inlines.Add(content());else document.Blocks.Add(new Paragraph(content()));}
            return output;
        }
        Image ReadImage(PlanningDocumentImage meta)=>PlanningSummaryOwnedImage.Read(meta,summary.DocumentId??Guid.Empty,contentWidth,contentHeight);
        string Failure(PlanningDocumentImage meta,Exception e){var message=$"[文档图片不可用：{meta.Title} / {meta.DocumentImageId:D}；{e.GetType().Name}：{e.Message}；保留原引用，未替换其他文件]";warnings.Add(message);return message;}
        void AppendOwned(PlanningDocumentImage meta)
        {
            var heading=new Paragraph(new Run("图片："+meta.Title)){FontWeight=FontWeights.Bold,KeepWithNext=true};document.Blocks.Add(heading);
            try{var image=ReadImage(meta);document.Blocks.Add(new Paragraph(new InlineUIContainer(image)){KeepWithNext=true,Margin=new Thickness(0,2,0,4)});}
            catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException){Text(Failure(meta,e));}
            Text("图注："+(string.IsNullOrWhiteSpace(meta.Caption)?"未填写":meta.Caption));Text(PlanningSummaryOwnedImage.SourceLabel(meta));
        }
        void AppendRich(string rich,PlanningRichLayout? layout)
        {
            // Work on a new RTF document. Never mutate source layout, image metadata or persisted RTF.
            var body=PlanningDocumentLayout.Load(rich,layout is null?null:layout with{Images=[]});
            foreach(var meta in layout?.Images??[])
            {
                var token="[KITAO-IMAGE:"+meta.DocumentImageId.ToString("N")+"]";var matches=PlanningTextSearch.Find(body,token,true);
                foreach(var match in matches.Reverse())
                {
                    var pointers=PlanningTextSearch.Range(match);var range=new TextRange(pointers.Start,pointers.End);
                    try{var image=ReadImage(meta);
                    for(DependencyObject? node=pointers.Start.Parent;node is FrameworkContentElement element;node=element.Parent)if(node is TableCell cell&&cell.Parent is TableRow row){var columns=row.Cells.Sum(c=>c.ColumnSpan);var allowed=Math.Max(1,contentWidth*cell.ColumnSpan/columns-24);if(image.Width>allowed){image.Height*=allowed/image.Width;image.Width=allowed;}break;}
                    range.Text="";var inserted=new InlineUIContainer(image,pointers.Start);var caption=new Span(new LineBreak(),inserted.ElementEnd);caption.Inlines.Add(new Run("图片："+meta.Title+"；图注："+(string.IsNullOrWhiteSpace(meta.Caption)?"未填写":meta.Caption)+"\n"+PlanningSummaryOwnedImage.SourceLabel(meta)));}
                    catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or System.Runtime.InteropServices.COMException)
                    {range.Text=Failure(meta,e);}
                }
                if(matches.Count==0)
                {
                    var message=$"文档图片 {meta.DocumentImageId:D}（{meta.Title}）没有匹配正文位置；未擅自追加图片。";
                    warnings.Add(message);
                    warningsWithoutPlacement.Add(message);
                }
            }
            foreach(var block in body.Blocks.ToArray())
            {
                body.Blocks.Remove(block);
                Block output=block;
                if(block.Tag is PlanningBlockSemantic{CanvasRevisionId:Guid revisionId})
                {
                    var revision=source.Package?.CanvasRevisions.FirstOrDefault(value=>value.RevisionId==revisionId);
                    if(revision is null)
                    {
                        var message=MissingRevision(revisionId);
                        output=ReplaceCanvasContent(block,()=>new Run(message));
                    }
                    else
                    {
                        if(block is BlockUIContainer container)container.Child=SnapshotImage(revision);
                        else output=ReplaceCanvasContent(block,()=>new InlineUIContainer(SnapshotImage(revision)));
                        renderedSnapshots.Add(revisionId);
                        Text($"画布固定快照 · 版本 {revision.RevisionId:D} · 保存于 {revision.CapturedAt:yyyy-MM-dd HH:mm:ss zzz}",true);
                    }
                }
                document.Blocks.Add(output);
            }
        }
    }
    public static PlanningSummaryExportResult Export(PlanningReadableSummary summary,PlanningDocument source,string path)
    {
        var warnings=new List<string>();var document=Create(summary,source,warnings);
        return Export(document, summary.Sections.Count, warnings, path);
    }
    internal static PlanningSummaryExportResult Export(FlowDocument document, int sections, IReadOnlyList<string> warnings, string path)
    {
        var full=Path.GetFullPath(path);var temporary=full+"."+Guid.NewGuid().ToString("N")+".summary-stage.docx";
        try{PlanningDocxAdapter.Export(document,temporary);File.Move(temporary,full,overwrite:false);}
        finally{if(File.Exists(temporary))File.Delete(temporary);}
        return new(full,sections,warnings);
    }
}
