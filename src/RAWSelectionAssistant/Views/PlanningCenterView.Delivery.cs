using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using RAWSelectionAssistant.Core.Services.Projects;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.ViewModels;

namespace RAWSelectionAssistant.Views;

public partial class PlanningCenterView
{
    private enum LocalDeliveryFormat { Pdf, ProposalWord, SummaryWord }

    private const string LocalDeliverySource = "来自这台电脑的本地稿";
    private long _localDeliveryRequest;

    partial void AddLocalDeliveryTeamAction(Panel actions, PlanningCenterViewModel owner, PlanningLocalDeliveryTarget target, Func<bool> isOpen);

    private void AddLocalPlanningPreviewHeader()
    {
        if (_vm is not { } owner || owner.GetLocalDeliveryTarget() is not { } target) return;
        var source = Text($"{LocalDeliverySource} · {owner.DocumentTitle} · #{target.ProjectId.ToString("N")[..8]}", 14, true);
        AutomationProperties.SetAutomationId(source, "PlanningLocalPlanningPreviewSource");
        DocumentContent.Children.Add(source);
        DocumentContent.Children.Add(Text("选导出格式后可核对实际内容。按 Esc 返回策划。", 12));
        var actions = new WrapPanel { Margin = new Thickness(0, 5, 0, 12) };
        actions.Children.Add(AsyncAction("摄影提案 Word", () => ShowLocalDeliveryAsync(LocalDeliveryFormat.ProposalWord)));
        actions.Children.Add(AsyncAction("15 区汇总 Word", () => ShowLocalDeliveryAsync(LocalDeliveryFormat.SummaryWord)));
        actions.Children.Add(AsyncAction("策划 PDF", () => ShowLocalDeliveryAsync(LocalDeliveryFormat.Pdf)));
        AddLocalDeliveryTeamAction(actions, owner, target, () => owner.IsPreviewMode && DocumentContent.Children.Contains(actions));
        DocumentContent.Children.Add(actions);
    }

    private async Task ShowLocalDeliveryAsync(LocalDeliveryFormat format)
    {
        if (_vm is not { } owner || owner.GetLocalDeliveryTarget() is not { } target) return;
        var request = ++_localDeliveryRequest;
        bool IsCurrent() => _localDeliveryRequest == request && ReferenceEquals(_vm, owner) && owner.GetLocalDeliveryTarget() == target;
        var title = format switch
        {
            LocalDeliveryFormat.Pdf => "策划 PDF",
            LocalDeliveryFormat.ProposalWord => "摄影提案 Word",
            _ => "15 区汇总 Word"
        };
        try
        {
            var saved = await owner.FlushAsync();
            if (!IsCurrent()) return;
            if (!saved)
            {
                owner.Dialogs.ShowError("当前策划保存未完成。请保存后重新预览交付稿。");
                return;
            }
            var stamp = owner.CaptureLocalDeliveryStamp(target);
            PlanningSummaryInput? summaryInput = null;
            var warnings = new List<string>();
            var sectionCount = 0;
            FlowDocument paper;
            if (format == LocalDeliveryFormat.SummaryWord)
            {
                summaryInput = await owner.CapturePlanningSummaryInputAsync();
                if (!IsCurrent()) return;
                if (summaryInput is null)
                {
                    owner.Dialogs.ShowError("当前策划保存未完成。请保存后重新预览交付稿。");
                    return;
                }
                if (!owner.IsLocalDeliveryCurrent(stamp))
                {
                    owner.Dialogs.ShowError("本地策划内容已变化，请重新预览后再导出。");
                    return;
                }
                var summary = PlanningReadableSummaryBuilder.Build(summaryInput);
                sectionCount = summary.Sections.Count;
                paper = PlanningSummaryDocument.Create(summary, summaryInput.Document, warnings);
            }
            else
            {
                paper = format == LocalDeliveryFormat.Pdf
                    ? PlanningProposalPdf.CreateDocument(owner)
                    : owner.CreatePlanningProposalDocx(target.DocumentId);
            }
            if (format != LocalDeliveryFormat.Pdf)
            {
                var heading = new Paragraph(new Run(LocalDeliverySource)) { KeepWithNext = true };
                if (paper.Blocks.FirstBlock is { } first) paper.Blocks.InsertBefore(first, heading);
                else paper.Blocks.Add(heading);
            }

            ClosePlanningDock();
            ShowLocalDeliveryPreview(owner, stamp, format, title, paper, summaryInput, sectionCount, warnings);
        }
        catch (Exception error) when (IsDeliveryError(error))
        {
            if (IsCurrent()) owner.Dialogs.ShowError("无法预览「" + title + "」。" + error.Message);
        }
    }

