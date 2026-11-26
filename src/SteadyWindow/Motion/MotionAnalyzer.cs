using System;

namespace SteadyWindow.Motion;

/// <summary>
/// 축소된 회색조 프레임 두 장을 비교해 화면 가장자리(주변 시야)의 움직임 양을 구한다.
/// 중앙은 크로스헤어·HUD·캐릭터처럼 카메라와 함께 움직이지 않는 요소가 많아서 뺀다.
/// </summary>
public static class MotionAnalyzer
{
    /// <summary>중앙에서 제외할 타원의 반경(가로·세로 절반 대비 비율).</summary>
    public const double CenterExclusion = 0.45;

    /// <summary>두 프레임의 주변부 평균 절대 차이(0~255)를 구한다.</summary>
    public static double PeripheralDifference(ReadOnlySpan<byte> prev, ReadOnlySpan<byte> cur, int width, int height) =>
        PeripheralDifference(prev, cur, width, 0, 0, width, height);

    /// <summary>프레임 안의 한 영역(게임 창)만 보고 주변부 평균 절대 차이를 구한다.</summary>
    /// <param name="stride">한 줄의 픽셀 수(전체 프레임 너비)</param>
    public static double PeripheralDifference(ReadOnlySpan<byte> prev, ReadOnlySpan<byte> cur, int stride,
        int x0, int y0, int width, int height)
    {
        if (width <= 0 || height <= 0) return 0;
        int need = (y0 + height - 1) * stride + x0 + width;
        if (prev.Length < need || cur.Length < need)
            throw new ArgumentException("buffer too small");

        double cx = (width - 1) / 2.0, cy = (height - 1) / 2.0;
        double rx = Math.Max(1, cx * CenterExclusion), ry = Math.Max(1, cy * CenterExclusion);
        long sum = 0;
        long count = 0;
        for (int y = 0; y < height; y++)
        {
            double dy = (y - cy) / ry;
            double dy2 = dy * dy;
            int row = (y0 + y) * stride + x0;
            for (int x = 0; x < width; x++)
            {
                double dx = (x - cx) / rx;
                if (dx * dx + dy2 < 1) continue; // 중앙 제외
                sum += Math.Abs(cur[row + x] - prev[row + x]);
                count++;
            }
        }
        return count == 0 ? 0 : (double)sum / count;
    }

    /// <summary>
    /// 평균 차이를 0~1 움직임 강도로 바꾼다. 민감도가 높을수록 작은 차이에도 1에 가까워진다.
    /// 노이즈(영상 압축, 미세한 깜빡임)는 noiseFloor 아래로 잘라낸다.
    /// </summary>
    public static double ToIntensity(double meanDiff, double sensitivity)
    {
        const double noiseFloor = 1.5;
        sensitivity = Math.Clamp(sensitivity, 0, 1);
        double range = 50 - 42 * sensitivity; // 민감도 0 → 50, 1 → 8
        double x = Math.Clamp((meanDiff - noiseFloor) / range, 0, 1);
        return x * x * (3 - 2 * x); // smoothstep: 작은 움직임에서 살짝, 큰 움직임에서 꽉 차게 (끝이 뚝 끊기지 않음)
    }

    /// <summary>BGRA 픽셀을 회색조(근사 BT.601)로 바꾼다.</summary>
    public static void BgraToLuma(ReadOnlySpan<byte> bgra, int rowPitch, int width, int height, Span<byte> luma)
    {
        for (int y = 0; y < height; y++)
        {
            var row = bgra.Slice(y * rowPitch, width * 4);
            int o = y * width;
            for (int x = 0; x < width; x++)
            {
                int b = row[x * 4], g = row[x * 4 + 1], r = row[x * 4 + 2];
                luma[o + x] = (byte)((r * 77 + g * 150 + b * 29) >> 8);
            }
        }
    }
}
