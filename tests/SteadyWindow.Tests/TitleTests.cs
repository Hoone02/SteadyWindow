using System.IO;
using SteadyWindow.Motion;
using SteadyWindow.Profiles;
using SteadyWindow.Settings;

namespace SteadyWindow.Tests;

public class TitleTests
{
    [Theory]
    [InlineData("Minecraft* Forge 1.20.1 - 멀티플레이 (제3자 서버)", "Minecraft Forge 1.20.1")]
    [InlineData("ELDEN RING™", "ELDEN RING™")]
    [InlineData("Cyberpunk 2077 (C) 2020 by CD Projekt RED", "Cyberpunk 2077 (C) 2020 by CD Projekt RED")]
    [InlineData("Game | Level 3", "Game")]
    [InlineData("", "")]
    public void ExtractsGameName(string title, string expected) => Assert.Equal(expected, GameTitle.Extract(title));

    [Fact]
    public void ContainsIgnoresCaseAndAsterisk()
    {
        Assert.True(GameTitle.Contains("Minecraft* Forge 1.20.1 - 싱글플레이", "minecraft forge"));
        Assert.True(GameTitle.Contains("Minecraft* 1.21", "Minecraft"));
        Assert.False(GameTitle.Contains("나린인데? - Chrome", "Minecraft"));
        Assert.False(GameTitle.Contains("Minecraft", ""));
    }

    [Fact]
    public void DetectionDisplayNameUsesTitle()
    {
        var d = new GameDetection("javaw", null, "Windows 게임 목록", "Minecraft* Forge 1.20.1 - 멀티플레이");
        Assert.Equal("Minecraft Forge 1.20.1", d.DisplayName);
        Assert.Equal("javaw", (d with { WindowTitle = "" }).DisplayName);
    }

    [Fact]
    public void TitleProfileMatchesByWindowTitleNotProcess()
    {
        var p = new GameProfile { Title = "Minecraft" };
        Assert.True(p.Matches("javaw", "Minecraft* Forge 1.20.1 - 멀티플레이"));
        Assert.False(p.Matches("javaw", "Eclipse IDE"));   // 같은 javaw라도 다른 프로그램은 아님
        Assert.Equal("Minecraft", p.DisplayName);
    }

    [Fact]
    public void ProcessProfileStillWorksAndTitleCanBeProcessName()
    {
        Assert.True(new GameProfile { ProcessName = "javaw.exe" }.Matches("javaw", "아무 제목"));
        Assert.True(new GameProfile { Title = "TslGame" }.Matches("TslGame", "PUBG: BATTLEGROUNDS"));
    }

    [Fact]
    public void RegionDifferenceOnlyLooksInsideGameWindow()
    {
        int w = 40, h = 40;
        var a = new byte[w * h];
        var b = new byte[w * h];
        // 영역(10,10,20,20) 바깥만 바뀜 → 영역 안에서는 움직임 0
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            if (x < 10 || x >= 30 || y < 10 || y >= 30) b[y * w + x] = 200;
        Assert.Equal(0, MotionAnalyzer.PeripheralDifference(a, b, w, 10, 10, 20, 20));
        Assert.True(MotionAnalyzer.PeripheralDifference(a, b, w, h) > 0);
    }
}

