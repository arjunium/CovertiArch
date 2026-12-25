using System.Text;
using CovertiArch.Core.Models;
using CovertiArch.Core.Services;
using ImageMagick;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace CovertiArch.Core.Tests;

public sealed class PdfInputTests : IDisposable
{
    private readonly string dir = TestHelpers.MakeTempDir();
    private readonly MagickImageProcessor processor = new();
    public void Dispose() => TestHelpers.SafeDelete(dir);

    private async Task<string> CreatePdf()
    {
        string photo = Path.Combine(dir, "scan.png");
        string blue = Path.Combine(dir, "blue.png");
        TestHelpers.CreateNoiseImage(photo, 432, 288, 42);
        TestHelpers.CreateSolidImage(blue, MagickColors.Blue, 72, 144, MagickFormat.Png);
        var result = await processor.CreatePdfAsync([photo, blue], dir,
            new PdfSettings { OutputFileName = "我的 scan.PDF" }, default);
        Assert.True(result.Success, result.Error);
        return result.OutputPath!;
    }

    [Theory]
    [InlineData(OutputImageFormat.Png, "png")]
    [InlineData(OutputImageFormat.Jpg, "jpg")]
    [InlineData(OutputImageFormat.WebP, "webp")]
    public async Task Render_AllPagesAtRequestedDpi(OutputImageFormat format, string ext)
    {
        string source = await CreatePdf();
        string first = Path.Combine(dir, $"我的 scan_page_001.{ext}");
        File.WriteAllText(first, "keep");
        var result = await processor.ConvertAsync(source, dir, new() { Format = format, PdfDpi = 144 }, default);
        Assert.True(result.Success, result.Error);
        Assert.Equal(2, result.OutputCount);
        Assert.Equal("keep", File.ReadAllText(first));
        using var one = new MagickImage(result.OutputPath!);
        Assert.Equal((864u, 576u), (one.Width, one.Height));
        using var two = new MagickImage(Path.Combine(dir, $"我的 scan_page_002.{ext}"));
        Assert.Equal((144u, 288u), (two.Width, two.Height));
        Assert.True(two.GetPixels().GetPixel(50, 50).ToColor()!.R < 20);
    }

    [Fact]
    public async Task Merge_PreservesOrderAndSkipsUnreadablePdf()
    {
        string source = await CreatePdf();
        string bad = Path.Combine(dir, "bad.pdf");
        File.WriteAllText(bad, "invalid");
        string cover = Path.Combine(dir, "cover.jpg");
        TestHelpers.CreateSolidImage(cover, MagickColors.Red, 200, 100, MagickFormat.Jpeg);
        var result = await processor.CreatePdfAsync([cover, bad, source], dir, new(), default);
        Assert.True(result.Success, result.Error);
        Assert.Equal(bad, Assert.Single(result.Skipped).SourcePath);
        using var doc = PdfReader.Open(result.OutputPath!, PdfDocumentOpenMode.Import);
        Assert.Equal(3, doc.PageCount);
        Assert.Equal(new double[] { 200, 432, 72 }, Enumerable.Range(0, 3).Select(i => doc.Pages[i].Width.Point));
    }

    [Fact]
    public async Task Compress_KeepsTextAndLinkAndFitsWholeFile()
    {
        string source = await CreatePdf();
        string annotated = Path.Combine(dir, "annotated.pdf");
        using (var doc = PdfReader.Open(source, PdfDocumentOpenMode.Modify))
        {
            var page = doc.AddPage();
            var font = new PdfDictionary(doc);
            font.Elements.SetName("/Type", "/Font");
            font.Elements.SetName("/Subtype", "/Type1");
            font.Elements.SetName("/BaseFont", "/Helvetica");
            var fonts = new PdfDictionary(doc);
            fonts.Elements["/F1"] = font;
            page.Resources.Elements["/Font"] = fonts;
            page.Contents.AppendContent().CreateStream("BT /F1 12 Tf 20 100 Td (Selectable text) Tj ET"u8.ToArray());
            page.AddWebLink(new PdfRectangle(new XRect(20, 100, 90, 20)), "https://example.org/");
            doc.Save(annotated);
        }
        var original = File.ReadAllBytes(annotated);
        Assert.True(original.Length > 40 * 1024);
        var result = await processor.CompressToTargetSizeAsync(annotated, dir, new() { MaxSizeKb = 40 }, default);
        Assert.True(result.Success, result.Error);
        Assert.True(new FileInfo(result.OutputPath!).Length <= 40 * 1024);
        Assert.Equal(original, File.ReadAllBytes(annotated));
        using var output = PdfReader.Open(result.OutputPath!, PdfDocumentOpenMode.Import);
        Assert.Equal(3, output.PageCount);
        var textPage = output.Pages[2];
        Assert.Contains("Selectable text", Encoding.ASCII.GetString(textPage.Contents.CreateSingleContent().Stream.Value));
        Assert.Equal("https://example.org/", textPage.Annotations[0].Elements.GetDictionary("/A")!.Elements.GetString("/URI"));
        var render = await processor.ConvertAsync(result.OutputPath!, dir, new(), default);
        Assert.True(render.Success, render.Error);
    }

