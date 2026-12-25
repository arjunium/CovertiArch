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
    public string Glyph => Kind switch
    {
        ToolKind.Convert => "\uE8AB", ToolKind.Compress => "\uE73F", ToolKind.Resize => "\uE799",
        ToolKind.ImagesToPdf => "\uE8B3", ToolKind.SplitPdf => "\uE8C6", ToolKind.EditPdf => "\uE70F",
        ToolKind.CropPdf => "\uE7A8", _ => "\uE8A5"
    };
    public string Accent => (Application.Current is App { DarkMode: true }) ? Kind switch
    {
        ToolKind.Convert => "#89BCFF", ToolKind.Compress => "#C8A2FF", ToolKind.Resize => "#64DFE6",
        ToolKind.ImagesToPdf => "#FF92AE", ToolKind.SplitPdf => "#FFAE87", ToolKind.EditPdf => "#91C3FF",
        ToolKind.CropPdf => "#C7A5FF", _ => "#73E1AF"
    } : Kind switch
    {
        ToolKind.Convert => "#215DDD", ToolKind.Compress => "#8041C4", ToolKind.Resize => "#087E86",
        ToolKind.ImagesToPdf => "#B42C53", ToolKind.SplitPdf => "#C44A24", ToolKind.EditPdf => "#235CCA",
        ToolKind.CropPdf => "#7950BD", _ => "#067C53"
    };
    public void RefreshAccent() => OnPropertyChanged(nameof(Accent));
}

public partial class MainViewModel : ObservableObject
{
    private readonly BatchProcessor _batchProcessor;
    private CancellationTokenSource? _cts;

    public ObservableCollection<ToolOption> Tools { get; } = new();
    public ObservableCollection<FileItemViewModel> Files { get; } = new();
    public ObservableCollection<string> OutputFormats { get; } = new(new[] { "JPG", "PNG", "WebP" });
    public IReadOnlyList<int> CompressPresets { get; } = CompressSettings.Presets;
    public ObservableCollection<string> ResizeUnits { get; } = new(new[] { "Pixels", "Centimeters", "Inches" });
    public ObservableCollection<string> ResizeOutputFormats { get; } = new(new[] { "Keep original", "JPG", "PNG", "WebP" });

    [ObservableProperty] private ToolOption? selectedTool;
    [ObservableProperty] private bool darkMode = Application.Current is App { DarkMode: true };

