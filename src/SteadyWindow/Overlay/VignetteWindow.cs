using System;
using System.Runtime.InteropServices;
using SteadyWindow.Native;

namespace SteadyWindow.Overlay;

/// <summary>
/// 비네트 전용 창. 비네트 그림은 크기나 범위가 바뀔 때만 한 번 그려서 넘겨 두고,
/// 움직임에 따라 바뀌는 건 창 전체의 투명도 숫자(UpdateLayeredWindow의 SourceConstantAlpha)뿐이다.
/// 이 경우 Windows 화면 합성(DWM)이 처리하므로 매 프레임 그림을 다시 만들지 않아도 되고,
/// 게임과 GPU를 두고 다투지 않는다. (WPF 투명 창은 다시 그릴 때마다 화면 전체를 GPU에서 읽어 온다.)
/// </summary>
public sealed class VignetteWindow : IDisposable
{
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WM_NCHITTEST = 0x0084;
    private const int HTTRANSPARENT = -1;
    private const int ULW_ALPHA = 0x02;
    private const byte AC_SRC_OVER = 0x00, AC_SRC_ALPHA = 0x01;
    private const int SW_HIDE = 0, SW_SHOWNOACTIVATE = 4;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct SIZE { public int Cx, Cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll", EntryPoint = "UpdateLayeredWindow", SetLastError = true)]
    private static extern bool UpdateLayeredWindowAlphaOnly(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, IntPtr psize,
        IntPtr hdcSrc, IntPtr pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);

    private sealed class Host : System.Windows.Forms.NativeWindow
    {
        protected override void WndProc(ref System.Windows.Forms.Message m)
        {
            if (m.Msg == WM_NCHITTEST) { m.Result = new IntPtr(HTTRANSPARENT); return; }
            base.WndProc(ref m);
        }
    }

    private readonly Host _host = new();
    private System.Drawing.Rectangle _bounds;
    private double _shape = -1;
    private byte _alpha;
    private bool _shown;
    private bool _hasContent;

    public IntPtr Handle => _host.Handle;

    public VignetteWindow(bool excludeFromCapture)
    {
        var cp = new System.Windows.Forms.CreateParams
        {
            Caption = "SteadyWindow Vignette",
            Style = WS_POPUP,
            ExStyle = (int)(Win32.WS_EX_LAYERED | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_TOOLWINDOW |
                            Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOPMOST),
            Width = 1,
            Height = 1,
        };
        _host.CreateHandle(cp);
        ApplyCaptureExclusion(excludeFromCapture);
    }

    public void ApplyCaptureExclusion(bool exclude)
    {
        if (exclude) Win32.ExcludeFromCapture(Handle);
        else Win32.SetWindowDisplayAffinity(Handle, Win32.WDA_NONE);
    }

    /// <summary>
    /// 위치·모양·진하기를 맞춘다. 위치나 모양이 바뀌면 그림을 다시 만들고,
    /// 진하기만 바뀌면 투명도 숫자만 바꾼다(거의 비용이 없다). 매 프레임 불러도 된다.
    /// </summary>
    /// <param name="shape">가려지는 범위(OverlaySettings.VignetteSize)</param>
    /// <param name="opacity">0~1. 0이면 창을 숨긴다.</param>
    public void Update(System.Drawing.Rectangle bounds, double shape, double opacity)
    {
        byte alpha = (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255);
        if (alpha == 0)
        {
            if (_shown) { ShowWindow(Handle, SW_HIDE); _shown = false; }
            _alpha = 0;
            return;
        }

        bool redraw = !_hasContent || bounds != _bounds || Math.Abs(shape - _shape) > 0.001;
        if (redraw && bounds.Width > 0 && bounds.Height > 0)
        {
            Render(bounds, shape, alpha);
            _bounds = bounds;
            _shape = shape;
            _alpha = alpha;
            _hasContent = true;
        }
        else if (alpha != _alpha)
        {
            var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, SourceConstantAlpha = alpha, AlphaFormat = AC_SRC_ALPHA };
            UpdateLayeredWindowAlphaOnly(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, ULW_ALPHA);
            _alpha = alpha;
        }

        if (!_shown) { ShowWindow(Handle, SW_SHOWNOACTIVATE); _shown = true; }
    }

    /// <summary>기준점 오버레이 창 바로 아래에 둔다 (둘 다 맨 위 창).</summary>
    public void PlaceBelow(IntPtr overlay)
    {
        if (overlay == IntPtr.Zero) return;
        Win32.SetWindowPos(Handle, overlay, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
    }

    /// <summary>
    /// 한 픽셀의 비네트 진하기(0~1). 가운데는 투명하고 가장자리로 갈수록 부드럽게 진해진다.
    /// shape가 클수록 투명한 가운데가 좁아진다.
    /// </summary>
    public static double AlphaAt(double x, double y, double w, double h, double shape)
    {
        double inner = Math.Max(0.05, 0.95 - Math.Clamp(shape, 0.2, 1));
        double dx = (x - w / 2) / (w / 2), dy = (y - h / 2) / (h / 2);
        double t = Math.Sqrt(dx * dx + dy * dy) / 1.5; // 예전 RadialGradient(반경 0.75)와 같은 크기
        if (t <= inner) return 0;
        double u = Math.Min(1, (t - inner) / (1 - inner));
        return u * u * (3 - 2 * u); // smoothstep
    }

    private void Render(System.Drawing.Rectangle b, double shape, byte alpha)
    {
        int w = b.Width, h = b.Height;
        IntPtr screen = GetDC(IntPtr.Zero);
        IntPtr mem = CreateCompatibleDC(screen);
        var bmi = new BITMAPINFOHEADER
        {
            biSize = Marshal.SizeOf<BITMAPINFOHEADER>(), biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32,
        };
        IntPtr dib = CreateDIBSection(screen, ref bmi, 0, out IntPtr bits, IntPtr.Zero, 0);
        IntPtr old = SelectObject(mem, dib);
        try
        {
            unsafe
            {
                // 검정 + 알파(미리 곱한 형식이라 색 값은 0). 네 사분면이 대칭이라 1/4만 계산해서 복사한다.
                uint* p = (uint*)bits;
                int hw = (w + 1) / 2, hh = (h + 1) / 2;
                for (int y = 0; y < hh; y++)
                {
                    for (int x = 0; x < hw; x++)
                    {
                        uint a = (uint)Math.Round(AlphaAt(x + 0.5, y + 0.5, w, h, shape) * 255);
                        uint px = a << 24;
                        p[y * w + x] = px;
                        p[y * w + (w - 1 - x)] = px;
                        p[(h - 1 - y) * w + x] = px;
                        p[(h - 1 - y) * w + (w - 1 - x)] = px;
                    }
                }
            }

            var pos = new POINT { X = b.X, Y = b.Y };
            var size = new SIZE { Cx = w, Cy = h };
            var src = new POINT();
            var blend = new BLENDFUNCTION { BlendOp = AC_SRC_OVER, SourceConstantAlpha = alpha, AlphaFormat = AC_SRC_ALPHA };
            UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref blend, ULW_ALPHA);
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(dib);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero) _host.DestroyHandle();
    }
}
