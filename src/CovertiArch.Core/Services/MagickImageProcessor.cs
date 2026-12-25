using CovertiArch.Core.Models;
using ImageMagick;

namespace CovertiArch.Core.Services;

public interface IImageProcessor
{
    ImageInfo ReadInfo(string path);
    Task<ProcessResult> ConvertAsync(string sourcePath, string outputDirectory, ConvertSettings settings, CancellationToken cancellationToken, IProgress<double>? progress = null);
    Task<ProcessResult> CompressToTargetSizeAsync(string sourcePath, string outputDirectory, CompressSettings settings, CancellationToken cancellationToken, IProgress<double>? progress = null);
    Task<ProcessResult> ResizeAsync(string sourcePath, string outputDirectory, ResizeSettings settings, CancellationToken cancellationToken, IProgress<double>? progress = null);
    Task<PdfResult> CreatePdfAsync(IReadOnlyList<string> sourcePaths, string outputDirectory, PdfSettings settings, CancellationToken cancellationToken, IProgress<double>? progress = null);
}

public sealed class MagickImageProcessor : IImageProcessor
{
    public static readonly HashSet<string> SupportedInputExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".heic", ".pdf"
    };

    public ImageInfo ReadInfo(string path)
    {
        if (PdfFiles.IsPdf(path)) return new ImageInfo(new FileInfo(path).Length, 0, 0);
        using var image = new MagickImage(path);
        image.AutoOrient();
        return new ImageInfo(new FileInfo(path).Length, (int)image.Width, (int)image.Height);
    }

    public Task<ProcessResult> ConvertAsync(string sourcePath, string outputDirectory, ConvertSettings settings, CancellationToken cancellationToken, IProgress<double>? progress = null)
    {
        if (PdfFiles.IsPdf(sourcePath))
            return Task.Run(() => PdfFiles.RenderAsync(sourcePath, outputDirectory, settings, cancellationToken, progress));
        return Task.Run(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(outputDirectory);

                var ext = settings.Format switch
                {
                    OutputImageFormat.Jpg => ".jpg",
                    OutputImageFormat.Png => ".png",
                    OutputImageFormat.WebP => ".webp",
                    _ => ".jpg"
                };

                string baseName = FileNameUtil.SanitizeFileName(Path.GetFileNameWithoutExtension(sourcePath));
                string desired = Path.Combine(outputDirectory, baseName + ext);
                string outputPath = FileNameUtil.GetUniquePath(desired);

                progress?.Report(0.1);
                using var image = new MagickImage(sourcePath);
                cancellationToken.ThrowIfCancellationRequested();

                image.AutoOrient();
                progress?.Report(0.4);

                if (settings.Format == OutputImageFormat.Jpg)
                {
                    // Respect transparency by flattening onto white when converting to JPG.
                    image.BackgroundColor = MagickColors.White;
                    image.Alpha(AlphaAction.Remove);
                    image.Format = MagickFormat.Jpeg;
                    image.Quality = (uint)Math.Clamp(settings.JpgQuality, 1, 100);
                }
                else if (settings.Format == OutputImageFormat.Png)
                {
                    image.Format = MagickFormat.Png;
                }
                else if (settings.Format == OutputImageFormat.WebP)
                {
                    image.Format = MagickFormat.WebP;
                    image.Quality = (uint)Math.Clamp(settings.WebPQuality, 1, 100);
                }

                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(0.8);
                image.Write(outputPath);
                progress?.Report(1.0);

                return ProcessResult.Ok(outputPath);
            }
            catch (OperationCanceledException)
            {
                return ProcessResult.Fail("Canceled.");
            }
            catch (Exception ex)
            {
                return ProcessResult.Fail(ex.Message);
            }
        }, cancellationToken);
    }

    public Task<ProcessResult> CompressToTargetSizeAsync(
        string sourcePath,
        string outputDirectory,
        CompressSettings settings,
        CancellationToken cancellationToken,
        IProgress<double>? progress = null)
    {
        if (PdfFiles.IsPdf(sourcePath))
            return Task.Run(() => PdfFiles.CompressAsync(sourcePath, outputDirectory, settings, cancellationToken, progress));
        return Task.Run(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(outputDirectory);

                int minQuality = Math.Clamp(settings.MinimumQuality, 1, 100);
                long maxBytes = settings.MaxBytes;
                double scaleStep = Math.Clamp(settings.ScaleStep, 0.1, 0.99);

                progress?.Report(0.05);
                using var image = new MagickImage(sourcePath);
                cancellationToken.ThrowIfCancellationRequested();

                image.AutoOrient();
                image.BackgroundColor = MagickColors.White;
                image.Alpha(AlphaAction.Remove);
                image.Format = MagickFormat.Jpeg;
                image.Strip(); // remove metadata/profiles to maximize size budget for pixels

                byte[] Encode(int q)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    image.Quality = (uint)q;
                    using var ms = new MemoryStream();
                    image.Write(ms);
                    return ms.ToArray();
                }

                int step = 0;
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress?.Report(Math.Min(0.9, 0.1 + step * 0.1));

                    byte[] minBytes = Encode(minQuality);
                    if (minBytes.Length <= maxBytes)
                    {
                        var (bestBytes, quality) = TargetSizeOptimizer.FindHighestFittingQuality(
                            minBytes, minQuality, maxBytes, Encode);

                        string baseName = FileNameUtil.SanitizeFileName(Path.GetFileNameWithoutExtension(sourcePath));
                        string desired = Path.Combine(outputDirectory, baseName + ".jpg");
                        string outputPath = FileNameUtil.GetUniquePath(desired);
                        File.WriteAllBytes(outputPath, bestBytes);
                        progress?.Report(1.0);
                        return ProcessResult.Ok(outputPath);
                    }

                    // Quality would have to drop below the floor: reduce dimensions step by step.
                    uint curW = image.Width;
                    uint curH = image.Height;
                    uint newW = Math.Max(1, (uint)Math.Round(curW * scaleStep));
                    uint newH = Math.Max(1, (uint)Math.Round(curH * scaleStep));
                    if (newW == curW && newH == curH)
                    {
                        newW = Math.Max(1, curW - 1);
                        newH = Math.Max(1, curH - 1);
                    }

                    if (curW == 1 && curH == 1)
                    {
                        return ProcessResult.Fail($"Cannot fit into {settings.MaxSizeKb} KB even at 1x1 with quality {minQuality}.");
                    }

                    image.Resize(new MagickGeometry(newW, newH) { IgnoreAspectRatio = true });
                    step++;
                }
            }
            catch (OperationCanceledException)
            {
                return ProcessResult.Fail("Canceled.");
            }
            catch (Exception ex)
            {
                return ProcessResult.Fail(ex.Message);
            }
        }, cancellationToken);
    }

    public Task<ProcessResult> ResizeAsync(
        string sourcePath,
        string outputDirectory,
        ResizeSettings settings,
        CancellationToken cancellationToken,
        IProgress<double>? progress = null)
    {
        if (PdfFiles.IsPdf(sourcePath))
            return Task.FromResult(ProcessResult.Fail("Use Convert to export PDF pages before resizing."));
        return Task.Run(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(outputDirectory);

                progress?.Report(0.05);
                using var image = new MagickImage(sourcePath);
                cancellationToken.ThrowIfCancellationRequested();

                image.AutoOrient();
                var target = ResizeCalculator.Calculate((int)image.Width, (int)image.Height, settings);

                image.Resize(new MagickGeometry((uint)target.Width, (uint)target.Height)
                {
                    IgnoreAspectRatio = target.IgnoreAspectRatio
                });
                progress?.Report(0.5);

                var outputFormat = settings.Format ?? DetectFormat(sourcePath);
                string ext = outputFormat switch
                {
                    OutputImageFormat.Png => ".png",
                    OutputImageFormat.WebP => ".webp",
                    _ => ".jpg"
                };

                if (outputFormat == OutputImageFormat.Jpg)
                {
                    image.BackgroundColor = MagickColors.White;
                    image.Alpha(AlphaAction.Remove);
                    image.Format = MagickFormat.Jpeg;
                    image.Quality = (uint)Math.Clamp(settings.Quality, 1, 100);
                }
                else if (outputFormat == OutputImageFormat.Png)
                {
                    image.Format = MagickFormat.Png;
                }
                else if (outputFormat == OutputImageFormat.WebP)
                {
                    image.Format = MagickFormat.WebP;
                    image.Quality = (uint)Math.Clamp(settings.Quality, 1, 100);
                }

                image.Density = new Density(settings.Dpi, settings.Dpi, DensityUnit.PixelsPerInch);

                string baseName = FileNameUtil.SanitizeFileName(Path.GetFileNameWithoutExtension(sourcePath));
                string desired = Path.Combine(outputDirectory, baseName + ext);
                string outputPath = FileNameUtil.GetUniquePath(desired);

                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(0.85);
                image.Write(outputPath);
                progress?.Report(1.0);

                return ProcessResult.Ok(outputPath);
            }
            catch (OperationCanceledException)
            {
                return ProcessResult.Fail("Canceled.");
            }
            catch (Exception ex)
            {
                return ProcessResult.Fail(ex.Message);
            }
        }, cancellationToken);
    }

    public Task<PdfResult> CreatePdfAsync(
        IReadOnlyList<string> sourcePaths,
        string outputDirectory,
        PdfSettings settings,
        CancellationToken cancellationToken,
        IProgress<double>? progress = null)
    {
        return Task.Run(() =>
        {
            var skipped = new List<SkippedImage>();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                Directory.CreateDirectory(outputDirectory);

                using var document = new PdfSharp.Pdf.PdfDocument();
                int total = Math.Max(1, sourcePaths.Count);
                int processed = 0;

                foreach (string path in sourcePaths)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    int before = document.PageCount;
                    try
                    {
                        PdfFiles.Append(document, path, settings.Quality);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        while (document.PageCount > before)
                            document.Pages.RemoveAt(document.PageCount - 1);
                        skipped.Add(new SkippedImage(path, ex.Message));
                    }

                    processed++;
                    progress?.Report((double)processed / total * 0.9);
                }

                if (document.PageCount == 0)
                {
                    return PdfResult.Fail("No readable files to include in the PDF." +
                        (skipped.Count > 0 ? " First error: " + skipped[0].Error : ""), skipped);
                }

                string fileName = FileNameUtil.SanitizeFileName(settings.OutputFileName);
                if (!fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                    fileName += ".pdf";
                string desired = Path.Combine(outputDirectory, fileName);
                string outputPath = FileNameUtil.GetUniquePath(desired);

                cancellationToken.ThrowIfCancellationRequested();
                PdfFiles.Write(outputPath, stream => document.Save(stream, false), cancellationToken);
                progress?.Report(1.0);

                return PdfResult.Ok(outputPath, skipped);
            }
            catch (OperationCanceledException)
            {
                return PdfResult.Fail("Canceled.", skipped);
            }
            catch (Exception ex)
            {
                return PdfResult.Fail(ex.Message, skipped);
            }
        }, cancellationToken);
    }

    private static OutputImageFormat DetectFormat(string path)
    {
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".png" => OutputImageFormat.Png,
            ".webp" => OutputImageFormat.WebP,
            _ => OutputImageFormat.Jpg // includes HEIC input since HEIC encoding is unavailable
        };
    }
}
