using CovertiArch.Core.Services;

namespace CovertiArch.Core.Tests;

public class TargetSizeOptimizerTests
{
    [Fact]
    public void FindHighestFittingQuality_ReturnsHighestQualityWithinBudget()
    {
        // Fake encoder whose output size is exactly quality * 10 bytes.
        byte[] minBytes = new byte[40 * 10];
        var (bytes, quality) = TargetSizeOptimizer.FindHighestFittingQuality(
            minBytes, 40, 750, q => new byte[q * 10]);

        Assert.Equal(75, quality);
        Assert.Equal(750, bytes.Length);
    }

    [Fact]
    public void FindHighestFittingQuality_ReturnsMinQuality_WhenNothingHigherFits()
    {
        byte[] minBytes = new byte[40 * 10];
        var (bytes, quality) = TargetSizeOptimizer.FindHighestFittingQuality(
            minBytes, 40, 405, q => new byte[q * 10]);

        Assert.Equal(40, quality);
        Assert.Equal(400, bytes.Length);
    }
}
