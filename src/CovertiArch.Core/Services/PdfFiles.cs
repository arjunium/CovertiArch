using CovertiArch.Core.Models;
using ImageMagick;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Windows.Data.Pdf;
using Windows.Storage.Streams;
using PdfDocument = PdfSharp.Pdf.PdfDocument;

namespace CovertiArch.Core.Services;

internal static class PdfFiles
{
    public static bool IsPdf(string path) =>
        string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase);

    // Commit only completed files. File.Move also protects against concurrent name collisions.
    public static void Write(string path, Action<Stream> save, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var temp = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (file) save(file);
            token.ThrowIfCancellationRequested();
            File.Move(temp, path);
        }
        finally { File.Delete(temp); }
    }

    public static void Append(PdfDocument output, string path, int quality)
    {
        if (OfficePdf.Supports(path)) throw new InvalidDataException("Convert Office files to PDF before merging.");
        if (IsPdf(path))
        {
            using var input = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            if (input.PageCount == 0) throw new InvalidDataException("PDF has no pages.");
            output.Pages.InsertRange(output.PageCount, input);
            return;
        }

        using var image = new MagickImage(path);
        image.AutoOrient();
        image.BackgroundColor = MagickColors.White;
        image.Alpha(AlphaAction.Remove);
        image.Quality = (uint)Math.Clamp(quality, 1, 100);
        using var jpeg = new MemoryStream(image.ToByteArray(MagickFormat.Jpeg));
        using var picture = XImage.FromStream(jpeg);
        var page = output.AddPage();
        page.Width = XUnit.FromPoint(image.Width);
        page.Height = XUnit.FromPoint(image.Height);
        using var graphics = XGraphics.FromPdfPage(page);
        graphics.DrawImage(picture, 0, 0, image.Width, image.Height);
    }

    public static async Task<ProcessResult> RenderAsync(string source, string folder, ConvertSettings settings,
        CancellationToken token, IProgress<double>? progress)
    {
        var saved = new List<string>();
        try
        {
            token.ThrowIfCancellationRequested();
            if (settings.PdfDpi is < 36 or > 600)
                return ProcessResult.Fail("Choose a PDF resolution between 36 and 600 DPI.");
            using var input = File.OpenRead(source);
            using var random = input.AsRandomAccessStream();
            var pdf = await Windows.Data.Pdf.PdfDocument.LoadFromStreamAsync(random).AsTask(token);
            if (pdf.PageCount == 0) return ProcessResult.Fail("PDF has no pages.");
            Directory.CreateDirectory(folder);
            var (extension, format, quality) = settings.Format switch
            {
                OutputImageFormat.Png => ("png", MagickFormat.Png, 0),
                OutputImageFormat.WebP => ("webp", MagickFormat.WebP, settings.WebPQuality),
                _ => ("jpg", MagickFormat.Jpeg, settings.JpgQuality)
            };
            for (uint i = 0; i < pdf.PageCount; i++)
            {
                token.ThrowIfCancellationRequested();
                using var page = pdf.GetPage(i);
                // Windows reports page dimensions in 96-DPI device-independent units.
                double w = Math.Max(1, Math.Round(page.Size.Width * settings.PdfDpi / 96));
                double h = Math.Max(1, Math.Round(page.Size.Height * settings.PdfDpi / 96));
                if (w * h > 64_000_000 || w > 32767 || h > 32767)
                    throw new InvalidDataException($"Page {i + 1} is too large. Reduce the PDF DPI.");
                using var image = await RenderPageAsync(page, (uint)w, (uint)h, token);
                image.Density = new Density(settings.PdfDpi, DensityUnit.PixelsPerInch);
                if (quality != 0) image.Quality = (uint)Math.Clamp(quality, 1, 100);
                string name = $"{Path.GetFileNameWithoutExtension(source)}_page_{i + 1:D3}.{extension}";
                string path = FileNameUtil.GetUniquePath(Path.Combine(folder, name));
                Write(path, output => image.Write(output, format), token);
                saved.Add(path);
                progress?.Report((i + 1.0) / pdf.PageCount);
            }
            return ProcessResult.Ok(saved[0], saved.Count);
        }
        catch (Exception ex)
        {
            string error = ex is OperationCanceledException ? "Canceled." : "Cannot export PDF: " + ex.Message;
            if (saved.Count > 0) error += $" {saved.Count} completed pages saved.";
            return ProcessResult.Fail(error);
        }
    }

    internal static async Task<MagickImage> RenderPageAsync(Windows.Data.Pdf.PdfPage page, uint w, uint h,
        CancellationToken token)
    {
        using var buffer = new InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(buffer, new PdfPageRenderOptions
        {
            DestinationWidth = w, DestinationHeight = h,
            BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255)
        }).AsTask(token);
        buffer.Seek(0);
        using var stream = buffer.AsStreamForRead();
        var image = new MagickImage(stream);
        try
        {
            // Windows can additionally apply desktop display scaling to the rendered bitmap.
            if (image.Width != w || image.Height != h)
                image.Resize(new MagickGeometry(w, h) { IgnoreAspectRatio = true });
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    public static async Task<ProcessResult> CompressAsync(string source, string folder, CompressSettings settings,
        CancellationToken token, IProgress<double>? progress)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (settings.MaxSizeKb < 1) return ProcessResult.Fail("Enter a target of at least 1 KB.");
            byte[] original = File.ReadAllBytes(source);
            long best = original.LongLength;
            ProcessResult Save(MemoryStream result, bool imageOnly)
            {
                Directory.CreateDirectory(folder);
                string path = FileNameUtil.GetUniquePath(Path.Combine(folder,
                    Path.GetFileNameWithoutExtension(source) + "_compressed.pdf"));
                Write(path, result.WriteTo, token);
                progress?.Report(1);
                return new ProcessResult { Success = true, OutputCount = 1, OutputPath = path, ImageOnlyPdf = imageOnly };
            }
            // Always start from the source to avoid compounding JPEG losses.
            (int Quality, double Scale)[] trials = [(0, 1), (85, 1), (65, 1), (45, 1),
                (55, .75), (50, .5), (45, .35), (40, .25)];
            for (int i = 0; i < trials.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                using var input = new MemoryStream(original, writable: false);
                using var pdf = PdfReader.Open(input, PdfDocumentOpenMode.Modify);
                if (pdf.PageCount == 0) return ProcessResult.Fail("PDF has no pages.");
                if (original.LongLength <= settings.MaxBytes)
                    return new ProcessResult { Success = true };
                pdf.Options.CompressContentStreams = true;
                pdf.Options.FlateEncodeMode = PdfFlateEncodeMode.BestCompression;
                bool eligible = false;
                foreach (var obj in pdf.Internals.GetAllObjects().OfType<PdfDictionary>())
                {
                    token.ThrowIfCancellationRequested();
                    if (obj.Stream == null) continue;
                    if (CanRecode(obj))
                    {
                        eligible = true;
                        if (i > 0) Recode(obj, trials[i].Quality, trials[i].Scale);
                    }
                    if (!obj.Elements.ContainsKey("/Filter")) obj.Stream.Zip();
                }
                using var result = new MemoryStream();
                pdf.Save(result, false);
                best = Math.Min(best, result.Length);
                progress?.Report((i + 1.0) / trials.Length * (settings.AllowImageOnlyPdf ? .4 : 1));
                if (result.Length <= settings.MaxBytes)
                    return Save(result, false);
                if (!eligible) break;
            }
            if (settings.AllowImageOnlyPdf)
            {
                using var compact = await ImageOnlyPdf.FitAsync(original, settings.MaxBytes, token, progress);
                if (compact.Length <= settings.MaxBytes) return Save(compact, true);
                best = Math.Min(best, compact.Length);
            }
            string constraint = settings.AllowImageOnlyPdf ? "with all pages" : "while keeping text and links";
            return ProcessResult.Fail($"Cannot reach {settings.MaxSizeKb} KB {constraint}. " +
                $"Smallest size found: {Math.Ceiling(best / 1024d)} KB. Try a larger target.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ProcessResult.Fail("Cannot compress PDF: " + ex.Message);
        }
    }

    // Avoid changing masks, indexed palettes, custom transfer functions and predictors.
    private static bool CanRecode(PdfDictionary obj)
    {
        var e = obj.Elements;
        return e["/Subtype"] is PdfName { Value: "/Image" } &&
            e["/ColorSpace"] is PdfName && e["/Filter"] is null or PdfName &&
            e.GetName("/ColorSpace") is "/DeviceRGB" or "/DeviceGray" &&
            e.GetInteger("/BitsPerComponent") == 8 &&
            e.GetName("/Filter") is "" or "/DCTDecode" or "/FlateDecode" &&
            !e.ContainsKey("/DecodeParms") && !e.ContainsKey("/Decode") &&
            !e.ContainsKey("/SMask") && !e.ContainsKey("/Mask") && !e.ContainsKey("/ImageMask");
    }

    private static void Recode(PdfDictionary obj, int quality, double scale)
    {
        var e = obj.Elements;
        int w = e.GetInteger("/Width"), h = e.GetInteger("/Height");
        if (w <= 0 || h <= 0 || (long)w * h > 64_000_000) return;
        using var image = new MagickImage();
        if (e.GetName("/Filter") == "/DCTDecode")
            image.Read(obj.Stream.Value, MagickFormat.Jpeg);
        else
        {
            bool gray = e.GetName("/ColorSpace") == "/DeviceGray";
            var pixels = obj.Stream.UnfilteredValue;
            if (pixels.Length != w * h * (gray ? 1 : 3)) return;
            image.ReadPixels(pixels, new PixelReadSettings((uint)w, (uint)h, StorageType.Char, gray ? "I" : "RGB"));
        }
        if (scale < 1) image.Resize((uint)Math.Max(1, w * scale), (uint)Math.Max(1, h * scale));
        image.Strip();
        image.Quality = (uint)quality;
        var bytes = image.ToByteArray(MagickFormat.Jpeg);
        if (bytes.Length >= obj.Stream.Value.Length) return;
        obj.Stream.Value = bytes;
        e.SetName("/Filter", "/DCTDecode");
        using var encoded = new MagickImage(bytes);
        e.SetName("/ColorSpace", encoded.ColorSpace == ColorSpace.Gray ? "/DeviceGray" : "/DeviceRGB");
        e.SetInteger("/Width", (int)image.Width);
        e.SetInteger("/Height", (int)image.Height);
    }
}
