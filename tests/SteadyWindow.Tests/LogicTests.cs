using System.IO;
using SteadyWindow.Motion;
using SteadyWindow.Overlay;
using SteadyWindow.Settings;
using SteadyWindow.Wellness;

namespace SteadyWindow.Tests;

public class MotionSmootherTests
{
    [Fact]
    public void RisesFastAndFallsSlowly()
    {
        var s = new MotionSmoother { AttackSeconds = 0.05, ReleaseSeconds = 0.5 };
        for (int i = 0; i < 6; i++) s.Update(1, 0.033); // 약 0.2초
        Assert.True(s.Value > 0.95, $"attack too slow: {s.Value}");

        double peak = s.Value;
        s.Update(0, 1.0 / 60);
        Assert.True(s.Value > peak * 0.98, $"release should start softly: {s.Value}"); // 2단 필터: 꺾이지 않고 천천히 시작
        for (int i = 0; i < 90; i++) s.Update(0, 1.0 / 60); // 1.5초
        Assert.True(s.Value < peak * 0.1, $"release too slow: {s.Value}");
    }

    [Fact]
    public void NoiseIsSmoothedAndNeverOvershoots()
    {
        var s = new MotionSmoother { AttackSeconds = 0.15, ReleaseSeconds = 0.6 };
        double prev = 0, maxStep = 0;
        // 0과 1을 프레임마다 오가는 거친 신호
        for (int i = 0; i < 120; i++)
        {
            double v = s.Update(i % 2, 1.0 / 60);
            Assert.InRange(v, 0, 1);
            maxStep = Math.Max(maxStep, Math.Abs(v - prev));
            prev = v;
        }
        Assert.True(maxStep < 0.06, $"output jumps too much per frame: {maxStep}");
    }

    [Fact]
    public void DecaysToExactZero()
    {
        var s = new MotionSmoother { AttackSeconds = 0.05, ReleaseSeconds = 0.1 };
        s.Update(1, 1);
        for (int i = 0; i < 100; i++) s.Update(0, 0.033);
        Assert.Equal(0, s.Value);
    }

    [Fact]
    public void ClampsTargetAndIgnoresNonPositiveDt()
    {
        var s = new MotionSmoother();
        s.Update(5, 10);
        Assert.InRange(s.Value, 0.99, 1.0);
        double v = s.Value;
        s.Update(0, 0);
        Assert.Equal(v, s.Value);
    }
}

public class MotionAnalyzerTests
{
    [Fact]
    public void IdenticalFramesHaveNoMotion()
    {
        var a = Enumerable.Range(0, 64 * 36).Select(i => (byte)(i % 251)).ToArray();
        Assert.Equal(0, MotionAnalyzer.PeripheralDifference(a, a, 64, 36));
    }

    [Fact]
    public void CenterChangesAreIgnored()
    {
        int w = 64, h = 36;
        var a = new byte[w * h];
        var b = new byte[w * h];
        b[(h / 2) * w + w / 2] = 255; // 정중앙 한 픽셀(HUD·크로스헤어 자리)
        Assert.Equal(0, MotionAnalyzer.PeripheralDifference(a, b, w, h));
    }

    [Fact]
    public void EdgeChangesAreMeasured()
    {
        int w = 64, h = 36;
        var a = new byte[w * h];
        var b = Enumerable.Repeat((byte)40, w * h).ToArray();
        Assert.Equal(40, MotionAnalyzer.PeripheralDifference(a, b, w, h), 3);
    }

    [Theory]
    [InlineData(0.0, 0.5, 0.0)]  // 노이즈 수준 이하
    [InlineData(1.0, 0.5, 0.0)]
    [InlineData(200.0, 0.0, 1.0)] // 큰 움직임은 항상 최대
    public void IntensityMapping(double diff, double sensitivity, double expected)
    {
        Assert.Equal(expected, MotionAnalyzer.ToIntensity(diff, sensitivity), 3);
    }

    [Fact]
    public void HigherSensitivityGivesStrongerResponse()
    {
        Assert.True(MotionAnalyzer.ToIntensity(10, 0.9) > MotionAnalyzer.ToIntensity(10, 0.1));
    }

    [Fact]
    public void BgraToLumaRespectsRowPitch()
    {
        // 2x2 영상, 줄 간격 12바이트(4바이트 여백)
        byte[] bgra =
        {
            0, 0, 255, 255,   255, 255, 255, 255,   9, 9, 9, 9,
            0, 0, 0, 255,     0, 255, 0, 255,       9, 9, 9, 9,
        };
        var luma = new byte[4];
        MotionAnalyzer.BgraToLuma(bgra, 12, 2, 2, luma);
        Assert.Equal(new byte[] { 76, 255, 0, 149 }, luma);
    }
}

