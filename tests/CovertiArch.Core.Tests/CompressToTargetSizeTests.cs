using CovertiArch.Core.Models;
using CovertiArch.Core.Services;
using ImageMagick;

namespace CovertiArch.Core.Tests;

public class CompressToTargetSizeTests
{
    [Fact]
    public async Task Compress_FitsTargetSize_WithQualityAtLeast40_AndDoesNotTouchSource()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "noise.png");
            CreateNoiseImage(src, 256, 256, 42);
            long originalSize = new FileInfo(src).Length;
            DateTime originalWrite = File.GetLastWriteTimeUtc(src);

            var proc = new MagickImageProcessor();
            var result = await proc.CompressToTargetSizeAsync(src, dir, new CompressSettings { MaxSizeKb = 50 }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            Assert.NotNull(result.OutputPath);
            Assert.EndsWith(".jpg", result.OutputPath, StringComparison.OrdinalIgnoreCase);
            long outSize = new FileInfo(result.OutputPath!).Length;
            Assert.True(outSize <= 50 * 1024, $"Output {outSize} exceeds 50 KB");
            // Highest quality should be used: output should be reasonably close to the budget.
            Assert.True(outSize > 40 * 1024, $"Output {outSize} is suspiciously small; highest quality may not have been chosen");
            Assert.Equal(originalSize, new FileInfo(src).Length);
            Assert.Equal(originalWrite, File.GetLastWriteTimeUtc(src));
            using var outImg = new MagickImage(result.OutputPath!);
            Assert.Equal((uint)256, outImg.Width);
            Assert.Equal((uint)256, outImg.Height);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task Compress_ReducesDimensions_WhenQuality40DoesNotFit()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "noise.png");
            CreateNoiseImage(src, 256, 256, 99);

            var proc = new MagickImageProcessor();
            var result = await proc.CompressToTargetSizeAsync(src, dir, new CompressSettings { MaxSizeKb = 5 }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            long outSize = new FileInfo(result.OutputPath!).Length;
            Assert.True(outSize <= 5 * 1024, $"Output {outSize} exceeds 5 KB");
            using var outImg = new MagickImage(result.OutputPath!);
            Assert.True(outImg.Width < 256 || outImg.Height < 256, "Dimensions should have been reduced");
            Assert.True(outImg.Width > 0 && outImg.Height > 0);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task Compress_DoesNotOverwriteExistingOutput()
    {
        string dir = MakeTempDir();
        try
        {
            string src = Path.Combine(dir, "pic.png");
            CreateNoiseImage(src, 64, 64, 7);
            string existing = Path.Combine(dir, "pic.jpg");
            File.WriteAllText(existing, "keep me");

            var proc = new MagickImageProcessor();
            var result = await proc.CompressToTargetSizeAsync(src, dir, new CompressSettings { MaxSizeKb = 20 }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            Assert.Equal(Path.Combine(dir, "pic_1.jpg"), result.OutputPath);
            Assert.Equal("keep me", File.ReadAllText(existing));
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task Compress_RespectsUnicodeAndSpaces()
    {
        string dir = MakeTempDir();
        string sub = Path.Combine(dir, "Über 图片 folder");
        Directory.CreateDirectory(sub);
        try
        {
            string src = Path.Combine(sub, "фото test.png");
            CreateNoiseImage(src, 100, 80, 13);

            var proc = new MagickImageProcessor();
            var result = await proc.CompressToTargetSizeAsync(src, sub, new CompressSettings { MaxSizeKb = 20 }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            Assert.True(File.Exists(result.OutputPath));
            Assert.Contains("фото test", result.OutputPath);
        }
        finally { SafeDelete(dir); }
    }

    [Fact]
    public async Task Compress_BatchContinuesAfterCorruptFile()
    {
        string dir = MakeTempDir();
        try
        {
            string good = Path.Combine(dir, "good.png");
            string bad = Path.Combine(dir, "bad.png");
            CreateNoiseImage(good, 128, 128, 5);
            File.WriteAllText(bad, "garbage");

            var items = new[] { bad, good }.Select(p => new FileItem { SourcePath = p }).ToList();
            var options = new BatchOptions
            {
                Tool = ToolKind.Compress,
                OutputDirectory = dir,
                Compress = new CompressSettings { MaxSizeKb = 20 }
            };

            var outcome = await new BatchProcessor(new MagickImageProcessor()).RunAsync(items, options, CancellationToken.None);

            Assert.Equal(1, outcome.Succeeded);
            Assert.Equal(1, outcome.Failed);
            Assert.Equal(FileWorkStatus.Failed, items[0].Status);
            Assert.Equal(FileWorkStatus.Done, items[1].Status);
            Assert.True(new FileInfo(items[1].OutputPath!).Length <= 20 * 1024);
        }
        finally { SafeDelete(dir); }
    }

    private static void CreateNoiseImage(string path, int width, int height, int seed)
    {
        var rnd = new Random(seed);
        byte[] pixels = new byte[width * height * 3];
        rnd.NextBytes(pixels);
        using var img = new MagickImage(MagickColors.Black, (uint)width, (uint)height);
        img.ReadPixels(pixels, new PixelReadSettings((uint)width, (uint)height, StorageType.Char, "RGB"));
        img.Format = MagickFormat.Png;
        img.Write(path);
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
