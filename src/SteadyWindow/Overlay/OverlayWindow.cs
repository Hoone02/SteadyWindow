using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using SteadyWindow.Native;
using SteadyWindow.Settings;

namespace SteadyWindow.Overlay;

/// <summary>
/// 모니터 전체를 덮는 투명 창. 클릭이 아래로 통과하고, 포커스를 뺏지 않으며, 캡처에서 빠진다.
/// </summary>
public sealed class OverlayWindow : Window
{
    private readonly OverlayRenderer _renderer = new();
    private readonly DispatcherTimer _topmostTimer;
    private System.Drawing.Rectangle _bounds;
    private bool _excludeFromCapture;

    public IntPtr Handle { get; private set; }

    /// <summary>캡처 제외가 실제로 적용됐는지. 미지원 OS나 실패하면 false.</summary>
    public bool CaptureExcluded { get; private set; }

    public OverlayRenderer Renderer => _renderer;

    public OverlayWindow(System.Drawing.Rectangle monitorBounds, bool excludeFromCapture)
    {
        _bounds = monitorBounds;
        _excludeFromCapture = excludeFromCapture;

        Title = "SteadyWindow Overlay";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        // 비네트는 VignetteWindow가 따로 그린다. 이 창은 설정이 바뀔 때만 다시 그려진다.
        Content = _renderer;

        // 첫 배치는 대략의 위치로 하고, SourceInitialized에서 물리 픽셀 기준으로 다시 맞춘다.
        Left = monitorBounds.Left;
        Top = monitorBounds.Top;
        Width = monitorBounds.Width;
        Height = monitorBounds.Height;

        SourceInitialized += OnSourceInitialized;

        // 일부 게임·창이 맨 위 자리를 가져가므로 주기적으로 다시 맨 위로 올린다.
        _topmostTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };
        _topmostTimer.Tick += (_, _) => EnsureTopmost();
        _topmostTimer.Start();
        Closed += (_, _) => _topmostTimer.Stop();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        Handle = new WindowInteropHelper(this).Handle;
        Win32.MakeClickThrough(Handle);
        ApplyCaptureExclusion(_excludeFromCapture);
        ApplyBounds();
    }

    public void ApplyCaptureExclusion(bool exclude)
    {
        _excludeFromCapture = exclude;
        if (Handle == IntPtr.Zero) return;
        if (exclude)
        {
            CaptureExcluded = Win32.ExcludeFromCapture(Handle);
        }
        else
        {
            Win32.SetWindowDisplayAffinity(Handle, Win32.WDA_NONE);
            CaptureExcluded = false;
        }
    }

    public System.Drawing.Rectangle Bounds => _bounds;

    /// <summary>오버레이를 화면의 한 영역(모니터 전체 또는 게임 창)에 맞춘다. 물리 픽셀.</summary>
    public void MoveTo(System.Drawing.Rectangle bounds)
    {
        if (bounds == _bounds) return;
        _bounds = bounds;
        ApplyBounds();
        _renderer.InvalidateVisual();
    }

    private void ApplyBounds()
    {
        if (Handle == IntPtr.Zero) return;
        Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height,
            Win32.SWP_NOACTIVATE);
    }

    private void EnsureTopmost()
    {
        if (Handle == IntPtr.Zero || !IsVisible) return;
        Win32.SetWindowPos(Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0,
            Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    public void SetOverlaySettings(OverlaySettings settings)
    {
        _renderer.Settings = settings;
    }
}