    partial void OnDarkModeChanged(bool value)
    {
        if (Application.Current is App app && !app.SetDarkMode(value))
            StatusText = "Theme changed for this session. Could not save the preference.";
        foreach (var tool in Tools) tool.RefreshAccent();
    }
    [ObservableProperty] private string outputFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "CovertiArch Output");
    [ObservableProperty] private string selectedOutputFormat = "JPG";
    [ObservableProperty] private int jpgQuality = 90;
    [ObservableProperty] private int webpQuality = 90;
    [ObservableProperty] private string pdfDpi = "150";
    [ObservableProperty] private string compressMaxSizeKb = "100";
    [ObservableProperty] private bool allowImageOnlyPdf = true;
    [ObservableProperty] private string selectedResizeUnit = "Pixels";
    [ObservableProperty] private double resizeWidth = 800;
    [ObservableProperty] private double resizeHeight = 0;
    [ObservableProperty] private double resizeDpi = 300;
    [ObservableProperty] private bool resizeLockAspectRatio = true;
    [ObservableProperty] private string selectedResizeOutputFormat = "Keep original";
    [ObservableProperty] private int resizeQuality = 90;
    [ObservableProperty] private string pdfOutputFileName = "images.pdf";
    [ObservableProperty] private int pdfQuality = 90;
    [ObservableProperty] private string splitRanges = "";
    [ObservableProperty] private int engineIndex;
    public string[] Engines { get; } = ["Automatic", "Microsoft Office", "LibreOffice"];
    [ObservableProperty] private double overallProgress;
    [ObservableProperty] private string statusText = "Ready.";
    [ObservableProperty] private bool isBusy;
    [ObservableProperty] private bool canCancel;

    public bool IsJpgOptionsVisible => SelectedOutputFormat == "JPG";
    public bool IsWebpOptionsVisible => SelectedOutputFormat == "WebP";
    public bool IsConvertSettingsVisible => SelectedTool?.Kind == ToolKind.Convert;
    public bool IsCompressSettingsVisible => SelectedTool?.Kind == ToolKind.Compress;
    public bool IsResizeSettingsVisible => SelectedTool?.Kind == ToolKind.Resize;
    public bool IsPdfSettingsVisible => SelectedTool?.Kind == ToolKind.ImagesToPdf;
    public bool IsSplit => SelectedTool?.Kind == ToolKind.SplitPdf;
    public bool IsEditor => SelectedTool?.Kind is ToolKind.EditPdf or ToolKind.CropPdf;
    public bool IsOffice => SelectedTool?.Kind == ToolKind.OfficeToPdf;
    public string ProcessLabel => IsEditor ? "Open editor" : "Process";
    public string DropTitle => IsOffice ? "Drop Office documents here" :
        IsEditor || IsSplit ? "Drop PDFs here" : SelectedTool?.Kind == ToolKind.Resize ? "Drop images here" : "Drop images or PDFs here";
    public string FileHint => IsOffice ? "DOC, DOCX, XLS, XLSX, PPT, PPTX" :
        IsEditor || IsSplit ? "PDF documents" : "JPG, PNG, WebP, HEIC" + (SelectedTool?.Kind == ToolKind.Resize ? "" : ", PDF");

    public MainViewModel() : this(new MagickImageProcessor()) { }

    public MainViewModel(IImageProcessor processor)
    {
        _batchProcessor = new BatchProcessor(processor);
        Tools.Add(new ToolOption(ToolKind.Convert, "Convert", "Images or PDF pages to JPG, PNG or WebP"));
        Tools.Add(new ToolOption(ToolKind.Compress, "Compress", "Set a KB limit per image or PDF"));
        Tools.Add(new ToolOption(ToolKind.Resize, "Resize", "Pixels, cm or inches, with DPI and aspect lock"));
        Tools.Add(new ToolOption(ToolKind.ImagesToPdf, "Merge to PDF", "Combine images and PDFs in list order"));
        Tools.Add(new ToolOption(ToolKind.SplitPdf, "Split PDF", "Extract ranges or save each page as a PDF"));
        Tools.Add(new ToolOption(ToolKind.EditPdf, "Edit PDF", "Arrange pages, edit text and annotate"));
        Tools.Add(new ToolOption(ToolKind.CropPdf, "Crop PDF", "Trim one page or apply a crop to all pages"));
        Tools.Add(new ToolOption(ToolKind.OfficeToPdf, "Office to PDF", "Convert Word, Excel and PowerPoint files"));
        SelectedTool = Tools[0];
    }

    partial void OnSelectedOutputFormatChanged(string value)
    {
        OnPropertyChanged(nameof(IsJpgOptionsVisible));
        OnPropertyChanged(nameof(IsWebpOptionsVisible));
    }

    partial void OnSelectedToolChanged(ToolOption? value)
    {
        OnPropertyChanged(nameof(IsConvertSettingsVisible));
        OnPropertyChanged(nameof(IsCompressSettingsVisible));
        OnPropertyChanged(nameof(IsResizeSettingsVisible));
        OnPropertyChanged(nameof(IsPdfSettingsVisible));
        foreach (var property in new[] { nameof(IsSplit), nameof(IsEditor), nameof(IsOffice), nameof(ProcessLabel), nameof(DropTitle), nameof(FileHint) })
            OnPropertyChanged(property);
    }

    [RelayCommand]
    private void SetCompressPreset(int kb)
    {
        CompressMaxSizeKb = kb.ToString();
    }

    [RelayCommand]
    private void MoveUp(FileItemViewModel? item) => MoveBy(item, -1);

    [RelayCommand]
    private void MoveDown(FileItemViewModel? item) => MoveBy(item, 1);

    private void MoveBy(FileItemViewModel? item, int delta)
    {
        if (IsBusy || item == null) return;
        int index = Files.IndexOf(item);
        int target = index + delta;
        if (index < 0 || target < 0 || target >= Files.Count) return;
        Files.Move(index, target);
    }

    public void MoveItem(FileItemViewModel? dragged, FileItemViewModel? target)
    {
        if (IsBusy || dragged == null || target == null || ReferenceEquals(dragged, target)) return;
        int from = Files.IndexOf(dragged);
        int to = Files.IndexOf(target);
        if (from < 0 || to < 0) return;
        Files.Move(from, to);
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
            Title = "Select files",
            Multiselect = true,
            Filter = IsOffice ? "Office documents|*.doc;*.docx;*.xls;*.xlsx;*.ppt;*.pptx" :
                IsEditor || IsSplit ? "PDF documents|*.pdf" :
                "Images and PDFs|*.jpg;*.jpeg;*.png;*.webp;*.heic;*.pdf|PDF documents|*.pdf|All files|*.*"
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
        if (IsBusy) return;
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                var files = Directory.EnumerateFiles(path).Where(f => IsOffice ? OfficePdf.Supports(f) :
                    IsEditor || IsSplit ? Path.GetExtension(f).Equals(".pdf", StringComparison.OrdinalIgnoreCase) :
                    MagickImageProcessor.SupportedInputExtensions.Contains(Path.GetExtension(f)));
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
        if (!MagickImageProcessor.SupportedInputExtensions.Contains(ext) && !OfficePdf.Supports(path)) return;
        if (Files.Any(f => string.Equals(f.Model.SourcePath, path, StringComparison.OrdinalIgnoreCase))) return;

        var model = new FileItem { SourcePath = path, Status = FileWorkStatus.Pending };
        try
        {
            var info = OfficePdf.Supports(path) ? new ImageInfo(new FileInfo(path).Length, 0, 0) : _batchProcessor.ReadInfo(path);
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
        var tool = SelectedTool?.Kind;
        if (tool == null) return;
        if (Files.Count == 0)
        {
            StatusText = "Add files first.";
            return;
        }
        if (string.IsNullOrWhiteSpace(OutputFolder))
        {
            StatusText = "Choose an output folder.";
            return;
        }
        int.TryParse(PdfDpi, out int dpi);
        if (tool == ToolKind.Convert && dpi is < 36 or > 600 &&
            Files.Any(f => Path.GetExtension(f.FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase)))
        {
            StatusText = "Enter a PDF resolution from 36 to 600 DPI.";
            return;
        }
        int.TryParse(CompressMaxSizeKb, out int maxKb);
        if (tool == ToolKind.Compress && maxKb < 1)
        {
            StatusText = "Enter a max size of at least 1 KB.";
            return;
        }
        if (tool == ToolKind.Resize && ResizeDpi <= 0)
        {
            StatusText = "Enter a DPI greater than 0.";
            return;
        }
        if (tool == ToolKind.ImagesToPdf && string.IsNullOrWhiteSpace(PdfOutputFileName))
        {
            StatusText = "Enter a PDF file name.";
            return;
        }

        IsBusy = true;
        CanCancel = true;
        ProcessCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        _cts = new CancellationTokenSource();
        OverallProgress = 0;
        StatusText = "Processing...";

        string folder = OutputFolder;
        var options = new BatchOptions
        {
            Tool = tool.Value,
            OutputDirectory = folder,
            SplitRanges = SplitRanges,
            OfficeEngine = (OfficeEngine)EngineIndex,
            EditDocument = async (source, token) =>
            {
                var editor = await Task.Run(() => new PdfEditor(source), token);
                token.ThrowIfCancellationRequested();
                bool crop = tool == ToolKind.CropPdf;
                string name = Path.GetFileNameWithoutExtension(source) + (crop ? "_cropped.pdf" : "_edited.pdf");
                var model = new EditorViewModel(editor, Path.Combine(folder, name), token);
                var window = new EditorWindow(model, crop) { Owner = Application.Current.MainWindow, Title = Path.GetFileName(source) };
                window.ShowDialog();
                return model.Result ?? ProcessResult.Fail("Skipped without saving.");
            },
            Convert = new ConvertSettings
            {
                Format = SelectedOutputFormat switch
                {
                    "PNG" => OutputImageFormat.Png,
                    "WebP" => OutputImageFormat.WebP,
                    _ => OutputImageFormat.Jpg
                },
                JpgQuality = JpgQuality,
                PdfDpi = dpi,
                WebPQuality = WebpQuality
            },
            Compress = new CompressSettings { MaxSizeKb = maxKb, AllowImageOnlyPdf = AllowImageOnlyPdf },
            Resize = new ResizeSettings
            {
                Unit = SelectedResizeUnit switch
                {
                    "Centimeters" => ResizeUnit.Centimeters,
                    "Inches" => ResizeUnit.Inches,
                    _ => ResizeUnit.Pixels
                },
                Width = ResizeWidth,
                Height = ResizeHeight,
                Dpi = ResizeDpi,
                LockAspectRatio = ResizeLockAspectRatio,
                Format = SelectedResizeOutputFormat switch
                {
                    "JPG" => OutputImageFormat.Jpg,
                    "PNG" => OutputImageFormat.Png,
                    "WebP" => OutputImageFormat.WebP,
                    _ => null
                },
                Quality = ResizeQuality
            },
            Pdf = new PdfSettings
            {
                OutputFileName = PdfOutputFileName,
                Quality = PdfQuality
            }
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

        var overall = new Progress<double>(p => OverallProgress = p);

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
                },
                overall);
            StatusText = outcome.Canceled
                ? $"Canceled. {outcome.Succeeded} succeeded, {outcome.Failed} failed."
                : $"Finished. {outcome.Succeeded} succeeded, {outcome.Failed} failed. Output: {folder}";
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
