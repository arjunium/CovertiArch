using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CovertiArch.Core.Models;
using CovertiArch.Core.Services;
using Microsoft.Win32;

namespace CovertiArch.App.ViewModels;

public partial class FileItemViewModel : ObservableObject
{
    public FileItem Model { get; }

    public FileItemViewModel(FileItem model)
    {
        Model = model;
        fileName = model.FileName;
        sizeDisplay = model.SizeDisplay;
        dimensionsDisplay = model.DimensionsDisplay;
        status = model.Status.ToString();
        message = model.Message ?? string.Empty;
    }

    [ObservableProperty] private string fileName;
    [ObservableProperty] private string sizeDisplay;
    [ObservableProperty] private string dimensionsDisplay;
    [ObservableProperty] private string status;
    [ObservableProperty] private string message;
    [ObservableProperty] private double progress;

    public void RefreshFromModel()
    {
        SizeDisplay = Model.SizeDisplay;
        DimensionsDisplay = Model.DimensionsDisplay;
        Status = Model.Status.ToString();
        Message = Model.Message ?? string.Empty;
        Progress = Model.Progress;
    }
}

public partial class ToolOption : ObservableObject
{
    public ToolOption(ToolKind kind, string name, string description)
    {
        Kind = kind;
        Name = name;
        Description = description;
    }
    public ToolKind Kind { get; }
    public string Name { get; }
    public string Description { get; }
}

public partial class MainViewModel : ObservableObject
{
    private readonly BatchProcessor _batchProcessor;
    private CancellationTokenSource? _cts;

    public ObservableCollection<ToolOption> Tools { get; } = new();
    public ObservableCollection<FileItemViewModel> Files { get; } = new();
    public ObservableCollection<string> OutputFormats { get; } = new(new[] { "JPG", "PNG", "WebP" });

