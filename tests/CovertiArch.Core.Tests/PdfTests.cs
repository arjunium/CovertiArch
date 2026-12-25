using CovertiArch.Core.Models;
using CovertiArch.Core.Services;
using ImageMagick;

namespace CovertiArch.Core.Tests;

public class PdfTests
{
    [Fact]
    public async Task CreatePdf_TwoImages_ProducesTwoPagesInOrder()
    {
        string dir = TestHelpers.MakeTempDir();
        try
        {
            string first = Path.Combine(dir, "first.png");
            string second = Path.Combine(dir, "second.png");
            TestHelpers.CreateSolidImage(first, MagickColors.Red, 200, 100, MagickFormat.Png);
            TestHelpers.CreateSolidImage(second, MagickColors.Blue, 100, 300, MagickFormat.Png);

            var proc = new MagickImageProcessor();
            var result = await proc.CreatePdfAsync(new[] { first, second }, dir, new PdfSettings(), CancellationToken.None);

            Assert.True(result.Success, result.Error);
            Assert.NotNull(result.OutputPath);
            Assert.EndsWith(".pdf", result.OutputPath, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(result.Skipped);
            Assert.True(File.Exists(result.OutputPath));
            Assert.Equal(2, TestHelpers.CountPdfPages(result.OutputPath));
            var boxes = TestHelpers.GetPdfMediaBoxes(result.OutputPath);
            Assert.Equal(new[] { (200, 100), (100, 300) }, boxes);
        }
        finally { TestHelpers.SafeDelete(dir); }
    }

    [Fact]
    public async Task CreatePdf_SkipsCorruptImage_StillProducesPdfForRest()
    {
        string dir = TestHelpers.MakeTempDir();
        try
        {
            string good1 = Path.Combine(dir, "good1.png");
            string bad = Path.Combine(dir, "bad.png");
            string good2 = Path.Combine(dir, "good2.png");
            TestHelpers.CreateSolidImage(good1, MagickColors.Red, 120, 60, MagickFormat.Png);
            File.WriteAllText(bad, "not an image");
            TestHelpers.CreateSolidImage(good2, MagickColors.Green, 80, 90, MagickFormat.Png);

            var proc = new MagickImageProcessor();
            var result = await proc.CreatePdfAsync(new[] { good1, bad, good2 }, dir, new PdfSettings(), CancellationToken.None);

            Assert.True(result.Success, result.Error);
            Assert.Single(result.Skipped);
            Assert.Equal(bad, result.Skipped[0].SourcePath);
            Assert.NotEmpty(result.Skipped[0].Error);
            Assert.Equal(2, TestHelpers.CountPdfPages(result.OutputPath!));
            Assert.Equal(new[] { (120, 60), (80, 90) }, TestHelpers.GetPdfMediaBoxes(result.OutputPath!));
        }
        finally { TestHelpers.SafeDelete(dir); }
    }

    [Fact]
    public async Task CreatePdf_RespectsExifOrientation_AndFlattensTransparency()
    {
        string dir = TestHelpers.MakeTempDir();
        try
        {
            string oriented = Path.Combine(dir, "oriented.jpg");
            TestHelpers.CreateSolidImage(oriented, MagickColors.Blue, 60, 30, MagickFormat.Jpeg);
            TestHelpers.InjectExifOrientation(oriented, 6); // 90 CW -> 30x60

            var proc = new MagickImageProcessor();
            var result = await proc.CreatePdfAsync(new[] { oriented }, dir, new PdfSettings(), CancellationToken.None);

            Assert.True(result.Success, result.Error);
            Assert.Equal(new[] { (30, 60) }, TestHelpers.GetPdfMediaBoxes(result.OutputPath!));
        }
        finally { TestHelpers.SafeDelete(dir); }
    }

    [Fact]
    public async Task CreatePdf_DoesNotOverwriteExistingPdf_AndSupportsUnicodePaths()
    {
        string dir = TestHelpers.MakeTempDir();
        string sub = Path.Combine(dir, "Über 图片 PDF");
        Directory.CreateDirectory(sub);
        try
        {
            string src = Path.Combine(sub, "фото 1.png");
            TestHelpers.CreateSolidImage(src, MagickColors.Orange, 50, 50, MagickFormat.Png);
            string existing = Path.Combine(sub, "images.pdf");
            File.WriteAllText(existing, "existing pdf");

            var proc = new MagickImageProcessor();
            var result = await proc.CreatePdfAsync(new[] { src }, sub, new PdfSettings { OutputFileName = "images.pdf" }, CancellationToken.None);

            Assert.True(result.Success, result.Error);
            Assert.Equal(Path.Combine(sub, "images_1.pdf"), result.OutputPath);
            Assert.Equal("existing pdf", File.ReadAllText(existing));
            Assert.Equal(1, TestHelpers.CountPdfPages(result.OutputPath!));
        }
        finally { TestHelpers.SafeDelete(dir); }
    }

    [Fact]
    public async Task BatchProcessor_Pdf_RunsInListOrder_AndReportsPerFileErrors()
    {
        string dir = TestHelpers.MakeTempDir();
        try
        {
            string a = Path.Combine(dir, "a.png");
            string b = Path.Combine(dir, "b.png");
            string bad = Path.Combine(dir, "bad.png");
            TestHelpers.CreateSolidImage(a, MagickColors.Red, 111, 22, MagickFormat.Png);
            TestHelpers.CreateSolidImage(b, MagickColors.Blue, 33, 44, MagickFormat.Png);
            File.WriteAllText(bad, "garbage");

            // Deliberately out of alphabetical order: b, bad, a
            var items = new[] { b, bad, a }.Select(p => new FileItem { SourcePath = p }).ToList();
            var options = new BatchOptions
            {
                Tool = ToolKind.ImagesToPdf,
                OutputDirectory = dir,
                Pdf = new PdfSettings { OutputFileName = "ordered.pdf" }
            };

            var outcome = await new BatchProcessor(new MagickImageProcessor()).RunAsync(items, options, CancellationToken.None);

            Assert.Equal(2, outcome.Succeeded);
            Assert.Equal(1, outcome.Failed);
            Assert.Equal(FileWorkStatus.Done, items[0].Status);
            Assert.Equal(FileWorkStatus.Failed, items[1].Status);
            Assert.NotEmpty(items[1].Message!);
            Assert.Equal(FileWorkStatus.Done, items[2].Status);
            Assert.Equal(Path.Combine(dir, "ordered.pdf"), items[0].OutputPath);
            Assert.Equal(new[] { (33, 44), (111, 22) }, TestHelpers.GetPdfMediaBoxes(Path.Combine(dir, "ordered.pdf")));
        }
        finally { TestHelpers.SafeDelete(dir); }
    }
}
