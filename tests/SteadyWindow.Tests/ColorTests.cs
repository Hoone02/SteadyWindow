using SteadyWindow.UI;
using MColor = System.Windows.Media.Color;

namespace SteadyWindow.Tests;

public class ColorTests
{
    [Theory]
    [InlineData(0, 1, 1, 255, 0, 0)]
    [InlineData(120, 1, 1, 0, 255, 0)]
    [InlineData(240, 1, 1, 0, 0, 255)]
    [InlineData(60, 1, 1, 255, 255, 0)]
    [InlineData(0, 0, 1, 255, 255, 255)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    public void HsvToRgb(double h, double s, double v, byte r, byte g, byte b)
    {
        var c = ColorUtil.FromHsv(h, s, v);
        Assert.Equal((r, g, b), (c.R, c.G, c.B));
    }

    [Theory]
    [InlineData(255, 59, 59)]
    [InlineData(0, 229, 255)]
    [InlineData(74, 55, 40)]
    [InlineData(128, 128, 128)]
    public void RoundTripsThroughHsv(byte r, byte g, byte b)
    {
        var (h, s, v) = ColorUtil.ToHsv(MColor.FromRgb(r, g, b));
        var back = ColorUtil.FromHsv(h, s, v);
        Assert.InRange(Math.Abs(back.R - r), 0, 1);
        Assert.InRange(Math.Abs(back.G - g), 0, 1);
        Assert.InRange(Math.Abs(back.B - b), 0, 1);
    }

    [Fact]
    public void HexFormattingAndParsing()
    {
        Assert.Equal("#FF00FF66", ColorUtil.ToHex(MColor.FromArgb(255, 0, 255, 102)));
        Assert.True(ColorUtil.TryParse("#00e5ff", out var c));
        Assert.Equal((255, 0, 229, 255), (c.A, c.R, c.G, c.B));
        Assert.False(ColorUtil.TryParse("#zz", out _));
        Assert.False(ColorUtil.TryParse("", out _));
    }
}
