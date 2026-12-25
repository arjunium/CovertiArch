namespace CovertiArch.Core.Models;

public sealed class ProcessResult
{
    public bool Success { get; init; }
    public string? OutputPath { get; init; }
    public string? Error { get; init; }

    public static ProcessResult Ok(string outputPath) => new() { Success = true, OutputPath = outputPath };
    public static ProcessResult Fail(string error) => new() { Success = false, Error = error };
}
