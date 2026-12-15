using System.Diagnostics;
using System.Windows;
using Microsoft.Win32;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services;
using RAWSelectionAssistant.Views;

namespace RAWSelectionAssistant.Services;

public sealed class WpfDialogService : IDialogService, IReferenceAdjustmentDialogService
{
    private readonly IFeedbackService _feedbackService;

    public WpfDialogService(IFeedbackService feedbackService) => _feedbackService = feedbackService;

    internal Func<(Guid? Project, string? Library)>? FolderContext { get; set; }
    public string? ChooseFolder(string title, string? initialDirectory = null) => PickFolder(title, initialDirectory, false);
    public string? ChooseOutputFolder(string title, string? initialDirectory = null) => PickFolder(title, initialDirectory, true);

    private string? PickFolder(string title, string? initial, bool writing)
    {
        var owner = Application.Current?.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current?.MainWindow;
        var context = FolderContext?.Invoke() ?? default;
        var picker = new PhotographyFolderDialog(title, initial, context.Project, context.Library, writing);
        if (owner?.IsVisible == true) picker.Owner = owner;
        return picker.ShowDialog() == true ? picker.SelectedPath : null;
    }

    // Keep image selection separate from the legacy process-wide Shell dialog state.
    // The old state can restore an oversized window below the current desktop.
    internal static readonly Guid ImageOpenDialogClient = new("593902b4-ec8d-4d8e-bf5d-7676469d2e43");
    internal static OpenFileDialog CreateFileDialog(string title,string filter,bool multiselect) => new()
    {
        Title=title, Filter=filter, Multiselect=multiselect, CheckFileExists=true,
        ClientGuid=ImageOpenDialogClient, RestoreDirectory=true
    };
    public IReadOnlyList<string> ChooseFiles(string title, string filter, bool multiselect = true)
    {
        var dialog=CreateFileDialog(title,filter,multiselect);
        var owner=Application.Current?.Windows.OfType<Window>().FirstOrDefault(w=>w.IsActive)
            ?? Application.Current?.MainWindow;
        return (owner is {IsVisible:true}?dialog.ShowDialog(owner):dialog.ShowDialog())==true ? dialog.FileNames : [];
    }

    public string? ChooseSaveFile(string title, string filter, string defaultExtension, string? suggestedFileName = null)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = filter, DefaultExt = defaultExtension, AddExtension = true, OverwritePrompt = false, FileName = suggestedFileName ?? string.Empty };
        return dialog.ShowDialog(Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public IReadOnlyList<string>? ManageQuickTools(IReadOnlyList<string> currentToolIds)
    {
        var dialog = new QuickToolsManagerWindow(currentToolIds) { Owner = Application.Current.MainWindow };
        return dialog.ShowDialog() == true ? dialog.ResultToolIds : null;
    }

    public ReferenceAdjustmentSaveChoice? ChooseReferenceAdjustmentSave(string currentName)
    {
        var dialog = new ReferenceAdjustmentSaveDialog(currentName) { Owner = Application.Current.MainWindow };
        return dialog.ShowDialog() == true ? dialog.Choice : null;
    }

    public void ShowInfo(string message) =>
        ThemedMessageDialog.Show(Application.Current.MainWindow, Branding.ProductName, message, ThemedMessageKind.Information);

    public void ShowError(string message) =>
        ThemedMessageDialog.Show(Application.Current.MainWindow, Branding.ProductName, message, ThemedMessageKind.Error);

    public bool Confirm(string message, string title) =>
        ThemedMessageDialog.Show(Application.Current.MainWindow, title, message, ThemedMessageKind.Question, confirmation: true);

    public HelpAction ShowHelp()
    {
        var dialog = new HelpWindow { Owner = Application.Current.MainWindow };
        dialog.ShowDialog();
        return dialog.SelectedAction;
    }

    public void ShowFeedback()
    {
        var dialog = new FeedbackDialog(_feedbackService) { Owner = Application.Current.MainWindow };
        dialog.ShowDialog();
    }

    public RawFileEntry? ChooseRawCandidate(IReadOnlyList<RawFileEntry> candidates)
    {
        var dialog = new CandidateSelectionWindow(candidates)
        {
            Owner = Application.Current.MainWindow
        };
        return dialog.ShowDialog() == true ? dialog.SelectedCandidate : null;
    }

    public bool ShowMediaDetails(MediaSelectionItem item, bool showAdvancedDetails)
    {
        var dialog = new MediaDetailsWindow(item, showAdvancedDetails)
        {
            Owner = Application.Current.MainWindow
        };
        dialog.ShowDialog();
        return dialog.SelectionChanged;
    }

    public void RevealFile(string path)
    {
        if (!File.Exists(path))
        {
            ShowError("文件不存在或存储设备当前不可用。");
            return;
        }

        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }
}

public sealed class WpfClipboardService : IClipboardService
{
    public string GetText()
    {
        try
        {
            return Clipboard.ContainsText() ? Clipboard.GetText(TextDataFormat.UnicodeText) : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
