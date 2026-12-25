namespace CovertiArch.Core.Models;

public sealed class ProcessResult
{
    public bool Success { get; init; }
    public string? OutputPath { get; init; }
    public string? Error { get; init; }

    public int OutputCount { get; init; }
    public bool ImageOnlyPdf { get; init; }
    public static ProcessResult Ok(string outputPath, int count = 1) =>
        new() { Success = true, OutputPath = outputPath, OutputCount = count };
    public static ProcessResult Fail(string error) => new() { Success = false, Error = error };
}
