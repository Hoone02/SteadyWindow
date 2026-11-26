using System;

namespace SteadyWindow.Settings;

/// <summary>
/// 홈 화면의 '멀미 보호 강도' 다섯 단계.
/// 단계가 올라갈수록 "가만히 있다"는 증거(기준 표시)와 "움직인다"는 신호 줄이기(비네트)를 함께 키운다.
/// 켜고 끄는 기능과 강도 값만 바꾸고, 색·크기·두께 같은 취향 값은 건드리지 않는다.
/// </summary>
public static class ProtectionPresets
{
    public const int Off = 0, Low = 1, Medium = 2, High = 3, Max = 4;

    private sealed record Preset(
        bool Crosshair, bool EdgeMarks, bool Lines, bool DotGrid, bool Frame,
        bool Dynamic, double DynamicMax, double Size, double Sensitivity,
        bool Static, double StaticStrength,
        string Description);

    private static readonly Preset[] All =
    {
        new(false, false, false, false, false, false, 0.7, 0.65, 0.5, false, 0.25,
            "오버레이를 그리지 않아요. 휴식 알림은 계속 동작해요."),
        new(true, false, false, false, false, true, 0.45, 0.5, 0.4, false, 0.25,
            "중앙 점 + 크게 돌 때만 가장자리를 살짝 어둡게. 멀미가 가벼운 분께 맞아요."),
        new(true, false, false, false, false, true, 0.7, 0.65, 0.5, false, 0.25,
            "중앙 점 + 움직일 때 가장자리 어둡게. 시야를 거의 가리지 않으면서 효과가 좋아서 처음엔 이 단계를 추천해요."),
        new(true, true, false, false, false, true, 0.85, 0.8, 0.6, true, 0.15,
            "중앙 점 + 가장자리 표시 + 움직일 때 진하게 + 항상 살짝 어둡게. 보통으로 부족할 때 써 보세요."),
        new(true, false, true, true, true, true, 0.95, 0.9, 0.7, true, 0.25,
            "중앙 점 + 십자 기준선 + 점 타일 + 고정 프레임 + 움직일 때 아주 진하게. 멀미가 심한 분이나 큰 화면에서 써 보세요."),
    };

    public const string CustomDescription = "직접 바꾼 설정을 쓰는 중이에요. 단계를 누르면 그 단계로 바뀌어요.";

    public static string Describe(int? level) =>
        level is >= Off and <= Max ? All[level.Value].Description : CustomDescription;

    public static void Apply(OverlaySettings o, int level)
    {
        var p = All[Math.Clamp(level, Off, Max)];
        o.CrosshairEnabled = p.Crosshair;
        o.EdgeMarksEnabled = p.EdgeMarks;
        o.LinesEnabled = p.Lines;
        o.DotGridEnabled = p.DotGrid;
        o.FrameEnabled = p.Frame;
        o.DynamicVignetteEnabled = p.Dynamic;
        o.DynamicVignetteMax = p.DynamicMax;
        o.VignetteSize = p.Size;
        o.MotionSensitivity = p.Sensitivity;
        o.StaticVignetteEnabled = p.Static;
        o.StaticVignetteStrength = p.StaticStrength;
    }

    /// <summary>지금 설정이 어느 단계와 같은지. 어느 것과도 다르면 null(사용자 지정).</summary>
    public static int? Detect(OverlaySettings o)
    {
        for (int i = Off; i <= Max; i++)
        {
            var p = All[i];
            if (o.CrosshairEnabled != p.Crosshair || o.EdgeMarksEnabled != p.EdgeMarks || o.LinesEnabled != p.Lines ||
                o.DotGridEnabled != p.DotGrid || o.FrameEnabled != p.Frame ||
                o.DynamicVignetteEnabled != p.Dynamic || o.StaticVignetteEnabled != p.Static)
                continue;
            if (i == Off) return Off; // 모두 꺼져 있으면 강도 값은 상관없다
            if (p.Dynamic && (!Near(o.DynamicVignetteMax, p.DynamicMax) || !Near(o.MotionSensitivity, p.Sensitivity) ||
                              !Near(o.VignetteSize, p.Size)))
                continue;
            if (p.Static && !Near(o.StaticVignetteStrength, p.StaticStrength))
                continue;
            return i;
        }
        return null;
    }

    private static bool Near(double a, double b) => Math.Abs(a - b) <= 0.01;
}