    [Fact]
    public async Task Compress_FallsBackToImagePagesOnlyWhenAllowed()
    {
        string source = await CreatePdf();
        byte[] original = File.ReadAllBytes(source);
        var options = new CompressSettings { MaxSizeKb = 3, AllowImageOnlyPdf = false };
        var strict = await processor.CompressToTargetSizeAsync(source, dir, options, default);
        Assert.False(strict.Success);
        Assert.Contains("keeping text", strict.Error);
        options.AllowImageOnlyPdf = true;
        var result = await processor.CompressToTargetSizeAsync(source, dir, options, default);
        Assert.True(result.Success, result.Error);
        Assert.True(result.ImageOnlyPdf);
        Assert.True(new FileInfo(result.OutputPath!).Length <= options.MaxBytes);
        Assert.Equal(original, File.ReadAllBytes(source));
        using var pdf = PdfReader.Open(result.OutputPath!, PdfDocumentOpenMode.Import);
        Assert.Equal(2, pdf.PageCount);
        Assert.Equal(432, pdf.Pages[0].Width.Point, 2);
        Assert.Equal(144, pdf.Pages[1].Height.Point, 2);
        var render = await processor.ConvertAsync(result.OutputPath!, dir, new() { PdfDpi = 72 }, default);
        Assert.True(render.Success, render.Error);
        Assert.Equal(2, render.OutputCount);
        using var second = new MagickImage(Path.Combine(dir, "我的 scan_compressed_page_002.jpg"));
        Assert.True(second.GetPixels().GetPixel(30, 40).ToColor()!.R < 100);
    }

    [Fact]
    public async Task Compress_SinglePageCanFitOneKb()
    {
        string photo = Path.Combine(dir, "scan.png");
        TestHelpers.CreateNoiseImage(photo, 432, 288, 42);
        var source = await processor.CreatePdfAsync([photo], dir, new(), default);
        var result = await processor.CompressToTargetSizeAsync(source.OutputPath!, dir, new() { MaxSizeKb = 1 }, default);
        Assert.True(result.Success, result.Error);
        Assert.True(new FileInfo(result.OutputPath!).Length <= 1024);
        var render = await processor.ConvertAsync(result.OutputPath!, dir, new(), default);
        Assert.True(render.Success, render.Error);
        using var page = new MagickImage(render.OutputPath!);
        Assert.InRange(page.GetPixels().GetPixel(100, 100).ToColor()!.R, 60, 190);
    }

    [Fact]
    public async Task Compress_ReportsImpossibleTargetAndAlreadySmallFiles()
    {
        string source = await CreatePdf();
        var small = await processor.CompressToTargetSizeAsync(source, dir, new() { MaxSizeKb = 1 }, default);
        Assert.False(small.Success);
        Assert.Contains("Cannot reach", small.Error);
        var large = await processor.CompressToTargetSizeAsync(source, dir, new() { MaxSizeKb = 1024 }, default);
        Assert.True(large.Success, large.Error);
        Assert.Null(large.OutputPath);
        Assert.Single(Directory.GetFiles(dir, "*.pdf"));
    }

    [Fact]
    public async Task MixedBatch_ContinuesAfterInvalidPdf()
    {
        string source = await CreatePdf();
        string broken = Path.Combine(dir, "broken.pdf");
        File.WriteAllText(broken, "broken");
        var items = new[] { broken, source, Path.Combine(dir, "blue.png") }
            .Select(path => new FileItem { SourcePath = path }).ToList();
        var outcome = await new BatchProcessor(processor).RunAsync(items,
            new BatchOptions { Tool = ToolKind.Convert, OutputDirectory = dir }, default);
        Assert.Equal(1, outcome.Failed);
        Assert.Equal(2, outcome.Succeeded);
        Assert.Contains("PDF", items[0].Message);
        Assert.Contains("2 files", items[1].Message);
        Assert.True(File.Exists(items[2].OutputPath));
    }

    [Fact]
    public async Task Convert_CanceledBeforeFirstPage_WritesNothing()
    {
        var result = await processor.ConvertAsync(await CreatePdf(), dir, new(), new CancellationToken(true));
        Assert.False(result.Success);
        Assert.Contains("Canceled", result.Error);
        Assert.Empty(Directory.GetFiles(dir, "*_page_*"));
    }
}
