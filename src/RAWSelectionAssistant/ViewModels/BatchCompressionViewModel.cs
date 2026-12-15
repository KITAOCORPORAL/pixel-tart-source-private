using System.Collections.ObjectModel;
using System.Windows.Input;
using RAWSelectionAssistant.Core.Models;
using RAWSelectionAssistant.Core.Services.BatchCompression;
using RAWSelectionAssistant.Core.Utilities;
using RAWSelectionAssistant.Services;
using RAWSelectionAssistant.Utilities;

namespace RAWSelectionAssistant.ViewModels;

public sealed class BatchCompressionItemViewModel : ObservableObject
{
    private BatchCompressionItemState _state = BatchCompressionItemState.Failed;
    private string _statusText = "待处理";

    public BatchCompressionItemViewModel(string sourcePath) => SourcePath = Path.GetFullPath(sourcePath);
    public string SourcePath { get; }
    public string DisplayName => Path.GetFileName(SourcePath);
    public BatchCompressionItemState State
    {
        get => _state;
        internal set
        {
            if (SetProperty(ref _state, value)) OnPropertyChanged(nameof(StateText));
        }
    }
    public string StatusText { get => _statusText; internal set => SetProperty(ref _statusText, value); }
    public string StateText => State switch
    {
        BatchCompressionItemState.Completed => "已完成",
        BatchCompressionItemState.NeedsAttention => "需要处理",
        BatchCompressionItemState.PartiallyCompleted => "部分完成",
        BatchCompressionItemState.Cancelled => "已取消",
        _ => "待处理"
    };
}

public sealed class BatchCompressionViewModel : ObservableObject
{
    private readonly IBatchCompressionTaskCoordinator _coordinator;
    private readonly IDialogService _dialogs;
    private string _destinationDirectory = string.Empty;
    private int _jpegQuality = BatchCompressionDefaults.DefaultJpegQuality;
    private int _longestEdge = BatchCompressionDefaults.DefaultLongestEdge;
    private bool _preserveMetadata = true;
    private bool _preserveIccProfile = true;
    private bool _isBusy;
    private double _progress;
    private string _statusText = "添加照片并选择独立输出目录；源文件不会被覆盖。";
    private Guid? _activeTaskId;
    private Guid? _workflowProjectId;
    private BatchCompressedOutputs? _completedOutputs;
    public Guid? WorkflowProjectId=>_workflowProjectId;
    public PhotographyDeliveryBatch? LastDelivery {get;private set;}
    public ICommand CreateDeliveryCommand {get;}
    public ICommand ClearBatchCommand {get;}
    public bool AcceptWorkflowSelection(Guid? projectId,IReadOnlyList<string> paths)
    {
        if(IsBusy || (Items.Count>0 && _workflowProjectId!=projectId))
        {StatusText="工具箱仍有另一项目或运行中的批次，请完成或清空后再接收。";return false;}
        if(paths.Any(p=>string.IsNullOrWhiteSpace(p)||!Path.IsPathFullyQualified(p)))
        {StatusText="照片路径不完整，原批次保持不变。";return false;}
        var all=paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(Items.Any(x=>!all.Contains(x.SourcePath,StringComparer.OrdinalIgnoreCase)))
        {StatusText="工具箱已有另一照片集合，请先清空批次；没有混入旧照片。";return false;}
        if(all.Length==0 || all.Length>BatchCompressionDefaults.MaximumInputCount || all.Any(p=>!IsSupportedFile(p)))
        {StatusText="这批照片有离线文件或不支持的格式，请先核对成片。";return false;}
        _workflowProjectId=projectId;OnPropertyChanged(nameof(WorkflowProjectId));
        AddFiles(all);StatusText=$"已接收同一项目 {all.Length} 张成片，请选择独立压缩目录。";return true;
    }


    public BatchCompressionViewModel(IBatchCompressionTaskCoordinator coordinator, IDialogService dialogs)
    {
        _coordinator = coordinator;
        _dialogs = dialogs;
        AddFilesCommand = new RelayCommand(_ => AddFiles(), _=>!IsBusy);
        CreateDeliveryCommand=new AsyncRelayCommand(_=>CreateDeliveryAsync(),_=>!IsBusy && _completedOutputs is {Files.Count:>0});
        ClearBatchCommand=new RelayCommand(_=>{Items.Clear();_workflowProjectId=null;_completedOutputs=null;LastDelivery=null;OnPropertyChanged(nameof(WorkflowProjectId));OnPropertyChanged(nameof(LastDelivery));RaiseCommands();},_=>!IsBusy);
        ChooseDestinationCommand = new RelayCommand(_ => ChooseDestination());
        StartCommand = new AsyncRelayCommand(_ => StartAsync(), _ => CanStart);
        CancelCommand = new AsyncRelayCommand(_ => CancelAsync(), _ => _activeTaskId.HasValue);
    }