public class BreakTimerTests
{
    [Fact]
    public void FiresOnceAfterIntervalOfActivePlay()
    {
        var t = new BreakTimer(TimeSpan.FromMinutes(30));
        int fired = 0;
        t.BreakDue += (_, _) => fired++;

        t.Tick(TimeSpan.FromMinutes(20), active: true);
        t.Tick(TimeSpan.FromMinutes(60), active: false); // 오버레이가 꺼진 시간은 세지 않는다
        Assert.Equal(0, fired);

        t.Tick(TimeSpan.FromMinutes(10), active: true);
        Assert.Equal(1, fired);
        Assert.True(t.Pending);

        t.Tick(TimeSpan.FromMinutes(10), active: true); // 답을 기다리는 동안 다시 울리지 않는다
        Assert.Equal(1, fired);
    }

    [Fact]
    public void CompleteBreakRestartsCount()
    {
        var t = new BreakTimer(TimeSpan.FromMinutes(30));
        t.Tick(TimeSpan.FromMinutes(30), true);
        t.CompleteBreak();
        Assert.False(t.Pending);
        Assert.Equal(TimeSpan.Zero, t.Played);
        Assert.Equal(TimeSpan.FromMinutes(30), t.Remaining);
    }

    [Fact]
    public void SnoozeDelaysNextReminder()
    {
        var t = new BreakTimer(TimeSpan.FromMinutes(30));
        int fired = 0;
        t.BreakDue += (_, _) => fired++;
        t.Tick(TimeSpan.FromMinutes(30), true);
        t.Snooze(TimeSpan.FromMinutes(10));
        t.Tick(TimeSpan.FromMinutes(9), true);
        Assert.Equal(1, fired);
        t.Tick(TimeSpan.FromMinutes(1), true);
        Assert.Equal(2, fired);
    }

    [Fact]
    public void DisabledTimerDoesNotFire()
    {
        var t = new BreakTimer(TimeSpan.FromMinutes(1)) { Enabled = false };
        int fired = 0;
        t.BreakDue += (_, _) => fired++;
        t.Tick(TimeSpan.FromMinutes(5), true);
        Assert.Equal(0, fired);
    }
}

public class IntervalAdvisorTests
{
    private static List<SymptomEntry> Scores(params int[] scores) =>
        scores.Select((s, i) => new SymptomEntry(new DateTime(2026, 1, 1).AddHours(i), s, 30, null)).ToList();

    [Fact]
    public void NoEntriesKeepsInterval() => Assert.Equal(30, IntervalAdvisor.Recommend(Scores(), 30));

    [Fact]
    public void SevereLastScoreShortensStrongly() => Assert.Equal(20, IntervalAdvisor.Recommend(Scores(0, 0, 8), 30));

    [Fact]
    public void ModerateScoresShorten() => Assert.Equal(25, IntervalAdvisor.Recommend(Scores(3, 4, 4), 30));

    [Fact]
    public void RepeatedComfortLengthens() => Assert.Equal(35, IntervalAdvisor.Recommend(Scores(0, 1, 0), 30));

    [Fact]
    public void ResultIsClamped()
    {
        Assert.Equal(IntervalAdvisor.MinMinutes, IntervalAdvisor.Recommend(Scores(9, 9, 9), 10));
        Assert.Equal(IntervalAdvisor.MaxMinutes, IntervalAdvisor.Recommend(Scores(0, 0, 0), 90));
    }
}

public class SettingsTests
{
    [Fact]
    public void RoundTripsThroughJson()
    {
        var path = Path.Combine(Path.GetTempPath(), $"steadywindow-test-{Guid.NewGuid():N}.json");
        try
        {
            var s = new AppSettings { MonitorDevice = "DISPLAY2-TEST", AutoProfileMode = true };
            s.DefaultOverlay.CrosshairShape = CrosshairShape.CircleDot;
            s.Profiles.Add(new GameProfile { ProcessName = "MyGame.exe" });
            s.Profiles[0].Overlay.DynamicVignetteMax = 0.4;
            s.Wellness.PlayMinutes = 45;
            s.Save(path);

            var r = AppSettings.Load(path);
            Assert.Equal("DISPLAY2-TEST", r.MonitorDevice);
            Assert.True(r.AutoProfileMode);
            Assert.Equal(CrosshairShape.CircleDot, r.DefaultOverlay.CrosshairShape);
            Assert.Equal("MyGame", r.Profiles.Single().ProcessName);
            Assert.Equal(0.4, r.Profiles[0].Overlay.DynamicVignetteMax);
            Assert.Equal(45, r.Wellness.PlayMinutes);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void CorruptFileFallsBackToDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), $"steadywindow-test-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, "{ not json");
            var r = AppSettings.Load(path);
            Assert.True(r.OverlayEnabled);
            Assert.True(File.Exists(path + ".bak"));
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void CombinedVignetteUsesStrongerSource()
    {
        var o = new OverlaySettings
        {
            StaticVignetteEnabled = true, StaticVignetteStrength = 0.2,
            DynamicVignetteEnabled = true, DynamicVignetteMax = 0.8,
        };
        Assert.Equal(0.2, OverlayRenderer.CombinedVignette(o, 0));
        Assert.Equal(0.8, OverlayRenderer.CombinedVignette(o, 1), 6);
        o.DynamicVignetteEnabled = false;
        Assert.Equal(0.2, OverlayRenderer.CombinedVignette(o, 1));
    }
}