    private void ShowLocalDeliveryPreview(PlanningCenterViewModel owner, PlanningLocalDeliveryStamp stamp,
        LocalDeliveryFormat format, string title, FlowDocument paper, PlanningSummaryInput? summaryInput, int sectionCount,
        List<string> warnings)
    {
        const string changed = "本地策划内容已变化，请重新预览后再导出。";
        var project = stamp.Target.ProjectId.ToString("N")[..8];
        var document = stamp.Target.DocumentId.ToString("N")[..8];
        var documentTitle = owner.DocumentTitle;
        var isPdf = format == LocalDeliveryFormat.Pdf;
        var extension = isPdf ? ".pdf" : ".docx";
        var actionLabel = isPdf ? "导出 PDF" : "导出 Word";

        ModalContent.Children.Clear();
        AutomationProperties.SetAutomationId(ModalContent, isPdf ? "PlanningExportDialog" : "PlanningLocalDeliveryPreview");
        Heading(ModalContent, isPdf ? "导出策划案 PDF" : title + "预览");
        var source = Text(LocalDeliverySource, 15, true);
        AutomationProperties.SetAutomationId(source, "PlanningLocalDeliverySource");
        ModalContent.Children.Add(source);
        ModalContent.Children.Add(Text($"{documentTitle} · 项目 #{project} · 文档 #{document}", 12));

        var scope = format switch
        {
            LocalDeliveryFormat.Pdf when owner.RichTextPackage is not null => "按 A4 输出本地富文档排版，文字不可选择。",
            LocalDeliveryFormat.Pdf => "按 A4 输出本地拍摄简介、参考图和镜头清单，文字不可选择。",
            LocalDeliveryFormat.ProposalWord => "输出本地文档正文和分镜表。",
            _ => "输出本地策划的 15 区阅读快照，可核对场地许可和时间表。"
        };
        ModalContent.Children.Add(Text(scope + "不含团队内部批注。", 12));
        if (format == LocalDeliveryFormat.SummaryWord)
            ModalContent.Children.Add(Text("固定画布快照在生成 Word 时载入并校验；无法读取时会在文件原位置标明原因。", 12));

        var feedback = Text("", 13, true);
        feedback.Visibility = Visibility.Collapsed;
        AutomationProperties.SetAutomationId(feedback, "PlanningLocalDeliveryFeedback");
        AutomationProperties.SetLiveSetting(feedback, AutomationLiveSetting.Polite);
        ModalContent.Children.Add(feedback);

        DocumentPageView? pdfPage = null;
        PlanningPaginator? paginator = null;
        Border? pdfFrame = null;
        TextBlock? pdfPageNumber = null;
        Button? goBack = null, goNext = null;
        FrameworkElement paperViewer;
        var paperHeight = Math.Clamp(ActualHeight * .42, 140, 400);
        var dpi = 300;
        ComboBox? quality = null;
        if (isPdf)
        {
            paginator = new PlanningPaginator(paper);
            var preview = new DockPanel { Height = paperHeight };
            var pages = new WrapPanel();
            DockPanel.SetDock(pages, Dock.Top);
            pdfPageNumber = Text("", 12);
            goBack = Action("上一页", () => ShowPdfPage(pdfPage!.PageNumber - 1));
            goNext = Action("下一页", () => ShowPdfPage(pdfPage!.PageNumber + 1));
            pages.Children.Add(goBack);
            pages.Children.Add(goNext);
            pages.Children.Add(pdfPageNumber);
            preview.Children.Add(pages);
            pdfPage = new DocumentPageView { DocumentPaginator = paginator };
            pdfFrame = new Border { Child = pdfPage, Background = Brushes.WhiteSmoke };
            pdfFrame.SizeChanged += (_, _) => ScalePdfPage();
            preview.Children.Add(pdfFrame);
            ShowPdfPage(0);
            paperViewer = preview;
            quality = new ComboBox
            {
                ItemsSource = new[] { "高质量 · 300 DPI", "标准 · 216 DPI" }, SelectedIndex = 0,
                Margin = new Thickness(0, 8, 0, 0)
            };
            AutomationProperties.SetName(quality, "PDF 导出质量");
            ModalContent.Children.Add(quality);
        }
        else
        {
            paperViewer = new FlowDocumentScrollViewer
            {
                Document = paper, IsToolBarVisible = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Foreground = Brushes.Black, Background = Brushes.White, Height = paperHeight
            };
            paper.Background = Brushes.White;
            var viewer = (FlowDocumentScrollViewer)paperViewer;
            void FitPaper(double width)
            {
                if (width <= 0 || !double.IsFinite(paper.PageWidth)) return;
                // Zoom is a local viewer property and doesn't alter the source paper or Word layout.
                viewer.Zoom = Math.Min(100, 100 * Math.Max(1, width - 18) / paper.PageWidth);
            }
            viewer.SizeChanged += (_, e) => FitPaper(e.NewSize.Width);
            FitPaper(LocalDeliveryCardWidth() - 56);
        }
        paperViewer.Margin = new Thickness(0, 8, 0, 12);
        AutomationProperties.SetAutomationId(paperViewer, "PlanningLocalDeliveryPaper");

        void ShowPdfPage(int index)
        {
            var count = paginator!.PageCount;
            pdfPage!.PageNumber = Math.Clamp(index, 0, Math.Max(0, count - 1));
            pdfPageNumber!.Text = $"第 {pdfPage.PageNumber + 1} 页 / 共 {count} 页";
            goBack!.IsEnabled = pdfPage.PageNumber > 0;
            goNext!.IsEnabled = pdfPage.PageNumber + 1 < count;
            ScalePdfPage();
        }

        void ScalePdfPage()
        {
            if (pdfFrame!.ActualWidth <= 0 || pdfFrame.ActualHeight <= 0) return;
            var size = paginator!.PageSize;
            pdfPage!.Width = size.Width;
            pdfPage.Height = size.Height;
            var scale = Math.Min(pdfFrame.ActualWidth / size.Width, pdfFrame.ActualHeight / size.Height);
            pdfPage.LayoutTransform = new ScaleTransform(scale, scale);
        }

        var actions = new WrapPanel();
        Button? export = null;
        var refresh = AsyncAction("重新预览", () => ShowLocalDeliveryAsync(format));
        AutomationProperties.SetAutomationId(refresh, "PlanningLocalDeliveryRefresh");
        refresh.Visibility = Visibility.Collapsed;

        bool IsActive() => ModalOverlay.Visibility == Visibility.Visible && ModalContent.Children.Contains(actions);
        bool RequireCurrent()
        {
            if (!IsActive() || !ReferenceEquals(_vm, owner)) return false;
            owner.CapturePendingEditorDraft?.Invoke();
            if (owner.IsLocalDeliveryCurrent(stamp)) return true;
            feedback.Text = changed;
            feedback.Visibility = Visibility.Visible;
            refresh.Visibility = Visibility.Visible;
            if (export is not null) export.IsEnabled = false;
            return false;
        }

        export = Action(actionLabel, () =>
        {
            try
            {
                if (!RequireCurrent()) return;
                var suffix = format == LocalDeliveryFormat.SummaryWord ? "-15区汇总" : "";
                var path = owner.Dialogs.ChooseSaveFile($"导出{title} · 本地稿", $"{extension[1..].ToUpperInvariant()}|*{extension}",
                    extension, documentTitle + suffix + extension);
                if (path is null || !RequireCurrent()) return;
                // Export the exact prepared paper. Do not query the live VM or the team room again.
                if (summaryInput is not null)
                    owner.ExportPlanningSummaryPreview(summaryInput, paper, sectionCount, warnings, path);
                else if (isPdf)
                    PlanningProposalPdf.ExportPages(paginator!, path, dpi);
                else
                    PlanningDocxAdapter.Export(paper, path);
                CloseLocalDeliveryPreview();
                owner.Dialogs.ShowInfo($"已导出「{title}」 · {LocalDeliverySource}" +
                    (summaryInput is not null ? "。\n" + owner.SummaryExportStatus : "。"));
            }
            catch (Exception error) when (IsDeliveryError(error))
            {
                owner.Dialogs.ShowError("导出未完成。" + error.Message);
            }
        }, "PrimaryButton");
        AutomationProperties.SetAutomationId(export, "PlanningLocalDeliveryExport");
        actions.Children.Add(export);
        AddLocalDeliveryTeamAction(actions, owner, stamp.Target, IsActive);
        actions.Children.Add(refresh);
        actions.Children.Add(Action("返回", CloseLocalDeliveryPreview));
        ModalContent.Children.Add(actions);
        ModalContent.Children.Add(new Border { Background = Brushes.White, Child = paperViewer });

        // The modal keeps the existing width for unrelated flows.
        PlanningModalCard.Width = LocalDeliveryCardWidth();
        PlanningModalCard.MaxHeight = Math.Max(180, ActualHeight - 32);
        if (quality is not null)
        {
            quality.SelectionChanged += (_, _) =>
            {
                if (!RequireCurrent()) return;
                var requestedDpi = quality.SelectedIndex == 0 ? 300 : 216;
                try
                {
                    paginator = new PlanningPaginator(PlanningProposalPdf.CreateDocument(owner, requestedDpi));
                    pdfPage!.DocumentPaginator = paginator;
                    dpi = requestedDpi;
                    ShowPdfPage(0);
                }
                catch (Exception error) when (IsDeliveryError(error))
                {
                    feedback.Text = "无法预览此质量。请重新预览。";
                    feedback.Visibility = refresh.Visibility = Visibility.Visible;
                    export.IsEnabled = false;
                }
            };
        }

        ModalOverlay.Visibility = Visibility.Visible;
        FocusOverlay(ModalContent);
    }

    private bool IsLocalDeliveryPreview => AutomationProperties.GetAutomationId(ModalContent) is "PlanningLocalDeliveryPreview" or "PlanningExportDialog";

    private double LocalDeliveryCardWidth() => Math.Min(880, Math.Max(260, ActualWidth - 32));

    private void CloseLocalDeliveryPreview()
    {
        _localDeliveryRequest++;
        ModalOverlay.Visibility = Visibility.Collapsed;
        ModalContent.Children.Clear();
        AutomationProperties.SetAutomationId(ModalContent, "");
        UpdateResponsiveLayout();
    }

    private static bool IsDeliveryError(Exception error) => error is IOException or InvalidDataException
        or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException
        or FormatException or System.Xml.XmlException or System.Runtime.InteropServices.COMException;
}
