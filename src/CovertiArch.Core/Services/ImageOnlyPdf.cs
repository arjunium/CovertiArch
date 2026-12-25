using System.IO.Compression;
using System.Text;
using ImageMagick;
using Windows.Data.Pdf;

namespace CovertiArch.Core.Services;

// A minimal PDF with one bitmap per page. No page content, metadata or actions
// from the source are copied. Count the entire file, including the cross-reference table.
internal sealed class ImageOnlyPdf
{
    private readonly MemoryStream output = new();
    private readonly List<long> offsets = [];

    public static async Task<MemoryStream> FitAsync(byte[] original, long limit, CancellationToken token,
        IProgress<double>? progress)
    {
        using var input = new MemoryStream(original, writable: false);
        using var stream = input.AsRandomAccessStream();
        var pdf = await PdfDocument.LoadFromStreamAsync(stream).AsTask(token);
        if (pdf.PageCount == 0) throw new InvalidDataException("PDF has no pages.");

        // Allocate more pixels when there is more room per page. Adjust the next
        // attempt using the actual encoded size, without resampling previous JPEGs.
        double budget = (double)limit / pdf.PageCount;
        double edge = Math.Clamp(Math.Sqrt(budget * 18), 128, 2400);
        int[] qualities = [80, 60, 45, 32, 22, 14, 8, 3, 1];
        MemoryStream? best = null;
        for (int pass = 0; pass < qualities.Length; pass++)
        {
            var writer = new ImageOnlyPdf();
            writer.Begin(pdf.PageCount);
            for (uint i = 0; i < pdf.PageCount; i++)
            {
                token.ThrowIfCancellationRequested();
                using var page = pdf.GetPage(i);
                double scale = edge / Math.Max(page.Size.Width, page.Size.Height);
                uint w = (uint)Math.Max(1, Math.Round(page.Size.Width * scale));
                uint h = (uint)Math.Max(1, Math.Round(page.Size.Height * scale));
                using var image = await PdfFiles.RenderPageAsync(page, w, h, token);
                token.ThrowIfCancellationRequested();
                writer.AddPage(page.Size.Width * .75, page.Size.Height * .75, image, qualities[pass]);
                progress?.Report(.4 + .59 * (pass + (i + 1d) / pdf.PageCount) / qualities.Length);
            }
            writer.Finish();
            long size = writer.output.Length;
            if (best == null || size < best.Length)
            {
                best?.Dispose();
                best = writer.output;
            }
            else writer.output.Dispose();
            if (best.Length <= limit || (edge <= 8 && qualities[pass] <= 14)) break;
            double ratio = Math.Sqrt((double)limit / size);
            edge = pass == qualities.Length - 2 ? 8 : Math.Max(8, edge * Math.Clamp(ratio, .35, .9));
        }
        return best!;
    }

    private void Text(string text) => output.Write(Encoding.ASCII.GetBytes(text));

    private void Object(string body)
    {
        offsets.Add(output.Position);
        Text($"{offsets.Count} 0 obj\n{body}\nendobj\n");
    }

    private void Begin(uint count)
    {
        Text("%PDF-1.4\n");
        output.Write([37, 226, 227, 207, 211, 10]);
        Object("<</Type/Catalog/Pages 2 0 R>>");
        var kids = new StringBuilder();
        for (uint i = 0; i < count; i++) kids.Append($"{3 + i * 3} 0 R ");
        Object($"<</Type/Pages/Count {count}/Kids[{kids}]>>");
    }

    private void AddPage(double width, double height, MagickImage image, int quality)
    {
        string w = FormattableString.Invariant($"{width:0.###}");
        string h = FormattableString.Invariant($"{height:0.###}");
        int id = offsets.Count + 1;
        Object($"<</Type/Page/Parent 2 0 R/MediaBox[0 0 {w} {h}]/Resources<</XObject<</I {id+2} 0 R>>>>/Contents {id+1} 0 R>>");
        string draw = $"q {w} 0 0 {h} 0 0 cm /I Do Q";
        Object($"<</Length {draw.Length}>>\nstream\n{draw}\nendstream");

        image.Strip();
        image.Alpha(AlphaAction.Remove);
        bool gray = quality <= 14;
        image.ColorType = gray ? ColorType.Grayscale : ColorType.TrueColor;
        image.Quality = (uint)quality;
        byte[] bytes = image.ToByteArray(MagickFormat.Jpeg);
        string filter = "DCTDecode";
        // At thumbnail sizes even the JPEG header can exceed the remaining budget.
        if (gray && Math.Max(image.Width, image.Height) <= 128)
        {
            using var compressed = new MemoryStream();
            using (var z = new ZLibStream(compressed, CompressionLevel.SmallestSize, true))
                z.Write(image.ToByteArray(MagickFormat.Gray));
            if (compressed.Length < bytes.Length)
            {
                bytes = compressed.ToArray();
                filter = "FlateDecode";
            }
        }
        string color = gray ? "DeviceGray" : "DeviceRGB";
        offsets.Add(output.Position);
        Text($"{id+2} 0 obj\n<</Type/XObject/Subtype/Image/Width {image.Width}/Height {image.Height}" +
            $"/ColorSpace/{color}/BitsPerComponent 8/Filter/{filter}/Length {bytes.Length}>>\nstream\n");
        output.Write(bytes);
        Text("\nendstream\nendobj\n");
    }

    private void Finish()
    {
        long start = output.Position;
        Text($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets) Text($"{offset:D10} 00000 n \n");
        Text($"trailer\n<</Size {offsets.Count + 1}/Root 1 0 R>>\nstartxref\n{start}\n%%EOF\n");
    }
}
