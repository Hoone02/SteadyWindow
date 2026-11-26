using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace SteadyWindow.Native;

/// <summary>다른 프로세스·창 정보를 읽는 Win32 함수들. 권한이 부족해도 예외 대신 null/빈 값을 돌려준다.</summary>
internal static class ProcessInfo
{
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint TH32CS_SNAPMODULE = 0x08;
    private const uint TH32CS_SNAPMODULE32 = 0x10;
    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint GW_OWNER = 4;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MODULEENTRY32W
    {
        public uint dwSize;
        public uint th32ModuleID;
        public uint th32ProcessID;
        public uint GlblcntUsage;
        public uint ProccntUsage;
        public IntPtr modBaseAddr;
        public uint modBaseSize;
        public IntPtr hModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExePath;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr h);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder buffer, ref uint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Module32FirstW(IntPtr snap, ref MODULEENTRY32W entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Module32NextW(IntPtr snap, ref MODULEENTRY32W entry);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfoW(IntPtr monitor, ref MONITORINFO info);

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassNameW(IntPtr hwnd, StringBuilder name, int max);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

    [DllImport("user32.dll")]
    private static extern int GetWindowTextLengthW(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int max);

    public static string GetWindowTitle(IntPtr hwnd)
    {
        int len = GetWindowTextLengthW(hwnd);
        if (len <= 0) return "";
        var sb = new StringBuilder(len + 1);
        GetWindowTextW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public static bool IsWindowShown(IntPtr hwnd) => IsWindowVisible(hwnd);

    /// <summary>
    /// 클릭이 통과하거나 포커스를 받지 않는 투명 오버레이 창인지(다른 오버레이·커서 도구 등).
    /// 이런 창은 화면 전체를 덮어도 게임이 아니다.
    /// </summary>
    public static bool IsOverlayLikeWindow(IntPtr hwnd)
    {
        long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        return (ex & (Win32.WS_EX_TRANSPARENT | Win32.WS_EX_NOACTIVATE)) != 0 ||
               (ex & Win32.WS_EX_TOOLWINDOW) != 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    [DllImport("user32.dll")]
    private static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(IntPtr hwnd, ref POINT point);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hwnd);

    /// <summary>창이 아직 있는지(닫히지 않았는지).</summary>
    public static bool WindowExists(IntPtr hwnd) => hwnd != IntPtr.Zero && IsWindow(hwnd);

    /// <summary>창의 내용 영역(제목 표시줄·테두리 제외)을 화면 좌표(물리 픽셀)로. 최소화됐거나 없으면 null.</summary>
    public static System.Drawing.Rectangle? GetClientScreenRect(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || IsIconic(hwnd) || !IsWindowVisible(hwnd)) return null;
        if (!GetClientRect(hwnd, out var c)) return null;
        var pt = new POINT();
        if (!ClientToScreen(hwnd, ref pt)) return null;
        int w = c.Right - c.Left, h = c.Bottom - c.Top;
        if (w < 64 || h < 64) return null;
        return new System.Drawing.Rectangle(pt.X, pt.Y, w, h);
    }

    public static string? GetExePath(uint pid)
    {
        IntPtr h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            return QueryFullProcessImageNameW(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    /// <summary>프로세스가 불러온 DLL 이름(소문자). 32비트 프로세스도 포함한다. 접근이 막히면 빈 목록.</summary>
    public static List<string> GetModuleNames(uint pid)
    {
        var result = new List<string>();
        IntPtr snap = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, pid);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return result;
        try
        {
            var e = new MODULEENTRY32W { dwSize = (uint)Marshal.SizeOf<MODULEENTRY32W>() };
            if (!Module32FirstW(snap, ref e)) return result;
            do { result.Add(e.szModule.ToLowerInvariant()); } while (Module32NextW(snap, ref e));
        }
        finally
        {
            CloseHandle(snap);
        }
        return result;
    }

    /// <summary>창이 자기 모니터 전체를 덮는지(전체화면 또는 테두리 없는 창 모드).</summary>
    public static bool CoversMonitor(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || hwnd == GetShellWindow() || hwnd == GetDesktopWindow() || IsIconic(hwnd)) return false;
        var cls = new StringBuilder(64);
        GetClassNameW(hwnd, cls, cls.Capacity);
        if (cls.ToString() is "WorkerW" or "Progman") return false; // 바탕화면

        if (!GetWindowRect(hwnd, out var w)) return false;
        var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfoW(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), ref mi)) return false;
        var m = mi.rcMonitor;
        return w.Left <= m.Left && w.Top <= m.Top && w.Right >= m.Right && w.Bottom >= m.Bottom;
    }

    /// <summary>작업 표시줄에 나올 만한 최상위 창(보이고, 소유자가 없고, 제목이 있는 창)과 그 프로세스 ID.</summary>
    public static List<(IntPtr Hwnd, uint Pid)> GetTopLevelWindows()
    {
        var list = new List<(IntPtr, uint)>();
        EnumWindows((hwnd, _) =>
        {
            if (IsWindowVisible(hwnd) && GetWindow(hwnd, GW_OWNER) == IntPtr.Zero && GetWindowTextLengthW(hwnd) > 0)
            {
                Win32.GetWindowThreadProcessId(hwnd, out uint pid);
                list.Add((hwnd, pid));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
