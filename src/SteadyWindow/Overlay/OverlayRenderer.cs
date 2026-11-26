using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using SteadyWindow.Settings;

namespace SteadyWindow.Overlay;

/// <summary>
/// 고정 프레임과 중앙 기준점을 그린다. 비네트는 매 프레임 바뀌므로 VignetteWindow가 따로 그린다.
/// </summary>
public sealed class OverlayRenderer : FrameworkElement
{
    private OverlaySettings? _settings;

    public OverlaySettings? Settings
    {
        get => _settings;
        set
        {
            if (ReferenceEquals(_settings, value)) return;
            if (_settings != null) _settings.PropertyChanged -= OnSettingsChanged;
            _settings = value;
            if (_settings != null) _settings.PropertyChanged += OnSettingsChanged;
            InvalidateVisual();
        }
    }

    /// <summary>고정 프레임도 그릴지. 설정 창의 기준점 미리보기에서는 끈다.</summary>
    public bool ShowFrame { get; set; } = true;

    public OverlayRenderer()
    {
        IsHitTestVisible = false;
        SnapsToDevicePixels = true;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    /// <summary>정적 비네트와 동적 비네트 중 더 강한 쪽을 쓴다.</summary>
    public static double CombinedVignette(OverlaySettings s, double dynamicIntensity)
    {
        double st = s.StaticVignetteEnabled ? s.StaticVignetteStrength : 0;
        double dy = s.DynamicVignetteEnabled ? dynamicIntensity * s.DynamicVignetteMax : 0;
        return Math.Max(st, dy);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var s = _settings;
        if (s == null) return;
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        if (ShowFrame && s.FrameEnabled) DrawFrame(dc, s, w, h);
        double cx = w / 2 + s.CrosshairOffsetX, cy = h / 2 + s.CrosshairOffsetY;
        if (s.DotGridEnabled) DrawDotGrid(dc, s, w, h, cx, cy);
        if (s.LinesEnabled) DrawLines(dc, s, w, h, cx, cy);
        if (s.EdgeMarksEnabled) DrawEdgeMarks(dc, s, w, h, cx, cy);
        if (s.CrosshairEnabled) DrawCrosshair(dc, s, cx, cy);
    }

    /// <summary>
    /// 화면을 가로지르는 가로·세로 기준선. 수평선·창틀처럼 움직이지 않는 기준이 넓은 시야에 걸쳐 생긴다.
    /// 가운데는 비워서 조준점과 캐릭터를 가리지 않는다.
    /// </summary>
    private static void DrawLines(DrawingContext dc, OverlaySettings s, double w, double h, double cx, double cy)
    {
        var color = ParseColor(s.LineColor, Colors.White);
        double th = s.LineThickness;
        bool full = s.LineLength >= 0.999;
        double left = full ? 0 : cx - w / 2 * s.LineLength, right = full ? w : cx + w / 2 * s.LineLength;
        double top = full ? 0 : cy - h / 2 * s.LineLength, bottom = full ? h : cy + h / 2 * s.LineLength;
        // 비우는 거리는 각 방향 선 길이에 비례한다 (가로선은 가로 길이, 세로선은 세로 길이 기준).
        double gapX = Math.Max(cx - left, right - cx) * s.LineGapRatio;
        double gapY = Math.Max(cy - top, bottom - cy) * s.LineGapRatio;
        bool horizontal = s.LineDirection != LineDirection.Vertical;
        bool vertical = s.LineDirection != LineDirection.Horizontal;

        // 선이 흐릿하게 번지지 않도록 픽셀 경계에 맞춘다.
        double half = th / 2;
        var guidelines = new GuidelineSet(new[] { cx - half, cx + half }, new[] { cy - half, cy + half });
        dc.PushGuidelineSet(guidelines);
        dc.PushOpacity(s.LineOpacity);

        void Segments(Pen pen)
        {
            if (horizontal)
            {
                if (cx - gapX > left) dc.DrawLine(pen, new Point(left, cy), new Point(cx - gapX, cy));
                if (cx + gapX < right) dc.DrawLine(pen, new Point(cx + gapX, cy), new Point(right, cy));
            }
            if (vertical)
            {
                if (cy - gapY > top) dc.DrawLine(pen, new Point(cx, top), new Point(cx, cy - gapY));
                if (cy + gapY < bottom) dc.DrawLine(pen, new Point(cx, cy + gapY), new Point(cx, bottom));
            }
        }

        if (s.LineOutline)
        {
            var outline = new Pen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), th + 2);
            outline.Freeze();
            Segments(outline);
        }
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(brush, th);
        pen.Freeze();
        Segments(pen);

