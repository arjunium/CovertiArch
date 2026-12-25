using CovertiArch.Core.Models;
using ImageMagick;

namespace CovertiArch.Core.Services;

public interface IImageProcessor
{
    ImageInfo ReadInfo(string path);
    Task<ProcessResult> ConvertAsync(string sourcePath, string outputDirectory, ConvertSettings settings, CancellationToken cancellationToken, IProgress<double>? progress = null);
}

public sealed class MagickImageProcessor : IImageProcessor
{
    public static readonly HashSet<string> SupportedInputExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".heic"
    };

    public ImageInfo ReadInfo(string path)
    {
        using var image = new MagickImage(path);
        image.AutoOrient();
        return new ImageInfo(new FileInfo(path).Length, (int)image.Width, (int)image.Height);
    }

    public Task<ProcessResult> ConvertAsync(string sourcePath, string outputDirectory, ConvertSettings settings, CancellationToken cancellationToken, IProgress<double>? progress = null)
    {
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
}
