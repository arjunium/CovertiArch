using CovertiArch.Core.Models;
using ImageMagick;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;
using PdfSharp.Fonts;

namespace CovertiArch.Core.Services;

public enum EditKind { Rotate, Crop, Text, Picture, Pen, Highlight, Replace }
public record PagePoint(double X, double Y);
public record PageEdit(EditKind Kind, PagePoint[] Points, string Text = "", string Find = "", double Size = 16);
public record PagePlan(int Index, PageEdit[] Edits)
{
    public string Label => $"Page {Index + 1}" + (Edits.Length > 0 ? $"  ·  {Edits.Length} edits" : "");
}

public sealed class PdfEditor
{
    static PdfEditor() => GlobalFontSettings.UseWindowsFontsUnderWindows = true;
    private readonly byte[] original;
    public int Count { get; }

    public PdfEditor(string path)
    {
        if (!PdfFiles.IsPdf(path)) throw new InvalidDataException("Choose a PDF document.");
        original = File.ReadAllBytes(path);
        using var stream = new MemoryStream(original, false);
        using var doc = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Count = doc.PageCount;
        if (Count == 0) throw new InvalidDataException("The document has no pages.");
    }

    public static ProcessResult Split(string source, string folder, string ranges, CancellationToken token, IProgress<double>? progress)
    {
        if (!PdfFiles.IsPdf(source)) return ProcessResult.Fail("Choose a PDF to split.");
        using var doc = PdfReader.Open(source, PdfDocumentOpenMode.Import);
        int count = doc.PageCount;
        if (count == 0) return ProcessResult.Fail("The document has no pages.");
        var groups = new List<(int Start, int End)>();
        if (string.IsNullOrWhiteSpace(ranges))
        {
            for (int n = 1; n <= count; n++) groups.Add((n, n));
        }
        else foreach (string part in ranges.Split(','))
        {
            var values = part.Split('-');
            if (values.Length > 2 || !int.TryParse(values[0], out int first) ||
                !int.TryParse(values[^1], out int last) || first < 1 || last < first || last > count)
                return ProcessResult.Fail($"Invalid range '{part}'. Use pages 1–{count}, for example 1-3, 4.");
            groups.Add((first, last));
        }
        Directory.CreateDirectory(folder);
        string? firstPath = null;
        int saved = 0;
        foreach (var (start, end) in groups)
        {
            token.ThrowIfCancellationRequested();
            using var part = new PdfDocument();
            part.Pages.InsertRange(0, doc, start - 1, end - start + 1);
            string suffix = start == end ? $"page_{start:D3}" : $"pages_{start:D3}-{end:D3}";
            string path = FileNameUtil.GetUniquePath(Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(source)}_{suffix}.pdf"));
            PdfFiles.Write(path, s => part.Save(s, false), token);
            firstPath ??= path;
            saved++;
            progress?.Report((double)saved / groups.Count);
        }
        return ProcessResult.Ok(firstPath!, saved);
    }

    public async Task<byte[]> PreviewAsync(PagePlan plan, CancellationToken token)
    {
        using var buffer = new MemoryStream();
        Build([plan], buffer, token);
        buffer.Position = 0;
        using var random = buffer.AsRandomAccessStream();
        var pdf = await Windows.Data.Pdf.PdfDocument.LoadFromStreamAsync(random).AsTask(token);
        using var page = pdf.GetPage(0);
        double scale = 1600 / Math.Max(page.Size.Width, page.Size.Height);
        using var image = await PdfFiles.RenderPageAsync(page, (uint)Math.Max(1, page.Size.Width * scale),
            (uint)Math.Max(1, page.Size.Height * scale), token);
        return image.ToByteArray(MagickFormat.Png);
    }