public class MigrationTests
{
    [Fact]
    public void OldFastDefaultsAreUpgradedButCustomValuesKept()
    {
        var path = Path.Combine(Path.GetTempPath(), $"steadywindow-mig-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """
            { "DefaultOverlay": { "AttackSeconds": 0.08, "ReleaseSeconds": 0.35 },
              "Profiles": [ { "ProcessName": "a", "Overlay": { "AttackSeconds": 0.3, "ReleaseSeconds": 1.2 } } ] }
            """);
            var s = AppSettings.Load(path);
            Assert.Equal(0.15, s.DefaultOverlay.AttackSeconds);
            Assert.Equal(0.6, s.DefaultOverlay.ReleaseSeconds);
            Assert.Equal(0.3, s.Profiles[0].Overlay.AttackSeconds);
            Assert.Equal(1.2, s.Profiles[0].Overlay.ReleaseSeconds);
        }
        finally { File.Delete(path); }
    }
}

public class PresetTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void ApplyThenDetectRoundTrips(int level)
    {
        var o = new OverlaySettings();
        ProtectionPresets.Apply(o, level);
        Assert.Equal(level, ProtectionPresets.Detect(o));
    }

    [Fact]
    public void DefaultsAreMedium() => Assert.Equal(ProtectionPresets.Medium, ProtectionPresets.Detect(new OverlaySettings()));

    [Fact]
    public void ManualTweakIsCustomAndKeepsLookSettings()
    {
        var o = new OverlaySettings { CrosshairColor = "#FF00FF66", CrosshairSize = 14 };
        ProtectionPresets.Apply(o, ProtectionPresets.High);
        Assert.Equal("#FF00FF66", o.CrosshairColor); // 취향 값은 그대로
        Assert.Equal(14, o.CrosshairSize);
        o.DynamicVignetteMax = 0.33;
        Assert.Null(ProtectionPresets.Detect(o));
    }
}

public class LineSettingsTests
{
    [Fact]
    public void LineDefaultsAreSubtleAndOff()
    {
        var o = new OverlaySettings();
        Assert.False(o.LinesEnabled);
        Assert.Equal(LineDirection.Both, o.LineDirection);
        Assert.InRange(o.LineOpacity, 0.2, 0.5);
    }

    [Fact]
    public void LineValuesAreClampedAndSurviveJson()
    {
        var path = Path.Combine(Path.GetTempPath(), $"steadywindow-lines-{Guid.NewGuid():N}.json");
        try
        {
            var s = new AppSettings();
            s.DefaultOverlay.LinesEnabled = true;
            s.DefaultOverlay.LineDirection = LineDirection.Horizontal;
            s.DefaultOverlay.LineLength = 5;   // → 1
            s.DefaultOverlay.LineGapRatio = 5; // → 0.95
            s.Save(path);
            var r = AppSettings.Load(path).DefaultOverlay;
            Assert.True(r.LinesEnabled);
            Assert.Equal(LineDirection.Horizontal, r.LineDirection);
            Assert.Equal(1, r.LineLength);
            Assert.Equal(0.95, r.LineGapRatio);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ExtraReferenceLinesMakeItCustom()
    {
        var o = new OverlaySettings { LinesEnabled = true };
        Assert.Null(ProtectionPresets.Detect(o)); // 보통 + 기준선 = 사용자 지정
    }

    [Fact]
    public void LevelsEscalateProtection()
    {
        var low = new OverlaySettings(); ProtectionPresets.Apply(low, ProtectionPresets.Low);
        var high = new OverlaySettings(); ProtectionPresets.Apply(high, ProtectionPresets.High);
        var max = new OverlaySettings(); ProtectionPresets.Apply(max, ProtectionPresets.Max);
        Assert.True(low.DynamicVignetteMax < high.DynamicVignetteMax && high.DynamicVignetteMax < max.DynamicVignetteMax);
        Assert.True(high.EdgeMarksEnabled && !low.EdgeMarksEnabled);
        Assert.True(max.LinesEnabled && max.DotGridEnabled && max.FrameEnabled);
    }
}

public class EdgeMarkTests
{
    [Fact]
    public void EdgeMarkDefaultsAreOffAndThick()
    {
        var o = new OverlaySettings();
        Assert.False(o.EdgeMarksEnabled);
        Assert.Equal(LineDirection.Both, o.EdgeMarkDirection);
        Assert.True(o.EdgeMarkThickness >= 6);
    }

    [Fact]
    public void EdgeMarkValuesClampAndRoundTrip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"steadywindow-edge-{Guid.NewGuid():N}.json");
        try
        {
            var s = new AppSettings();
            var o = s.DefaultOverlay;
            o.EdgeMarksEnabled = true;
            o.EdgeMarkDirection = LineDirection.Vertical;
            o.EdgeMarkThickness = 999; // → 60
            o.EdgeMarkLength = 1;      // → 8
            o.EdgeMarkColor = "#FF00FF66";
            s.Save(path);
            var r = AppSettings.Load(path).DefaultOverlay;
            Assert.True(r.EdgeMarksEnabled);
            Assert.Equal(LineDirection.Vertical, r.EdgeMarkDirection);
            Assert.Equal(60, r.EdgeMarkThickness);
            Assert.Equal(8, r.EdgeMarkLength);
            Assert.Equal("#FF00FF66", r.EdgeMarkColor);
        }
        finally { File.Delete(path); }
    }
}