    public ObservableCollection<BatchCompressionItemViewModel> Items { get; } = [];
    public ICommand AddFilesCommand { get; }
    public ICommand ChooseDestinationCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand CancelCommand { get; }
    public string DestinationDirectory
    {
        get => _destinationDirectory;
        set
        {
            if (SetProperty(ref _destinationDirectory, value ?? string.Empty)) RaiseCommands();
        }
    }
    public int JpegQuality
    {
        get => _jpegQuality;
        set
        {
            if (SetProperty(ref _jpegQuality, Math.Clamp(value, BatchCompressionDefaults.MinimumJpegQuality,
                    BatchCompressionDefaults.MaximumJpegQuality))) RaiseCommands();
        }
    }
    public int LongestEdge
    {
        get => _longestEdge;
        set
        {
            if (SetProperty(ref _longestEdge, Math.Clamp(value, BatchCompressionDefaults.MinimumLongestEdge,
                    BatchCompressionDefaults.MaximumLongestEdge))) RaiseCommands();
        }
    }
    public bool PreserveMetadata { get => _preserveMetadata; set => SetProperty(ref _preserveMetadata, value); }
    public bool PreserveIccProfile { get => _preserveIccProfile; set => SetProperty(ref _preserveIccProfile, value); }
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value)) RaiseCommands();
        }
    }
    public double Progress { get => _progress; private set => SetProperty(ref _progress, value); }
    public string StatusText { get => _statusText; private set => SetProperty(ref _statusText, value); }
    public bool CanStart => !IsBusy && Items.Count > 0 && Directory.Exists(DestinationDirectory);

    public void AddFiles(IEnumerable<string> paths)
    {
        if(IsBusy)return;
        _completedOutputs=null;
        foreach (var path in paths.Where(IsSupportedFile).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var fullPath = Path.GetFullPath(path);
            if (Items.All(item => !string.Equals(item.SourcePath, fullPath, StringComparison.OrdinalIgnoreCase)))
                Items.Add(new BatchCompressionItemViewModel(fullPath));
        }
        RaiseCommands();
    }

    private void AddFiles()
    {
        if(_workflowProjectId.HasValue){StatusText="当前批次来自摄影项目；需要手动添加时请先清空，避免混入其他项目。";return;}
        AddFiles(_dialogs.ChooseFiles("选择要压缩的照片","照片|*.jpg;*.jpeg;*.png;*.tif;*.tiff|所有文件|*.*",true));
    }

    private void ChooseDestination()
    {
        var folder = _dialogs.ChooseOutputFolder("选择独立输出目录", DestinationDirectory);
        if (folder is not null) DestinationDirectory = folder;
    }

    private async Task StartAsync()
    {
        if (!CanStart) return;
        IsBusy = true;
        _completedOutputs=null;
        Progress = 0;
        try
        {
            var request = new BatchCompressionRequest(Items.Select(item => item.SourcePath).ToArray(),
                DestinationDirectory, new BatchCompressionOptions(JpegQuality, LongestEdge, PreserveMetadata, PreserveIccProfile),_workflowProjectId);
            _activeTaskId = await _coordinator.StartAsync(request).ConfigureAwait(true);
            var taskId = _activeTaskId.Value;
            foreach (var item in Items) item.StatusText = "已提交到任务中心";
            StatusText = "压缩任务已提交到任务中心；源文件保持不变。";
            await _coordinator.WaitForCompletionAsync(taskId).ConfigureAwait(true);
            var terminal = await _coordinator.GetTaskStateAsync(taskId).ConfigureAwait(true);
            if (terminal is { State: TaskLifecycleState.Completed })
            {
                Progress = 100;
                foreach (var item in Items) { item.State = BatchCompressionItemState.Completed; item.StatusText = "已安全生成 JPG"; }
                _completedOutputs=await _coordinator.GetOutputsAsync(taskId);
                if(_completedOutputs is null || _completedOutputs.ProjectId!=_workflowProjectId || _completedOutputs.Files.Count!=Items.Count)_completedOutputs=null;
                StatusText = $"已压缩 {Items.Count:N0} 张照片"+(_completedOutputs is null?"；此任务没有可核验交付清单。":"；可以打包并生成邮件草稿。");
            }
            else if (terminal is not null)
            {
                foreach (var item in Items) { item.State = BatchCompressionItemState.Failed; item.StatusText = "请在任务中心查看原因"; }
                StatusText = MediaTaskFailurePayload.UserSummary(terminal.LastErrorMessage, "压缩未完成，请打开任务中心查看原因。");
            }
            RaiseCommands();
        }
        catch (Exception)
        {
            StatusText = "压缩任务提交失败；请检查输出目录。";
        }
        finally
        {
            _activeTaskId=null;
            IsBusy = false;
        }
    }

    private async Task CreateDeliveryAsync()
    {
        if(IsBusy || _completedOutputs is not {} outputs)return;
        var folder=_dialogs.ChooseOutputFolder("保存交付ZIP和未发送邮件草稿",DestinationDirectory);
        if(folder is null)return;IsBusy=true;
        try
        {
            var result=await Task.Run(()=>new PhotographyDeliveryService().CreateAsync(outputs,folder,"光镜照片交付"));
            LastDelivery=result;OnPropertyChanged(nameof(LastDelivery));
            StatusText=result.MailStatus=="DraftOnly"?$"已生成 {result.Count} 张交付ZIP和未发送.eml草稿：{result.Directory}":$"已生成ZIP；附件超过20 MiB邮件预算，请使用此保存位置交付：{result.ZipPath}";
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.Cryptography.CryptographicException)
        {StatusText="交付未完成："+ex.Message;}
        finally{IsBusy=false;}
    }

    private async Task CancelAsync()
    {
        if (_activeTaskId is not Guid taskId) return;
        try
        {
            await _coordinator.CancelAsync(taskId).ConfigureAwait(true);
            await _coordinator.WaitForCompletionAsync(taskId).ConfigureAwait(true);
            StatusText = "已请求安全取消；已完成输出会保留，临时文件会清理。";
        }
        catch (KeyNotFoundException)
        {
            StatusText = "任务已经结束，请在任务中心查看结果。";
        }
        finally
        {
            _activeTaskId = null;
            RaiseCommands();
        }
    }

    private static bool IsSupportedFile(string path) =>
        File.Exists(path) && BatchCompressionDefaults.SupportedExtensions.Contains(Path.GetExtension(path));

    private void RaiseCommands()
    {
        (AddFilesCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (CreateDeliveryCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (ClearBatchCommand as RelayCommand)?.RaiseCanExecuteChanged();
        (StartCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        (CancelCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }
}
