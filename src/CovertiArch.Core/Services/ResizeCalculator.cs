using CovertiArch.Core.Models;

namespace CovertiArch.Core.Services;

public static class ResizeCalculator
{
    public static ResizeTarget Calculate(int sourceWidth, int sourceHeight, ResizeSettings settings)
    {
        if (sourceWidth <= 0 || sourceHeight <= 0)
            throw new InvalidOperationException("Invalid source image dimensions.");
        if (settings.Dpi <= 0 || settings.Dpi > 10000)
            throw new InvalidOperationException("DPI must be between 1 and 10000.");
        if (settings.Width < 0 || settings.Height < 0)
            throw new InvalidOperationException("Width and height cannot be negative.");

        double factor = settings.Unit switch
        {
            ResizeUnit.Pixels => 1.0,
            ResizeUnit.Inches => settings.Dpi,
            ResizeUnit.Centimeters => settings.Dpi / 2.54,
            _ => 1.0
        };

        const MidpointRounding rounding = MidpointRounding.AwayFromZero;
        int w = settings.Width <= 0 ? 0 : Math.Max(1, (int)Math.Round(settings.Width * factor, rounding));
        int h = settings.Height <= 0 ? 0 : Math.Max(1, (int)Math.Round(settings.Height * factor, rounding));

        if (settings.LockAspectRatio)
        {
            if (w <= 0 && h <= 0)
                throw new InvalidOperationException("Enter a width or height.");
            bool singleDimension = w <= 0 || h <= 0;
            if (w <= 0)
                w = Math.Max(1, (int)Math.Round(h * (double)sourceWidth / sourceHeight, rounding));
            if (h <= 0)
                h = Math.Max(1, (int)Math.Round(w * (double)sourceHeight / sourceWidth, rounding));

            // When only one dimension is given, the derived pair is already aspect-correct;
            // apply it exactly. When both are given, fit within the box preserving aspect ratio.
            return new ResizeTarget(w, h, singleDimension);
        }
        else
        {
            if (w <= 0 || h <= 0)
                throw new InvalidOperationException("Enter both width and height when aspect ratio lock is off.");
            return new ResizeTarget(w, h, true);
        }
    }
}
