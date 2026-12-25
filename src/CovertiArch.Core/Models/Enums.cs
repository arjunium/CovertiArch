namespace CovertiArch.Core.Models;

public enum ToolKind
{
    Convert,
    Compress,
    Resize,
    ImagesToPdf,
    SplitPdf,
    EditPdf,
    CropPdf,
    OfficeToPdf
}

public enum OutputImageFormat
{
    Jpg,
    Png,
    WebP
}

public enum FileWorkStatus
{
    Pending,
    Processing,
    Done,
    Failed
}

public enum ResizeUnit
{
    Pixels,
    Centimeters,
    Inches
}