    [ObservableProperty] private ToolOption? selectedTool;
    [ObservableProperty] private string outputFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "CovertiArch Output");
    [ObservableProperty] private string selectedOutputFormat = "JPG";
    [ObservableProperty] private int jpgQuality = 90;
    [ObservableProperty] private int webpQuality = 90;
    [ObservableProperty] private double overallProgress;
    [ObservableProperty] private string statusText = "Ready.";
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private bool canCancel;

    public bool IsJpgOptionsVisible => SelectedOutputFormat == "JPG";
    public bool IsWebpOptionsVisible => SelectedOutputFormat == "WebP";

    public MainViewModel() : this(new MagickImageProcessor()) { }

    public MainViewModel(IImageProcessor processor)
    {
        _batchProcessor = new BatchProcessor(processor);
        Tools.Add(new ToolOption(ToolKind.Convert, "Convert", "Convert images between formats"));
        Tools.Add(new ToolOption(ToolKind.Compress, "Compress (coming next)", "Phase 2"));
        Tools.Add(new ToolOption(ToolKind.Resize, "Resize (coming next)", "Phase 3"));
        Tools.Add(new ToolOption(ToolKind.ImagesToPdf, "Images to PDF (coming next)", "Phase 4"));
        SelectedTool = Tools[0];
    }

    partial void OnSelectedOutputFormatChanged(string value)
    {
        OnPropertyChanged(nameof(IsJpgOptionsVisible));
        OnPropertyChanged(nameof(IsWebpOptionsVisible));
    }

    [RelayCommand]
    private void BrowseOutputFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select output folder",
            InitialDirectory = Directory.Exists(OutputFolder) ? OutputFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
        };
        if (dialog.ShowDialog() == true)
        {
            OutputFolder = dialog.FolderName;
        }
    }

    [RelayCommand]
    private void AddFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select images",
            Multiselect = true,
            Filter = "Images|*.jpg;*.jpeg;*.png;*.webp;*.heic|All files|*.*"
        };
        if (dialog.ShowDialog() == true)
        {
            AddPaths(dialog.FileNames);
        }
    }

    [RelayCommand]
    private void ClearList()
    {
        if (IsBusy) return;
        Files.Clear();
        OverallProgress = 0;
        StatusText = "Ready.";
    }

    [RelayCommand]
    private void RemoveSelected(FileItemViewModel? item)
    {
        if (IsBusy || item == null) return;
        Files.Remove(item);
    }

    public void AddPaths(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                var files = Directory.EnumerateFiles(path)
                    .Where(f => MagickImageProcessor.SupportedInputExtensions.Contains(Path.GetExtension(f)));
                foreach (var f in files) AddSingleFile(f);
            }
            else
            {
                AddSingleFile(path);
            }
        }
    }

    private void AddSingleFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!File.Exists(path)) return;
        string ext = Path.GetExtension(path);
        if (!MagickImageProcessor.SupportedInputExtensions.Contains(ext)) return;
        if (Files.Any(f => string.Equals(f.Model.SourcePath, path, StringComparison.OrdinalIgnoreCase))) return;

        var model = new FileItem { SourcePath = path, Status = FileWorkStatus.Pending };
        try
        {
            var info = _batchProcessor.ReadInfo(path);
            model.SizeBytes = info.SizeBytes;
            model.Width = info.Width;
            model.Height = info.Height;
        }
        catch (Exception ex)
        {
            model.SizeBytes = new FileInfo(path).Length;
            model.Status = FileWorkStatus.Failed;
            model.Message = "Could not read image: " + ex.Message;
        }

        Files.Add(new FileItemViewModel(model));
    }

    [RelayCommand(CanExecute = nameof(CanProcess))]
    private async Task ProcessAsync()
    {
        if (IsBusy) return;
        if (SelectedTool?.Kind != ToolKind.Convert)
        {
            StatusText = "This tool is not implemented yet (coming in a later phase).";
            return;
        }
        if (Files.Count == 0)
        {
            StatusText = "Add some images first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(OutputFolder))
        {
            StatusText = "Choose an output folder.";
            return;
        }

        IsBusy = true;
        CanCancel = true;
        ProcessCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        _cts = new CancellationTokenSource();
        OverallProgress = 0;
        StatusText = "Processing...";

        var settings = new ConvertSettings
        {
            Format = SelectedOutputFormat switch
            {
                "PNG" => OutputImageFormat.Png,
                "WebP" => OutputImageFormat.WebP,
                _ => OutputImageFormat.Jpg
            },
            JpgQuality = JpgQuality,
            WebPQuality = WebpQuality
        };

        var options = new BatchOptions
        {
            Tool = ToolKind.Convert,
            OutputDirectory = OutputFolder,
            Convert = settings
        };

        var modelToVm = Files.ToDictionary(vm => vm.Model, vm => vm);

        var progress = new Progress<BatchItemUpdate>(update =>
        {
            var vm = Files.FirstOrDefault(f => string.Equals(f.Model.SourcePath, update.SourcePath, StringComparison.OrdinalIgnoreCase));
            if (vm != null)
            {
                vm.Model.Progress = update.Progress;
                vm.RefreshFromModel();
            }
        });

        try
        {
            var outcome = await _batchProcessor.RunAsync(
                Files.Select(f => f.Model).ToList(),
                options,
                _cts.Token,
                progress,
                item =>
                {
                    if (modelToVm.TryGetValue(item, out var vm))
                        System.Windows.Application.Current?.Dispatcher.Invoke(vm.RefreshFromModel);
                });

            OverallProgress = 100;
            StatusText = outcome.Canceled
                ? $"Canceled. {outcome.Succeeded} succeeded, {outcome.Failed} failed."
                : $"Finished. {outcome.Succeeded} succeeded, {outcome.Failed} failed. Output: {OutputFolder}";
        }
        finally
        {
            IsBusy = false;
            CanCancel = false;
            _cts.Dispose();
            _cts = null;
            ProcessCommand.NotifyCanExecuteChanged();
            CancelCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanProcess() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCancelNow))]
    private void Cancel()
    {
        _cts?.Cancel();
        StatusText = "Canceling...";
    }

    private bool CanCancelNow() => CanCancel;
}
