using CovertiArch.Core.Models;
using CovertiArch.Core.Services;
using ImageMagick;

namespace CovertiArch.Core.Tests;

public class BatchProcessorTests
{
    [Fact]
    public async Task RunAsync_OneCorruptFileDoesNotStopBatch()
    {
        string dir = Path.Combine(Path.GetTempPath(), "covertiarch-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string good1 = Path.Combine(dir, "good1.png");
            string bad = Path.Combine(dir, "broken.png");
            string good2 = Path.Combine(dir, "good2.png");
            using (var img = new MagickImage(MagickColors.Red, 30, 30)) { img.Format = MagickFormat.Png; img.Write(good1); }
            File.WriteAllText(bad, "not an image");
            using (var img = new MagickImage(MagickColors.Blue, 30, 30)) { img.Format = MagickFormat.Png; img.Write(good2); }

            var items = new[] { good1, bad, good2 }.Select(p => new FileItem { SourcePath = p }).ToList();
            var options = new BatchOptions { Tool = ToolKind.Convert, OutputDirectory = dir, Convert = new ConvertSettings { Format = OutputImageFormat.Jpg } };

            var processor = new BatchProcessor(new MagickImageProcessor());
            var outcome = await processor.RunAsync(items, options, CancellationToken.None);

            Assert.Equal(2, outcome.Succeeded);
            Assert.Equal(1, outcome.Failed);
            Assert.Equal(FileWorkStatus.Done, items[0].Status);
            Assert.Equal(FileWorkStatus.Failed, items[1].Status);
            Assert.NotEmpty(items[1].Message!);
            Assert.Equal(FileWorkStatus.Done, items[2].Status);
            Assert.True(File.Exists(items[0].OutputPath));
            Assert.True(File.Exists(items[2].OutputPath));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }
}
