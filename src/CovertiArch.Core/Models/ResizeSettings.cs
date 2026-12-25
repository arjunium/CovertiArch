namespace CovertiArch.Core.Models;

public sealed class ResizeSettings
{
    public ResizeUnit Unit { get; set; } = ResizeUnit.Pixels;
    public double Width { get; set; }
    public double Height { get; set; }
    public double Dpi { get; set; } = 300;
    public bool LockAspectRatio { get; set; } = true;
    public OutputImageFormat? Format { get; set; } = null; // null = keep original (HEIC falls back to JPG)
    public int Quality { get; set; } = 90;
}

public sealed record ResizeTarget(int Width, int Height, bool IgnoreAspectRatio);
