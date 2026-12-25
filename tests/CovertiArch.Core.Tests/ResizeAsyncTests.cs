using CovertiArch.Core.Models;
using CovertiArch.Core.Services;
using ImageMagick;

namespace CovertiArch.Core.Tests;

public class ResizeAsyncTests
{
    [Fact]
    public async Task Resize_PixelsLocked_PreservesFormatAspectAndDpi()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "photo.png");
            using (var img = new MagickImage(MagickColors.Teal, 800, 600)) { img.Format = MagickFormat.Png; img.Write(src); }
            long origSize = new FileInfo(src).Length;
            DateTime origWrite = File.GetLastWriteTimeUtc(src);

            var proc = new MagickImageProcessor();
            var result = await proc.ResizeAsync(src, dir, new ResizeSettings
            {
                Unit = ResizeUnit.Pixels, Width = 400, Height = 0, LockAspectRatio = true, Dpi = 300
            }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            Assert.EndsWith(".png", result.OutputPath!, StringComparison.OrdinalIgnoreCase);
            using var outImg = new MagickImage(result.OutputPath!);
            Assert.Equal((uint)400, outImg.Width);
            Assert.Equal((uint)300, outImg.Height);
            Assert.Equal(300.0, outImg.Density.ChangeUnits(DensityUnit.PixelsPerInch).X, 2);
            Assert.Equal(300.0, outImg.Density.ChangeUnits(DensityUnit.PixelsPerInch).Y, 2);
            Assert.Equal(origSize, new FileInfo(src).Length);
            Assert.Equal(origWrite, File.GetLastWriteTimeUtc(src));
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task Resize_CentimetersWithDpi_UsesPhysicalConversion()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "cm.png");
            using (var img = new MagickImage(MagickColors.Gold, 800, 600)) { img.Format = MagickFormat.Png; img.Write(src); }

            var proc = new MagickImageProcessor();
            var result = await proc.ResizeAsync(src, dir, new ResizeSettings
            {
                Unit = ResizeUnit.Centimeters, Width = 2.54, Height = 0, Dpi = 150, LockAspectRatio = true
            }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            using var outImg = new MagickImage(result.OutputPath!);
            Assert.Equal((uint)150, outImg.Width);
            Assert.Equal((uint)113, outImg.Height); // 112.5 rounded
            Assert.Equal(150.0, outImg.Density.ChangeUnits(DensityUnit.PixelsPerInch).X, 1);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task Resize_PixelsLockedBoundingBox_FitsWithinBoxPreservingAspect()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "box.png");
            using (var img = new MagickImage(MagickColors.Navy, 800, 600)) { img.Format = MagickFormat.Png; img.Write(src); }

            var proc = new MagickImageProcessor();
            var result = await proc.ResizeAsync(src, dir, new ResizeSettings
            {
                Unit = ResizeUnit.Pixels, Width = 400, Height = 400, LockAspectRatio = true, Dpi = 300
            }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            using var outImg = new MagickImage(result.OutputPath!);
            Assert.Equal((uint)400, outImg.Width);
            Assert.Equal((uint)300, outImg.Height);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task Resize_Unlocked_ProducesExactDimensions()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "exact.jpg");
            using (var img = new MagickImage(MagickColors.Purple, 800, 600)) { img.Format = MagickFormat.Jpeg; img.Write(src); }

            var proc = new MagickImageProcessor();
            var result = await proc.ResizeAsync(src, dir, new ResizeSettings
            {
                Unit = ResizeUnit.Pixels, Width = 123, Height = 77, LockAspectRatio = false, Dpi = 96
            }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            using var outImg = new MagickImage(result.OutputPath!);
            Assert.Equal((uint)123, outImg.Width);
            Assert.Equal((uint)77, outImg.Height);
            Assert.Equal(96.0, outImg.Density.ChangeUnits(DensityUnit.PixelsPerInch).X, 2);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task Resize_TransparentToJpg_UsesWhiteBackground_AndRespectsUnicodePath()
    {
        string dir = MakeTempDir();
        string sub = Path.Combine(dir, "Über 图片");
        Directory.CreateDirectory(sub);
        try
        {
            string src = Path.Combine(sub, "фото transparent.png");
            using (var img = new MagickImage(MagickColors.Transparent, 100, 100)) { img.Format = MagickFormat.Png; img.Write(src); }

            var proc = new MagickImageProcessor();
            var result = await proc.ResizeAsync(src, sub, new ResizeSettings
            {
                Unit = ResizeUnit.Pixels, Width = 50, Height = 0, LockAspectRatio = true,
                Format = OutputImageFormat.Jpg, Dpi = 200
            }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            Assert.EndsWith(".jpg", result.OutputPath!, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("фото transparent", result.OutputPath!);
            using var outImg = new MagickImage(result.OutputPath!);
            Assert.Equal((uint)50, outImg.Width);
            Assert.Equal((uint)50, outImg.Height);
            var p = outImg.GetPixels().GetPixel(25, 25).ToColor()!;
            Assert.True(p.R > 250 && p.G > 250 && p.B > 250);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task Resize_BatchContinuesAfterCorruptFile_AndNoOverwrite()
    {
        string dir = MakeTempDir();
        try
        {
            string good = Path.Combine(dir, "good.png");
            string bad = Path.Combine(dir, "bad.png");
            string existing = Path.Combine(dir, "good.png"); // same name as source -> output collides
            using (var img = new MagickImage(MagickColors.Blue, 200, 100)) { img.Format = MagickFormat.Png; img.Write(good); }
            File.WriteAllText(bad, "garbage");

            var items = new[] { bad, good }.Select(p => new FileItem { SourcePath = p }).ToList();
            var options = new BatchOptions
            {
                Tool = ToolKind.Resize,
                OutputDirectory = dir,
                Resize = new ResizeSettings { Unit = ResizeUnit.Pixels, Width = 100, Height = 0, LockAspectRatio = true, Dpi = 300 }
            };

            var outcome = await new BatchProcessor(new MagickImageProcessor()).RunAsync(items, options, CancellationToken.None);

            Assert.Equal(1, outcome.Succeeded);
            Assert.Equal(1, outcome.Failed);
            Assert.Equal(FileWorkStatus.Failed, items[0].Status);
            Assert.Equal(FileWorkStatus.Done, items[1].Status);
            Assert.EndsWith("good_1.png", items[1].OutputPath!);
            using var outImg = new MagickImage(items[1].OutputPath!);
            Assert.Equal((uint)100, outImg.Width);
            Assert.Equal((uint)50, outImg.Height);
        }
        finally { SafeDelete(dir); }
    }

    private static string MakeTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "covertiarch-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void SafeDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
    }
}
