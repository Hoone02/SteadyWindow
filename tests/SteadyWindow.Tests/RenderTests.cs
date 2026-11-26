using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SteadyWindow.Overlay;
using SteadyWindow.Settings;
using Size = System.Windows.Size;
using Color = System.Windows.Media.Color;

namespace SteadyWindow.Tests;

/// <summary>오버레이를 화면에 띄우지 않고 메모리에서 그려서 결과 픽셀을 확인한다.</summary>
public class RenderTests
{
    internal static byte[] Render(OverlaySettings s, int w, int h, string? savePath = null)
    {
        byte[] pixels = Array.Empty<byte>();
        Exception? error = null;
        var t = new Thread(() =>
        {
            try
            {
                var r = new OverlayRenderer { Settings = s };
                r.Measure(new Size(w, h));
                r.Arrange(new Rect(0, 0, w, h));
                var bg = new DrawingVisual();
                using (var dc = bg.RenderOpen())
                    dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(40, 40, 46)), null, new Rect(0, 0, w, h));
                var bmp = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(bg);
                bmp.Render(r); // 배경 위에 오버레이를 그대로 겹친다
                pixels = new byte[w * h * 4];
                bmp.CopyPixels(pixels, w * 4, 0);
                if (savePath != null)
                {
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bmp));
                    using var f = File.Create(savePath);
                    enc.Save(f);
                }
            }
            catch (Exception ex) { error = ex; }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        if (error != null) throw error;
        return pixels;
    }

    internal static int Brightness(byte[] px, int w, int x, int y)
    {
        int i = (y * w + x) * 4;
        return (px[i] + px[i + 1] + px[i + 2]) / 3;
    }

    [Fact]
    public void EdgeMarksDrawAtEdgeCentersAndLeaveMiddleClear()
    {
        var s = new OverlaySettings
        {
            CrosshairEnabled = false, DynamicVignetteEnabled = false,
            EdgeMarksEnabled = true, EdgeMarkLength = 60, EdgeMarkThickness = 10, EdgeMarkOpacity = 1, EdgeMarkOutline = false,
        };
        int w = 640, h = 360;
        var save = Environment.GetEnvironmentVariable("STEADYWINDOW_RENDER_OUT");
        var px = Render(s, w, h, save);
        int bg = Brightness(px, w, 5, 5);
        Assert.True(Brightness(px, w, w / 2, 20) > bg + 100, "top mark");
        Assert.True(Brightness(px, w, w / 2, h - 20) > bg + 100, "bottom mark");
        Assert.True(Brightness(px, w, 20, h / 2) > bg + 100, "left mark");
        Assert.True(Brightness(px, w, w - 20, h / 2) > bg + 100, "right mark");
        Assert.InRange(Brightness(px, w, w / 2, h / 2) - bg, -5, 5);       // 가운데는 비어 있다
        Assert.InRange(Brightness(px, w, w / 2, 100) - bg, -5, 5);         // 막대 길이(60) 밖
    }

    [Fact]
    public void EdgeMarksRespectDirection()
    {
        var s = new OverlaySettings
        {
            CrosshairEnabled = false, DynamicVignetteEnabled = false,
            EdgeMarksEnabled = true, EdgeMarkDirection = LineDirection.Horizontal, EdgeMarkOpacity = 1, EdgeMarkOutline = false,
        };
        int w = 400, h = 300;
        var px = Render(s, w, h);
        int bg = Brightness(px, w, 5, 5);
        Assert.True(Brightness(px, w, 10, h / 2) > bg + 100);              // 좌우는 있음
        Assert.InRange(Brightness(px, w, w / 2, 10) - bg, -5, 5);          // 상하는 없음
    }
}

