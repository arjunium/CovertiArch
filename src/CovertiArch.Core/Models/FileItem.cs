namespace CovertiArch.Core.Models;

public sealed record ImageInfo(long SizeBytes, int Width, int Height);

public sealed class FileItem
{
    public string SourcePath { get; init; } = string.Empty;
    public string FileName => Path.GetFileName(SourcePath);
    public long SizeBytes { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public FileWorkStatus Status { get; set; } = FileWorkStatus.Pending;
    public string? Message { get; set; }
    public string? OutputPath { get; set; }
    public double Progress { get; set; }

    public string SizeDisplay => FormatBytes(SizeBytes);
    public string DimensionsDisplay => Width > 0 && Height > 0 ? $"{Width} x {Height}" : "-";

    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double kb = bytes / 1024.0;
        if (kb < 1024) return $"{kb:0.#} KB";
        double mb = kb / 1024.0;
        if (mb < 1024) return $"{mb:0.##} MB";
        return $"{mb / 1024.0:0.##} GB";
    }
}
