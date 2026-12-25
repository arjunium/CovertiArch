namespace CovertiArch.Core.Models;

public sealed class CompressSettings
{
    /// <summary>Maximum output size in KiB (1 KB = 1024 bytes).</summary>
    public int MaxSizeKb { get; set; } = 100;
    public bool AllowImageOnlyPdf { get; set; } = true;
    public int MinimumQuality { get; set; } = 40;
    public double ScaleStep { get; set; } = 0.85;

    public long MaxBytes => (long)Math.Max(1, MaxSizeKb) * 1024L;

    public static readonly int[] Presets = { 20, 50, 100, 200 };
}
