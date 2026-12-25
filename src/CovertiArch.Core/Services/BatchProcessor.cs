using CovertiArch.Core.Models;

namespace CovertiArch.Core.Services;

public sealed class BatchOptions
{
    public ToolKind Tool { get; set; } = ToolKind.Convert;
    public string OutputDirectory { get; set; } = string.Empty;
    public ConvertSettings Convert { get; set; } = new();
    public CompressSettings Compress { get; set; } = new();
    public ResizeSettings Resize { get; set; } = new();
    public PdfSettings Pdf { get; set; } = new();
    public string SplitRanges { get; set; } = "";
    public OfficeEngine OfficeEngine { get; set; }
    public Func<string, CancellationToken, Task<ProcessResult>>? EditDocument { get; set; }
}

public sealed class BatchItemUpdate
{
    public required string SourcePath { get; init; }
    public FileWorkStatus Status { get; init; }
    public double Progress { get; init; }
    public string? Message { get; init; }
    public string? OutputPath { get; init; }
}

public sealed class BatchOutcome
{
    public int Succeeded { get; init; }
    public int Failed { get; init; }
    public bool Canceled { get; init; }
}

public sealed class BatchProcessor
{
    private readonly IImageProcessor _processor;

    public BatchProcessor(IImageProcessor processor)
    {
        _processor = processor;
    }

    public ImageInfo ReadInfo(string path) => _processor.ReadInfo(path);

    public Task<BatchOutcome> RunAsync(
        IReadOnlyList<FileItem> items,
        BatchOptions options,
        CancellationToken cancellationToken,
        IProgress<BatchItemUpdate>? progress = null,
        Action<FileItem>? itemUpdated = null,
        IProgress<double>? overallProgress = null)
    {
        if (options.Tool == ToolKind.ImagesToPdf)
            return RunPdfAsync(items, options, cancellationToken, itemUpdated, overallProgress);

        return RunPerFileAsync(items, options, cancellationToken, progress, itemUpdated, overallProgress);
    }

    private async Task<BatchOutcome> RunPerFileAsync(
        IReadOnlyList<FileItem> items,
        BatchOptions options,
        CancellationToken cancellationToken,
        IProgress<BatchItemUpdate>? progress,
        Action<FileItem>? itemUpdated,
        IProgress<double>? overallProgress)
    {
        int succeeded = 0, failed = 0;
        bool canceled = false;

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (item.Status == FileWorkStatus.Failed && item.Message?.StartsWith("Could not read image") == true)
                {
                    failed++;
                    continue;
                }

                item.Status = FileWorkStatus.Processing;
                item.OutputPath = null;
                item.Message = "Processing...";
                item.Progress = 0;
                itemUpdated?.Invoke(item);
                progress?.Report(new BatchItemUpdate { SourcePath = item.SourcePath, Status = FileWorkStatus.Processing, Progress = 0, Message = "Processing..." });

                int index = i;
                var itemProgress = progress == null && overallProgress == null ? null : new Progress<double>(p =>
                {
                    if (item.Status != FileWorkStatus.Processing) return;
                    item.Progress = p * 100.0;
                    overallProgress?.Report((index + p) / items.Count * 100.0);
                    progress?.Report(new BatchItemUpdate { SourcePath = item.SourcePath, Status = FileWorkStatus.Processing, Progress = item.Progress });
                    itemUpdated?.Invoke(item);
                });

                ProcessResult result = options.Tool switch
                {
                    ToolKind.OfficeToPdf => await OfficePdf.ConvertAsync(item.SourcePath, options.OutputDirectory, options.OfficeEngine, cancellationToken),
                    _ when OfficePdf.Supports(item.SourcePath) => ProcessResult.Fail("Choose Office to PDF for this document."),
                    ToolKind.SplitPdf => await Task.Run(() => PdfEditor.Split(item.SourcePath, options.OutputDirectory, options.SplitRanges, cancellationToken, itemProgress), cancellationToken),
                    ToolKind.EditPdf or ToolKind.CropPdf when options.EditDocument != null => await options.EditDocument(item.SourcePath, cancellationToken),
                    ToolKind.Convert => await _processor.ConvertAsync(item.SourcePath, options.OutputDirectory, options.Convert, cancellationToken, itemProgress),
                    ToolKind.Compress => await _processor.CompressToTargetSizeAsync(item.SourcePath, options.OutputDirectory, options.Compress, cancellationToken, itemProgress),
                    ToolKind.Resize => await _processor.ResizeAsync(item.SourcePath, options.OutputDirectory, options.Resize, cancellationToken, itemProgress),
                    _ => ProcessResult.Fail("This tool is not yet implemented.")
                };

                if (result.Success)
                {
                    item.Status = FileWorkStatus.Done;
                    item.OutputPath = result.OutputPath;
                    item.Message = result.OutputCount == 0 ? "Already within target. Original kept." :
                        result.ImageOnlyPdf ? "Image-only PDF: " + Path.GetFileName(result.OutputPath) :
                        result.OutputCount > 1
                        ? $"Saved {result.OutputCount} files, starting with {Path.GetFileName(result.OutputPath)}"
                        : "Saved: " + Path.GetFileName(result.OutputPath!);
                    item.Progress = 100;
                    succeeded++;
                }
                else
                {
                    item.Status = FileWorkStatus.Failed;
                    item.Message = result.Error;
                    item.Progress = 0;
                    failed++;
                }

                itemUpdated?.Invoke(item);
                progress?.Report(new BatchItemUpdate
                {
                    SourcePath = item.SourcePath,
                    Status = item.Status,
                    Progress = item.Progress,
                    Message = item.Message,
                    OutputPath = item.OutputPath
                });
            }
            catch (OperationCanceledException)
            {
                canceled = true;
                item.Status = FileWorkStatus.Failed;
                item.Message = "Canceled.";
                itemUpdated?.Invoke(item);
                failed++;
            }
            catch (Exception ex)
            {
                // One failed file must never stop the batch.
                failed++;
                item.Status = FileWorkStatus.Failed;
                item.Message = ex.Message;
                itemUpdated?.Invoke(item);
            }

