using CovertiArch.Core.Services;

namespace CovertiArch.Core.Tests;

public class FileNameUtilTests
{
    [Fact]
    public void GetUniquePath_ReturnsSame_WhenNotExists()
    {
        string dir = Path.Combine(Path.GetTempPath(), "covertiarch-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "photo.jpg");
            string result = FileNameUtil.GetUniquePath(path);
            Assert.Equal(path, result);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void GetUniquePath_AddsSuffix_WhenExists()
    {
        string dir = Path.Combine(Path.GetTempPath(), "covertiarch-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string path = Path.Combine(dir, "photo.jpg");
            File.WriteAllText(path, "x");
            string result = FileNameUtil.GetUniquePath(path);
            Assert.Equal(Path.Combine(dir, "photo_1.jpg"), result);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void SanitizeFileName_ReplacesInvalidChars()
    {
        string name = "a:b*c?d";
        string sanitized = FileNameUtil.SanitizeFileName(name);
        Assert.DoesNotContain(":", sanitized);
        Assert.DoesNotContain("*", sanitized);
        Assert.DoesNotContain("?", sanitized);
        Assert.Contains("a", sanitized);
    }
}
