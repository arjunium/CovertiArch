namespace CovertiArch.Core.Models;

public sealed class PdfSettings
{
    public string OutputFileName { get; set; } = "images.pdf";
    public int Quality { get; set; } = 90;
}
