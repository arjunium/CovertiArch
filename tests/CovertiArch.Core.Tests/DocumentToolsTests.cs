using CovertiArch.Core.Models;
using CovertiArch.Core.Services;
using ImageMagick;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using System.Text;

namespace CovertiArch.Core.Tests;

public sealed class DocumentToolsTests : IDisposable
{
    readonly string dir = TestHelpers.MakeTempDir();
    public void Dispose() => TestHelpers.SafeDelete(dir);

    private string Fixture()
    {
        string path = Path.Combine(dir, "test 文档.pdf");
        using var pdf = new PdfDocument();
        var page = pdf.AddPage();
        page.Width = PdfSharp.Drawing.XUnit.FromPoint(400);
        page.Height = PdfSharp.Drawing.XUnit.FromPoint(600);
        var fonts = new PdfDictionary(pdf);
        var font = new PdfDictionary(pdf);
        font.Elements.SetName("/Type", "/Font");
        font.Elements.SetName("/Subtype", "/Type1");
        font.Elements.SetName("/BaseFont", "/Helvetica");
        fonts.Elements["/F1"] = font;
        page.Resources.Elements["/Font"] = fonts;
        page.Contents.AppendContent().CreateStream("BT /F1 12 Tf 20 100 Td (Hello world) Tj ET"u8.ToArray());
        pdf.AddPage();
        pdf.AddPage();
        pdf.Save(path);
        return path;
    }

    [Fact]
    public void Split_ValidatesRangesBeforeWriting()
    {
        string path = Fixture();
        Assert.False(PdfEditor.Split(path, dir, "1, 3-4", default, null).Success);
        Assert.Single(Directory.GetFiles(dir));
        var result = PdfEditor.Split(path, dir, "2-3, 1", default, null);
        Assert.Equal(2, result.OutputCount);
        using var first = PdfReader.Open(result.OutputPath!, PdfDocumentOpenMode.Import);
        Assert.Equal(2, first.PageCount);
        Assert.Equal(3, PdfEditor.Split(path, dir, "", default, null).OutputCount);
        Assert.Equal(6, Directory.GetFiles(dir).Length);
    }

    [Fact]
    public void Edit_ChangesTextOnDuplicateOnly()
    {
        string path = Fixture();
        byte[] original = File.ReadAllBytes(path);
        var editor = new PdfEditor(path);
        var result = editor.Save([new(2, []), new(0, []), new(0, [new(EditKind.Replace, [], "there", "world")])], path, default);
        Assert.Equal(original, File.ReadAllBytes(path));
        using var doc = PdfReader.Open(result.OutputPath!, PdfDocumentOpenMode.Import);
        Assert.Equal(3, doc.PageCount);
        Assert.Contains("Hello world", Encoding.ASCII.GetString(doc.Pages[1].Contents.CreateSingleContent().Stream.Value));
        string edited = Encoding.ASCII.GetString(doc.Pages[2].Contents.CreateSingleContent().Stream.Value);
        Assert.Contains("Hello there", edited);
        Assert.DoesNotContain("world", edited);
    }

    [Fact]
    public async Task Edit_PreviewsCropRotationAndAnnotations()
    {
        var editor = new PdfEditor(Fixture());
        string picture = Path.Combine(dir, "picture.png");
        TestHelpers.CreateSolidImage(picture, MagickColors.Red, 200, 100, MagickFormat.Png);
        var plan = new PagePlan(0, [
            new(EditKind.Rotate, []),
            new(EditKind.Crop, [new(0,0), new(.5,1)]),
            new(EditKind.Picture, [new(.1,.1), new(.6,.6)], picture),
            new(EditKind.Highlight, [new(.3,.7), new(.8,.8)]),
            new(EditKind.Pen, [new(.1,.8), new(.4,.9)], Size: 3),
            new(EditKind.Text, [new(.5,.5)], "Sample")]);
        using var preview = new MagickImage(await editor.PreviewAsync(plan, default));
        Assert.InRange((double)preview.Width / preview.Height, .74, .76);
        var pixel = preview.GetPixels().GetPixel(240, 240).ToColor()!;
        Assert.True(pixel.R > 220 && pixel.G < 50);
    }

    [Fact]
    public void InvalidEdit_DoesNotLeaveOutput()
    {
        var editor = new PdfEditor(Fixture());
        Assert.Throws<InvalidOperationException>(() => editor.Save(
            [new(0, [new(EditKind.Replace, [], "new", "missing")])], Path.Combine(dir, "copy.pdf"), default));
        Assert.Single(Directory.GetFiles(dir));
    }

    [Fact]
    public async Task Office_RejectsUnsupportedInput()
    {
        var result = await OfficePdf.ConvertAsync(Fixture(), dir, OfficeEngine.Automatic, default);
        Assert.False(result.Success);
        Assert.Single(Directory.GetFiles(dir));
    }

    public sealed class OfficeFactAttribute : FactAttribute
    {
        public OfficeFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("COVERTIARCH_OFFICE_FIXTURES") == null)
                Skip = "Run packaging/office-smoke.ps1 to generate sample Office documents.";
        }
    }

    [OfficeFact]
    public async Task OfficeIntegration()
    {
        var folder = Environment.GetEnvironmentVariable("COVERTIARCH_OFFICE_FIXTURES")!;
        var engine = Enum.Parse<OfficeEngine>(Environment.GetEnvironmentVariable("COVERTIARCH_OFFICE_ENGINE")!);
        foreach (string name in new[] { "sample.docx", "workbook.xlsx", "slides.pptx" })
        {
            var result = await OfficePdf.ConvertAsync(Path.Combine(folder, name), dir, engine, default);
            Assert.True(result.Success, result.Error);
            using var pdf = PdfReader.Open(result.OutputPath!, PdfDocumentOpenMode.Import);
            Assert.True(pdf.PageCount > 0);
        }
    }
}
