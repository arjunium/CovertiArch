namespace CovertiArch.Core.Services;

public sealed record SkippedImage(string SourcePath, string Error);

public sealed class PdfResult
{
    public bool Success { get; init; }
    public string? OutputPath { get; init; }
    public string? Error { get; init; }
    public IReadOnlyList<SkippedImage> Skipped { get; init; } = Array.Empty<SkippedImage>();

    public static PdfResult Ok(string outputPath, IReadOnlyList<SkippedImage> skipped) =>
        new() { Success = true, OutputPath = outputPath, Skipped = skipped };

    public static PdfResult Fail(string error, IReadOnlyList<SkippedImage>? skipped = null) =>
        new() { Success = false, Error = error, Skipped = skipped ?? Array.Empty<SkippedImage>() };
}
