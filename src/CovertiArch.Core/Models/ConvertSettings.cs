namespace CovertiArch.Core.Models;

public sealed class ConvertSettings
{
    public int PdfDpi { get; set; } = 150;
    public OutputImageFormat Format { get; set; } = OutputImageFormat.Jpg;
    public int JpgQuality { get; set; } = 90;
    public int WebPQuality { get; set; } = 90;
}