    public ProcessResult Save(IReadOnlyList<PagePlan> plans, string desired, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(desired))!);
        string output = FileNameUtil.GetUniquePath(desired);
        PdfFiles.Write(output, s => Build(plans, s, token), token);
        return ProcessResult.Ok(output);
    }

    private void Build(IReadOnlyList<PagePlan> plans, Stream destination, CancellationToken token)
    {
        if (plans.Count == 0) throw new InvalidOperationException("Keep at least one page.");
        using var output = new PdfDocument();
        using var input = new MemoryStream(original, false);
        using var source = PdfReader.Open(input, PdfDocumentOpenMode.Import);
        var seen = new HashSet<int>();
        foreach (var plan in plans)
        {
            token.ThrowIfCancellationRequested();
            // Independent imports prevent edits on a duplicate from changing its sibling.
            using var copy = seen.Add(plan.Index) ? null : new MemoryStream(original, false);
            using var duplicate = copy == null ? null : PdfReader.Open(copy, PdfDocumentOpenMode.Import);
            var page = output.AddPage((duplicate ?? source).Pages[plan.Index]);
            foreach (var edit in plan.Edits) Apply(page, edit);
        }
        output.Save(destination, false);
    }

    private static void Apply(PdfPage page, PageEdit edit)
    {
        int angle = (page.Rotate % 360 + 360) % 360;
        if (edit.Kind == EditKind.Rotate) { page.Rotate = (angle + 90) % 360; return; }
        if (edit.Kind == EditKind.Replace) { Replace(page, edit); return; }
        var media = page.MediaBox;
        var box = page.CropBoxReadOnly;
        if (box.Width <= 0 || box.Height <= 0) box = media;
        double width = angle % 180 == 0 ? box.Width : box.Height;
        double height = angle % 180 == 0 ? box.Height : box.Width;
        var points = edit.Points.Select(p => new XPoint(p.X * width, p.Y * height)).ToArray();
        var a = points[0];
        var b = points[^1];
        if (edit.Kind == EditKind.Crop)
        {
            // Transform visual top-left coordinates back into PDF bottom-left coordinates.
            XPoint Map(XPoint p) => angle switch
            {
                90 => new(box.X1 + p.Y, box.Y1 + p.X),
                180 => new(box.X2 - p.X, box.Y1 + p.Y),
                270 => new(box.X2 - p.Y, box.Y2 - p.X),
                _ => new(box.X1 + p.X, box.Y2 - p.Y)
            };
            var rect = new XRect(Map(a), Map(b));
            if (rect.Width < 1 || rect.Height < 1) throw new InvalidOperationException("Select a larger crop area.");
            page.CropBox = new PdfRectangle(rect);
            return;
        }

        page.Rotate = 0;
        using (var g = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append))
        {
            g.TranslateTransform(angle is 180 or 270 ? box.X2 : box.X1,
                media.Height - (angle is 90 or 180 ? box.Y1 : box.Y2));
            g.RotateTransform(-angle);
            switch (edit.Kind)
            {
                case EditKind.Text:
                    g.DrawString(edit.Text, new XFont("Arial", edit.Size), XBrushes.Black, a, XStringFormats.TopLeft);
                    break;
                case EditKind.Highlight:
                    g.DrawRectangle(new XSolidBrush(XColor.FromArgb(100, 255, 212, 0)), new XRect(a, b));
                    break;
                case EditKind.Pen:
                    g.DrawLines(new XPen(XColors.RoyalBlue, edit.Size), points);
                    break;
                case EditKind.Picture:
                    using (var image = new MagickImage(edit.Text))
                    {
                        image.AutoOrient();
                        using var data = new MemoryStream(image.ToByteArray(MagickFormat.Png));
                        using var picture = XImage.FromStream(data);
                        var rect = new XRect(a, b);
                        double scale = Math.Min(rect.Width / image.Width, rect.Height / image.Height);
                        g.DrawImage(picture, rect.X, rect.Y, image.Width * scale, image.Height * scale);
                    }
                    break;
            }
        }
        page.Rotate = angle;
    }

    private static void Replace(PdfPage page, PageEdit edit)
    {
        if (string.IsNullOrEmpty(edit.Find) || (edit.Find + edit.Text).Any(c => c < 32 || c > 126))
            throw new InvalidOperationException("Enter a search phrase and use basic Latin characters.");
        var content = ContentReader.ReadContent(page);
        bool changed = false, simple = false;
        foreach (var op in content.OfType<COperator>())
        {
            if (op.Name == "Tf")
            {
                var font = page.Resources.Elements.GetDictionary("/Font")?.Elements.GetDictionary(op.Operands[0].ToString()!);
                simple = font?.Elements.GetName("/Subtype") is "/Type1" or "/TrueType" &&
                    (font.Elements["/Encoding"] is null or PdfName { Value: "/WinAnsiEncoding" or "/StandardEncoding" });
            }
            if (op.Name == "BI") throw new InvalidOperationException("Inline image content cannot be rewritten safely.");
            if (!simple || op.Name is not ("Tj" or "TJ" or "'" or "\"")) continue;
            var items = op.Name == "TJ" ? (CSequence)op.Operands[0] : op.Operands;
            foreach (var str in items.OfType<CString>())
            {
                if (!str.Value.Contains(edit.Find, StringComparison.Ordinal)) continue;
                str.Value = str.Value.Replace(edit.Find, edit.Text, StringComparison.Ordinal);
                changed = true;
            }
        }
        if (!changed) throw new InvalidOperationException("No editable match. Try a shorter phrase. Scans, split text and custom fonts may require adding new text instead.");
        page.Contents.ReplaceContent(content);
    }
}