            overallProgress?.Report((double)(i + 1) / items.Count * 100.0);
        }

        // Mark still-pending items if cancellation happened between iterations.
        if (canceled)
        {
            foreach (var item in items.Where(i => i.Status == FileWorkStatus.Pending || i.Status == FileWorkStatus.Processing))
            {
                item.Status = FileWorkStatus.Failed;
                item.Message = "Canceled.";
                itemUpdated?.Invoke(item);
            }
        }

        return new BatchOutcome { Succeeded = succeeded, Failed = failed, Canceled = canceled || cancellationToken.IsCancellationRequested };
    }

    private async Task<BatchOutcome> RunPdfAsync(
        IReadOnlyList<FileItem> items,
        BatchOptions options,
        CancellationToken cancellationToken,
        Action<FileItem>? itemUpdated,
        IProgress<double>? overallProgress)
    {
        foreach (var item in items)
        {
            item.Status = FileWorkStatus.Processing;
            item.OutputPath = null;
            item.Message = "Adding to PDF...";
            item.Progress = 0;
            itemUpdated?.Invoke(item);
        }

        PdfResult result;
        try
        {
            var pdfProgress = overallProgress == null ? null : new Progress<double>(p => overallProgress.Report(p * 100));
            result = await _processor.CreatePdfAsync(
                items.Select(i => i.SourcePath).ToList(),
                options.OutputDirectory,
                options.Pdf,
                cancellationToken,
                pdfProgress);
        }
        catch (OperationCanceledException)
        {
            foreach (var item in items)
            {
                item.Status = FileWorkStatus.Failed;
                item.Message = "Canceled.";
                itemUpdated?.Invoke(item);
            }
            overallProgress?.Report(100);
            return new BatchOutcome { Succeeded = 0, Failed = items.Count, Canceled = true };
        }

        var skipped = result.Skipped.ToDictionary(s => s.SourcePath, StringComparer.OrdinalIgnoreCase);
        int succeeded = 0, failed = 0;

        foreach (var item in items)
        {
            if (skipped.TryGetValue(item.SourcePath, out var skip))
            {
                item.Status = FileWorkStatus.Failed;
                item.Message = skip.Error;
                failed++;
            }
            else if (result.Success)
            {
                item.Status = FileWorkStatus.Done;
                item.OutputPath = result.OutputPath;
                item.Message = "In PDF: " + Path.GetFileName(result.OutputPath!);
                item.Progress = 100;
                succeeded++;
            }
            else
            {
                item.Status = FileWorkStatus.Failed;
                item.Message = result.Error;
                failed++;
            }
            itemUpdated?.Invoke(item);
        }

        overallProgress?.Report(100);
        bool canceled = result.Error == "Canceled." || cancellationToken.IsCancellationRequested;
        return new BatchOutcome { Succeeded = succeeded, Failed = failed, Canceled = canceled };
    }
}
