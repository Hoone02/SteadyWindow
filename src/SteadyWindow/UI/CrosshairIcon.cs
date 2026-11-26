using System.Windows;
using System.Windows.Media;
using SteadyWindow.Overlay;
using SteadyWindow.Settings;

namespace SteadyWindow.UI;

/// <summary>모양 선택 버튼 안에 들어가는 작은 기준점 그림. 실제 오버레이와 같은 그리기 코드를 쓴다.</summary>
public sealed class CrosshairIcon : FrameworkElement
{
    public static readonly DependencyProperty ShapeProperty = DependencyProperty.Register(
        nameof(Shape), typeof(CrosshairShape), typeof(CrosshairIcon),
        new FrameworkPropertyMetadata(CrosshairShape.Dot, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(
        nameof(Brush), typeof(Brush), typeof(CrosshairIcon),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public CrosshairShape Shape
    {
        get => (CrosshairShape)GetValue(ShapeProperty);
        set => SetValue(ShapeProperty, value);
    }

    public Brush Brush
    {
        get => (Brush)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    public CrosshairIcon()
    {
        Width = 22;
        Height = 22;
        SnapsToDevicePixels = true;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var color = Brush is SolidColorBrush b ? b.Color : Colors.White;
        double size = Shape is CrosshairShape.Circle or CrosshairShape.CircleDot ? 7 : Shape == CrosshairShape.Dot ? 7 : 9;
        OverlayRenderer.DrawShape(dc, Shape, ActualWidth / 2, ActualHeight / 2, size, 1.6, color, outline: false);
    }
}
