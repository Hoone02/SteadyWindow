using System.Threading;
using SteadyWindow.Motion;

namespace SteadyWindow.Tests;

/// <summary>실제 Desktop Duplication을 쓰므로 로그인된 데스크톱 세션에서만 의미가 있다.</summary>
[Trait("Category", "Integration")]
public class MotionDetectorIntegrationTests
{
    [Fact]
    public void ConnectsToPrimaryMonitorWithoutErrors()
    {
        var bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
        using var d = new MotionDetector(bounds);
        d.Start();
        Thread.Sleep(1500);
        Assert.True(d.IsRunning);
        Assert.Null(d.LastError);
        Assert.InRange(d.LatestDifference, 0, 255);
    }
}
