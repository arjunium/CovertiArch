using CovertiArch.Core.Models;
using CovertiArch.Core.Services;

namespace CovertiArch.Core.Tests;

public class ResizeCalculatorTests
{
    [Fact]
    public void Pixels_Locked_DerivesHeightFromWidth()
    {
        var target = ResizeCalculator.Calculate(800, 600, new ResizeSettings
        {
            Unit = ResizeUnit.Pixels, Width = 400, Height = 0, LockAspectRatio = true
        });
        Assert.Equal(400, target.Width);
        Assert.Equal(300, target.Height);
        Assert.True(target.IgnoreAspectRatio); // exact aspect-derived pair
    }

    [Fact]
    public void Pixels_Locked_FitsWithinBoundingBox()
    {
        var target = ResizeCalculator.Calculate(800, 600, new ResizeSettings
        {
            Unit = ResizeUnit.Pixels, Width = 400, Height = 400, LockAspectRatio = true
        });
        Assert.Equal(400, target.Width);
        Assert.Equal(400, target.Height);
        Assert.False(target.IgnoreAspectRatio); // Magick.NET fits within this box preserving aspect ratio
    }

    [Fact]
    public void Pixels_Unlocked_UsesExactDimensions()
    {
        var target = ResizeCalculator.Calculate(800, 600, new ResizeSettings
        {
            Unit = ResizeUnit.Pixels, Width = 100, Height = 200, LockAspectRatio = false
        });
        Assert.Equal(100, target.Width);
        Assert.Equal(200, target.Height);
        Assert.True(target.IgnoreAspectRatio);
    }

    [Fact]
    public void Centimeters_ConvertsUsingDpi()
    {
        var target = ResizeCalculator.Calculate(800, 600, new ResizeSettings
        {
            Unit = ResizeUnit.Centimeters, Width = 2.54, Height = 0, Dpi = 300, LockAspectRatio = true
        });
        Assert.Equal(300, target.Width);
        Assert.Equal(225, target.Height);
    }

    [Fact]
    public void Inches_ConvertsUsingDpi()
    {
        var target = ResizeCalculator.Calculate(600, 400, new ResizeSettings
        {
            Unit = ResizeUnit.Inches, Width = 0, Height = 2, Dpi = 150, LockAspectRatio = true
        });
        Assert.Equal(450, target.Width);
        Assert.Equal(300, target.Height);
    }

    [Theory]
    [InlineData(0, 0, true, 300)]
    [InlineData(100, 0, false, 300)]
    [InlineData(0, 100, false, 300)]
    [InlineData(100, 100, true, 0)]
    [InlineData(-1, 100, true, 300)]
    public void InvalidSettings_Throw(double width, double height, bool locked, double dpi)
    {
        Assert.Throws<InvalidOperationException>(() => ResizeCalculator.Calculate(800, 600, new ResizeSettings
        {
            Unit = ResizeUnit.Pixels, Width = width, Height = height, LockAspectRatio = locked, Dpi = dpi
        }));
    }
}