public class LineGapRenderTests
{
    [Fact]
    public void LargeGapLeavesLinesOnlyNearEdges()
    {
        var s = new SteadyWindow.Settings.OverlaySettings
        {
            CrosshairEnabled = false, DynamicVignetteEnabled = false,
            LinesEnabled = true, LineGapRatio = 0.9, LineOpacity = 1, LineThickness = 4, LineOutline = false,
        };
        int w = 600, h = 400;
        var px = RenderTestsAccess.Render(s, w, h, Environment.GetEnvironmentVariable("STEADYWINDOW_RENDER_OUT2"));
        int bg = RenderTestsAccess.Brightness(px, w, 5, 5);
        Assert.True(RenderTestsAccess.Brightness(px, w, 10, h / 2) > bg + 100, "line near left edge");
        Assert.InRange(RenderTestsAccess.Brightness(px, w, w / 4, h / 2) - bg, -5, 5);  // 가운데 쪽은 비어 있음
        Assert.True(RenderTestsAccess.Brightness(px, w, w / 2, 8) > bg + 100, "line near top edge");
        Assert.InRange(RenderTestsAccess.Brightness(px, w, w / 2, h / 4) - bg, -5, 5);
    }
}

internal static class RenderTestsAccess
{
    public static byte[] Render(SteadyWindow.Settings.OverlaySettings s, int w, int h, string? save = null) => RenderTests.Render(s, w, h, save);
    public static int Brightness(byte[] px, int w, int x, int y) => RenderTests.Brightness(px, w, x, y);
}


public class VignetteShapeTests
{
    [Fact]
    public void CenterIsClearAndCornersAreDark()
    {
        Assert.Equal(0, VignetteWindow.AlphaAt(200, 150, 400, 300, 0.65));
        Assert.True(VignetteWindow.AlphaAt(0, 0, 400, 300, 0.65) > 0.7);
    }

    [Fact]
    public void LargerRangeDarkensCloserToCenter()
    {
        double small = VignetteWindow.AlphaAt(290, 150, 400, 300, 0.2);
        double large = VignetteWindow.AlphaAt(290, 150, 400, 300, 1.0);
        Assert.True(large > small + 0.1, $"small={small} large={large}");
    }

    [Fact]
    public void AlphaGrowsMonotonicallyTowardTheEdge()
    {
        double prev = 0;
        for (int x = 200; x <= 400; x += 10)
        {
            double a = VignetteWindow.AlphaAt(x, 150, 400, 300, 0.65);
            Assert.True(a >= prev - 1e-9);
            Assert.InRange(a, 0, 1);
            prev = a;
        }
    }
}

public class DotGridRenderTests
{
    private static SteadyWindow.Settings.OverlaySettings Dots(SteadyWindow.Settings.DotPattern pattern, double gap) => new()
    {
        CrosshairEnabled = false, DynamicVignetteEnabled = false,
        DotGridEnabled = true, DotGridPattern = pattern, DotGridSpacing = 50, DotGridSize = 8,
        DotGridCenterGap = gap, DotGridOpacity = 1, DotGridOutline = false,
    };

    [Fact]
    public void DotsAreTiledFromCenterAndCenterCanBeCleared()
    {
        int w = 600, h = 400;
        var px = RenderTestsAccess.Render(Dots(SteadyWindow.Settings.DotPattern.Grid, 0.3), w, h,
            Environment.GetEnvironmentVariable("STEADYWINDOW_RENDER_DOTS"));
        int bg = RenderTestsAccess.Brightness(px, w, 25, 25);           // 점 사이
        Assert.True(RenderTestsAccess.Brightness(px, w, 300 - 250, 200 - 150) > bg + 100, "dot on grid (50,50)");
        Assert.True(RenderTestsAccess.Brightness(px, w, 300 + 250, 200) > bg + 100, "dot on grid (550,200)");
        Assert.InRange(RenderTestsAccess.Brightness(px, w, 300, 200) - bg, -5, 5);  // 가운데는 비어 있음
        Assert.InRange(RenderTestsAccess.Brightness(px, w, 350, 200) - bg, -5, 5);
    }

    [Fact]
    public void StaggeredRowsAreOffsetByHalfSpacing()
    {
        int w = 600, h = 400;
        var px = RenderTestsAccess.Render(Dots(SteadyWindow.Settings.DotPattern.Staggered, 0), w, h);
        int bg = RenderTestsAccess.Brightness(px, w, 5, 5);
        Assert.True(RenderTestsAccess.Brightness(px, w, 300, 200) > bg + 100);       // 가운데 줄: 중심에 점
        Assert.True(RenderTestsAccess.Brightness(px, w, 325, 250) > bg + 100);       // 다음 줄: 반 칸 어긋남
        Assert.InRange(RenderTestsAccess.Brightness(px, w, 300, 250) - bg, -5, 5);
    }
}
