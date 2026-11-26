using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace SteadyWindow.UI;

/// <summary>
/// 색을 직접 고르는 버튼. 누르면 색상 막대와 채도·밝기 사각형이 있는 팔레트가 열린다.
/// ColorText("#AARRGGBB" 문자열)에 양방향으로 연결해서 쓴다. 투명도(알파)는 원래 값을 유지한다.
/// </summary>
public partial class ColorPickButton : UserControl
{
    public static readonly DependencyProperty ColorTextProperty = DependencyProperty.Register(
        nameof(ColorText), typeof(string), typeof(ColorPickButton),
        new FrameworkPropertyMetadata("#FFFFFFFF", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnColorTextChanged));

    public static readonly DependencyProperty CurrentBrushProperty = DependencyProperty.Register(
        nameof(CurrentBrush), typeof(Brush), typeof(ColorPickButton), new PropertyMetadata(Brushes.White));

    public static readonly DependencyProperty PlusBrushProperty = DependencyProperty.Register(
        nameof(PlusBrush), typeof(Brush), typeof(ColorPickButton), new PropertyMetadata(Brushes.Black));

    private double _h, _s, _v = 1;
    private byte _alpha = 255;
    private bool _internal;

    public ColorPickButton()
    {
        InitializeComponent();
        Loaded += (_, _) => SyncFromText(ColorText);
    }

    public string ColorText
    {
        get => (string)GetValue(ColorTextProperty);
        set => SetValue(ColorTextProperty, value);
    }

    public Brush CurrentBrush
    {
        get => (Brush)GetValue(CurrentBrushProperty);
        private set => SetValue(CurrentBrushProperty, value);
    }

    public Brush PlusBrush
    {
        get => (Brush)GetValue(PlusBrushProperty);
        private set => SetValue(PlusBrushProperty, value);
    }

    private static void OnColorTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var self = (ColorPickButton)d;
        if (!self._internal) self.SyncFromText(e.NewValue as string);
    }

    private void SyncFromText(string? text)
    {
        if (!ColorUtil.TryParse(text, out var c)) return;
        _alpha = c.A;
        // 무채색(회색·흰색·검정)일 때는 색상 값을 유지해서 막대가 튀지 않게 한다.
        var (h, s, v) = ColorUtil.ToHsv(c);
        if (s > 0.001) _h = h;
        _s = s;
        _v = v;
        UpdateVisuals(updateHexBox: true);
    }

    private void OpenButton_Click(object sender, RoutedEventArgs e)
    {
        SyncFromText(ColorText);
        PickerPopup.IsOpen = true;
        // 팝업 레이아웃이 끝난 뒤 손잡이 위치를 맞춘다.
        Dispatcher.BeginInvoke(new Action(() => UpdateVisuals(updateHexBox: true)), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // ---------- 드래그 ----------

    private void SvArea_MouseDown(object sender, MouseButtonEventArgs e)
    {
        SvArea.CaptureMouse();
        PickSv(e.GetPosition(SvArea));
    }

    private void SvArea_MouseMove(object sender, MouseEventArgs e)
    {
        if (SvArea.IsMouseCaptured) PickSv(e.GetPosition(SvArea));
    }

    private void HueArea_MouseDown(object sender, MouseButtonEventArgs e)
    {
        HueArea.CaptureMouse();
        PickHue(e.GetPosition(HueArea));
    }

    private void HueArea_MouseMove(object sender, MouseEventArgs e)
    {
        if (HueArea.IsMouseCaptured) PickHue(e.GetPosition(HueArea));
    }

    private void Area_MouseUp(object sender, MouseButtonEventArgs e) => ((UIElement)sender).ReleaseMouseCapture();

    private void PickSv(Point p)
    {
        _s = Math.Clamp(p.X / Math.Max(1, SvArea.ActualWidth), 0, 1);
        _v = 1 - Math.Clamp(p.Y / Math.Max(1, SvArea.ActualHeight), 0, 1);
        Commit();
    }

    private void PickHue(Point p)
    {
        _h = Math.Clamp(p.X / Math.Max(1, HueArea.ActualWidth), 0, 1) * 359.9;
        Commit();
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_internal) return;
        string t = HexBox.Text.Trim();
        if (t.Length is not (7 or 9) || !ColorUtil.TryParse(t, out var c)) return;
        _alpha = c.A;
        var (h, s, v) = ColorUtil.ToHsv(c);
        if (s > 0.001) _h = h;
        _s = s;
        _v = v;
        Commit(updateHexBox: false);
    }

    // ---------- 반영 ----------

    private void Commit(bool updateHexBox = true)
    {
        var c = ColorUtil.FromHsv(_h, _s, _v, _alpha);
        _internal = true;
        try
        {
            ColorText = ColorUtil.ToHex(c);
            // 바인딩이 PropertyChanged 즉시 반영되도록 한다.
            GetBindingExpression(ColorTextProperty)?.UpdateSource();
        }
        finally
        {
            _internal = false;
        }
        UpdateVisuals(updateHexBox);
    }

    private void UpdateVisuals(bool updateHexBox)
    {
        var c = ColorUtil.FromHsv(_h, _s, _v, _alpha);
        var opaque = Color.FromRgb(c.R, c.G, c.B);
        var brush = new SolidColorBrush(opaque);
        brush.Freeze();
        CurrentBrush = brush;
        PreviewSwatch.Background = brush;
        // 밝은 색이면 + 표시를 검게, 어두운 색이면 희게
        double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255;
        PlusBrush = lum > 0.6 ? Brushes.Black : Brushes.White;

        HueFill.Background = new SolidColorBrush(ColorUtil.FromHsv(_h, 1, 1));
        HueThumb.Fill = new SolidColorBrush(ColorUtil.FromHsv(_h, 1, 1));
        SvThumb.Fill = brush;

        if (SvArea.ActualWidth > 0)
        {
            Canvas.SetLeft(SvThumb, _s * SvArea.ActualWidth - SvThumb.Width / 2);
            Canvas.SetTop(SvThumb, (1 - _v) * SvArea.ActualHeight - SvThumb.Height / 2);
        }
        if (HueArea.ActualWidth > 0)
            Canvas.SetLeft(HueThumb, _h / 360 * HueArea.ActualWidth - HueThumb.Width / 2);

        if (updateHexBox)
        {
            _internal = true;
            HexBox.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            _internal = false;
        }
    }
}