        dc.Pop();
        dc.Pop();
    }

    /// <summary>
    /// 가장자리 표시: 화면(또는 게임 창) 네 변의 가운데에서 안쪽으로 들어오는 굵은 막대.
    /// 화면 가운데는 비워 두면서, 시야 가장자리에 움직이지 않는 십자 기준을 만든다.
    /// </summary>
    private static void DrawEdgeMarks(DrawingContext dc, OverlaySettings s, double w, double h, double cx, double cy)
    {
        double t = s.EdgeMarkThickness;
        double lenX = Math.Min(s.EdgeMarkLength, w / 2), lenY = Math.Min(s.EdgeMarkLength, h / 2);
        bool horizontal = s.EdgeMarkDirection != LineDirection.Vertical; // 좌우 막대
        bool vertical = s.EdgeMarkDirection != LineDirection.Horizontal;  // 상하 막대

        var rects = new System.Collections.Generic.List<Rect>(4);
        if (vertical)
        {
            rects.Add(new Rect(cx - t / 2, 0, t, lenY));
            rects.Add(new Rect(cx - t / 2, h - lenY, t, lenY));
        }
        if (horizontal)
        {
            rects.Add(new Rect(0, cy - t / 2, lenX, t));
            rects.Add(new Rect(w - lenX, cy - t / 2, lenX, t));
        }

        var brush = new SolidColorBrush(ParseColor(s.EdgeMarkColor, Colors.White));
        brush.Freeze();
        Pen? outline = null;
        if (s.EdgeMarkOutline)
        {
            outline = new Pen(new SolidColorBrush(Color.FromArgb(160, 0, 0, 0)), 2);
            outline.Freeze();
        }
        double radius = Math.Min(t / 2, 4);

        dc.PushOpacity(s.EdgeMarkOpacity);
        foreach (var r in rects)
            dc.DrawRoundedRectangle(brush, outline, r, radius, radius);
        dc.Pop();
    }

    /// <summary>
    /// 점 타일: 기준점을 중심으로 일정 간격의 점을 화면 전체에 깐다. 화면이 움직여도 무늬는 그대로라
    /// 시야 전체에 고정된 기준이 생긴다. 가운데 타원 영역은 비울 수 있다.
    /// 설정이 바뀔 때만 다시 그리므로 점이 수백 개여도 부담이 없다.
    /// </summary>
    private static void DrawDotGrid(DrawingContext dc, OverlaySettings s, double w, double h, double cx, double cy)
    {
        double sp = s.DotGridSpacing, r = s.DotGridSize / 2;
        double gx = w / 2 * s.DotGridCenterGap, gy = h / 2 * s.DotGridCenterGap;
        bool gap = gx > 0.5 && gy > 0.5;
        int nx = (int)Math.Ceiling(Math.Max(cx, w - cx) / sp) + 1;
        int ny = (int)Math.Ceiling(Math.Max(cy, h - cy) / sp) + 1;

        var brush = new SolidColorBrush(ParseColor(s.DotGridColor, Colors.White));
        brush.Freeze();
        Pen? outline = null;
        if (s.DotGridOutline)
        {
            outline = new Pen(new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), Math.Max(1, r * 0.5));
            outline.Freeze();
        }

        // 점을 하나의 도형으로 모아서 그린다 (그리기 호출 수를 줄인다).
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            for (int j = -ny; j <= ny; j++)
            {
                double y = cy + j * sp;
                if (y < -r || y > h + r) continue;
                double offset = s.DotGridPattern == DotPattern.Staggered && (j & 1) != 0 ? sp / 2 : 0;
                for (int i = -nx - 1; i <= nx; i++)
                {
                    double x = cx + i * sp + offset;
                    if (x < -r || x > w + r) continue;
                    if (gap)
                    {
                        double dx = (x - cx) / gx, dy = (y - cy) / gy;
                        if (dx * dx + dy * dy < 1) continue;
                    }
                    // 원 = 반원 두 개
                    g.BeginFigure(new Point(x - r, y), true, true);
                    g.ArcTo(new Point(x + r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                    g.ArcTo(new Point(x - r, y), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                }
            }
        }
        geometry.Freeze();

        dc.PushOpacity(s.DotGridOpacity);
        dc.DrawGeometry(brush, outline, geometry);
        dc.Pop();
    }

    private static void DrawFrame(DrawingContext dc, OverlaySettings s, double w, double h)
    {
        var brush = new SolidColorBrush(ParseColor(s.FrameColor, Colors.Black)) { Opacity = s.FrameOpacity };
        brush.Freeze();
        double t = Math.Min(s.FrameThickness, Math.Min(w, h) / 3);
        dc.DrawRectangle(brush, null, new Rect(0, 0, w, t));
        dc.DrawRectangle(brush, null, new Rect(0, h - t, w, t));
        dc.DrawRectangle(brush, null, new Rect(0, t, t, h - 2 * t));
        dc.DrawRectangle(brush, null, new Rect(w - t, t, t, h - 2 * t));
    }

    private static void DrawCrosshair(DrawingContext dc, OverlaySettings s, double cx, double cy)
    {
        var color = ParseColor(s.CrosshairColor, Colors.White);
        double size = s.CrosshairSize, th = s.CrosshairThickness;
        dc.PushOpacity(s.CrosshairOpacity);

        if (s.CrosshairOutline)
            DrawShape(dc, s.CrosshairShape, cx, cy, size, th + 2, Color.FromArgb(200, 0, 0, 0), outline: true);
        DrawShape(dc, s.CrosshairShape, cx, cy, size, th, color, outline: false);

        dc.Pop();
    }

    internal static void DrawShape(DrawingContext dc, CrosshairShape shape, double cx, double cy, double size, double th, Color color, bool outline)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        var pen = new Pen(brush, th) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
        pen.Freeze();
        double r = size / 2;
        double dotR = Math.Max(th, size / 4) + (outline ? 1 : 0);

        switch (shape)
        {
            case CrosshairShape.Dot:
                dc.DrawEllipse(brush, null, new Point(cx, cy), r + (outline ? 1 : 0), r + (outline ? 1 : 0));
                break;
            case CrosshairShape.Cross:
                DrawCross(dc, pen, cx, cy, size, 0);
                break;
            case CrosshairShape.CrossDot:
                DrawCross(dc, pen, cx, cy, size, size * 0.35);
                dc.DrawEllipse(brush, null, new Point(cx, cy), th * 0.9 + (outline ? 1 : 0), th * 0.9 + (outline ? 1 : 0));
                break;
            case CrosshairShape.Circle:
                dc.DrawEllipse(null, pen, new Point(cx, cy), size, size);
                break;
            case CrosshairShape.CircleDot:
                dc.DrawEllipse(null, pen, new Point(cx, cy), size, size);
                dc.DrawEllipse(brush, null, new Point(cx, cy), dotR / 2, dotR / 2);
                break;
        }
    }

    private static void DrawCross(DrawingContext dc, Pen pen, double cx, double cy, double size, double gap)
    {
        dc.DrawLine(pen, new Point(cx - size, cy), new Point(cx - gap, cy));
        dc.DrawLine(pen, new Point(cx + gap, cy), new Point(cx + size, cy));
        dc.DrawLine(pen, new Point(cx, cy - size), new Point(cx, cy - gap));
        dc.DrawLine(pen, new Point(cx, cy + gap), new Point(cx, cy + size));
    }

    public static Color ParseColor(string? text, Color fallback)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(text) && ColorConverter.ConvertFromString(text) is Color c) return c;
        }
        catch (FormatException) { }
        return fallback;
    }
}
