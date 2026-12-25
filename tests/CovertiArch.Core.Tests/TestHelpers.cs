using System.Text.RegularExpressions;
using ImageMagick;

namespace CovertiArch.Core.Tests;

internal static class TestHelpers
{
    public static string MakeTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), "covertiarch-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void SafeDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
    }

    public static void CreateSolidImage(string path, MagickColor color, uint width, uint height, MagickFormat format)
    {
        using var img = new MagickImage(color, width, height);
        img.Format = format;
        img.Write(path);
    }

    public static void CreateNoiseImage(string path, int width, int height, int seed)
    {
        var rnd = new Random(seed);
        byte[] pixels = new byte[width * height * 3];
        rnd.NextBytes(pixels);
        using var img = new MagickImage(MagickColors.Black, (uint)width, (uint)height);
        img.ReadPixels(pixels, new PixelReadSettings((uint)width, (uint)height, StorageType.Char, "RGB"));
        img.Format = MagickFormat.Png;
        img.Write(path);
    }

    public static void InjectExifOrientation(string jpegPath, ushort orientation)
    {
        byte[] jpg = File.ReadAllBytes(jpegPath);
        byte[] exif = new byte[36];
        byte[] header = { 0x45, 0x78, 0x69, 0x66, 0x00, 0x00, 0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00 };
        Array.Copy(header, 0, exif, 0, header.Length);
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
        ms.Write(jpg, 0, 2);
        ms.Write(app1, 0, app1.Length);
        ms.Write(jpg, 2, jpg.Length - 2);
        File.WriteAllBytes(jpegPath, ms.ToArray());
    }

    public static int CountPdfPages(string pdfPath)
    {
        string text = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdfPath));
        return Regex.Matches(text, @"/Type\s*/Page\b").Count;
    }

    public static List<(int Width, int Height)> GetPdfMediaBoxes(string pdfPath)
    {
        string text = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdfPath));
        var boxes = new List<(int, int)>();
        foreach (Match m in Regex.Matches(text, @"/MediaBox\s*\[\s*[\d.]+\s+[\d.]+\s+([\d.]+)\s+([\d.]+)\s*\]"))
        {
            int w = (int)Math.Round(double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
            int h = (int)Math.Round(double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
            boxes.Add((w, h));
        }
        return boxes;
    }
}
