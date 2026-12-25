using CovertiArch.Core.Models;
using CovertiArch.Core.Services;
using ImageMagick;

namespace CovertiArch.Core.Tests;

public class MagickImageProcessorTests
{
    [Fact]
    public void ReadInfo_ReturnsDimensionsAndSize()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "in.png");
            using (var img = new MagickImage(MagickColors.CornflowerBlue, 120, 80))
            {
                img.Format = MagickFormat.Png;
                img.Write(src);
            }

            var proc = new MagickImageProcessor();
            var info = proc.ReadInfo(src);

            Assert.Equal(120, info.Width);
            Assert.Equal(80, info.Height);
            Assert.True(info.SizeBytes > 0);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task ConvertAsync_PngToJpg_ProducesJpg_AndDoesNotOverwriteSource()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "input.png");
            using (var img = new MagickImage(MagickColors.Red, 64, 32))
            {
                img.Format = MagickFormat.Png;
                img.Write(src);
            }
            long originalBytes = new FileInfo(src).Length;
            DateTime originalWrite = File.GetLastWriteTimeUtc(src);

            var proc = new MagickImageProcessor();
            var result = await proc.ConvertAsync(src, dir, new ConvertSettings { Format = OutputImageFormat.Jpg, JpgQuality = 85 }, CancellationToken.None);

            Assert.True(result.Success);
            Assert.NotNull(result.OutputPath);
            Assert.EndsWith(".jpg", result.OutputPath, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(result.OutputPath));
            Assert.Equal(originalBytes, new FileInfo(src).Length);
            Assert.Equal(originalWrite, File.GetLastWriteTimeUtc(src));
            // Source still exists and output is a different file
            Assert.NotEqual(src, result.OutputPath);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task ConvertAsync_DoesNotOverwriteExistingOutput_AddsSuffix()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "image.png");
            using (var img = new MagickImage(MagickColors.Green, 32, 32))
            {
                img.Format = MagickFormat.Png;
                img.Write(src);
            }
            // Pre-create the would-be output name
            string existing = Path.Combine(dir, "image.jpg");
            File.WriteAllText(existing, "existing");

            var proc = new MagickImageProcessor();
            var result = await proc.ConvertAsync(src, dir, new ConvertSettings { Format = OutputImageFormat.Jpg }, CancellationToken.None);

            Assert.True(result.Success);
            Assert.Equal(Path.Combine(dir, "image_1.jpg"), result.OutputPath);
            Assert.Equal("existing", File.ReadAllText(existing)); // original untouched
            Assert.True(File.Exists(result.OutputPath));
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task ConvertAsync_TransparentPngToJpg_UsesWhiteBackground()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "trans.png");
            using (var img = new MagickImage(MagickColors.Transparent, 20, 20))
            {
                img.Format = MagickFormat.Png;
                img.Write(src);
            }

            var proc = new MagickImageProcessor();
            var result = await proc.ConvertAsync(src, dir, new ConvertSettings { Format = OutputImageFormat.Jpg }, CancellationToken.None);
            Assert.True(result.Success);

            using var outImg = new MagickImage(result.OutputPath!);
            var pixel = outImg.GetPixels().GetPixel(10, 10).ToColor()!;
            // White background should result in RGB near white and no alpha
            Assert.True(pixel.R > 250);
            Assert.True(pixel.G > 250);
            Assert.True(pixel.B > 250);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task ConvertAsync_RespectsExifOrientation()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "oriented.jpg");
            // Create a 60x30 JPEG and embed a genuine EXIF Orientation=6 (Rotate 90 CW) tag.
            using (var img = new MagickImage(MagickColors.Blue, 60, 30))
            {
                img.Format = MagickFormat.Jpeg;
                img.Write(src);
            }
            InjectExifOrientation(src, 6);

            var proc = new MagickImageProcessor();
            var info = proc.ReadInfo(src);
            Assert.Equal(30, info.Width);
            Assert.Equal(60, info.Height);

            var result = await proc.ConvertAsync(src, dir, new ConvertSettings { Format = OutputImageFormat.Png }, CancellationToken.None);
            Assert.True(result.Success);

            using var outImg = new MagickImage(result.OutputPath!);
            // After honoring EXIF orientation, a 60x30 rotated 90 degrees becomes 30x60.
            Assert.Equal((uint)30, outImg.Width);
            Assert.Equal((uint)60, outImg.Height);
            Assert.Equal(Orientation.TopLeft, outImg.Orientation);
        }
        finally { SafeDelete(dir); }
    }

    private static void InjectExifOrientation(string jpegPath, ushort orientation)
    {
        byte[] jpg = File.ReadAllBytes(jpegPath);
        byte[] exif = new byte[36];
        byte[] header = { 0x45, 0x78, 0x69, 0x66, 0x00, 0x00, 0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00 };
        Array.Copy(header, 0, exif, 0, header.Length);
        // IFD0: 1 entry, tag 0x0112 (Orientation), type SHORT (3), count 1, value inline
        exif[14] = 0x01;
        exif[16] = 0x12;
        exif[17] = 0x01;
        exif[18] = 0x03;
        exif[20] = 0x01;
        exif[24] = (byte)(orientation & 0xFF);
        exif[25] = (byte)(orientation >> 8);

        int segLen = 2 + exif.Length;
        byte[] app1 = new byte[4 + exif.Length];
        app1[0] = 0xFF;
        app1[1] = 0xE1;
        app1[2] = (byte)(segLen >> 8);
        app1[3] = (byte)(segLen & 0xFF);
        Array.Copy(exif, 0, app1, 4, exif.Length);

        using var ms = new MemoryStream();
        ms.Write(jpg, 0, 2); // SOI
        ms.Write(app1, 0, app1.Length);
        ms.Write(jpg, 2, jpg.Length - 2);
        File.WriteAllBytes(jpegPath, ms.ToArray());
    }

    [Fact]
    public async Task ConvertAsync_SupportsUnicodeAndSpacesInPath()
    {
        string dir = MakeTempDir();
        string unicodeDir = Path.Combine(dir, "Über Bilder 图片");
        Directory.CreateDirectory(unicodeDir);
        try
        {
            string src = Path.Combine(unicodeDir, "фото sample.png");
            using (var img = new MagickImage(MagickColors.Orange, 40, 40))
            {
                img.Format = MagickFormat.Png;
                img.Write(src);
            }

            var proc = new MagickImageProcessor();
            var result = await proc.ConvertAsync(src, unicodeDir, new ConvertSettings { Format = OutputImageFormat.WebP }, CancellationToken.None);

            Assert.True(result.Success);
            Assert.True(File.Exists(result.OutputPath));
            Assert.Contains("фото sample", result.OutputPath);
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
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { /* best effort */ }
    }
}
