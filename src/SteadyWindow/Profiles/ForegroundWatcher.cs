using System;
using System.Diagnostics;
using System.Windows.Threading;
using SteadyWindow.Native;

namespace SteadyWindow.Profiles;

public sealed record ForegroundInfo(IntPtr Hwnd, uint Pid, string ProcessName, string Title);

/// <summary>맨 앞에 있는 창과 그 프로세스를 1초마다 확인한다. SteadyWindow 자신의 창은 무시한다.</summary>
public sealed class ForegroundWatcher : IDisposable
{
    private readonly DispatcherTimer _timer;
    private readonly int _ownPid = Environment.ProcessId;

    public ForegroundInfo? Current { get; private set; }

    /// <summary>앞 창의 프로세스나 창 제목이 바뀌었을 때.</summary>
    public event EventHandler<ForegroundInfo?>? Changed;

    public ForegroundWatcher()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
    }

    private void Poll()
    {
        ForegroundInfo? info = null;
        try
        {
            var hwnd = Win32.GetForegroundWindow();
            if (hwnd != IntPtr.Zero)
            {
                Win32.GetWindowThreadProcessId(hwnd, out uint pid);
                // 설정 창이 앞에 와도 직전 게임 상태를 유지한다.
                if (pid == _ownPid) return;
                using var p = Process.GetProcessById((int)pid);
                info = new ForegroundInfo(hwnd, pid, p.ProcessName, ProcessInfo.GetWindowTitle(hwnd));
            }
        }
        catch (Exception)
        {
            // 프로세스가 막 종료됐거나 이름을 읽지 못하는 경우
        }

        bool changed = info?.Pid != Current?.Pid || info?.Title != Current?.Title;
        Current = info;
        if (changed) Changed?.Invoke(this, info);
    }

    public void Dispose() => _timer.Stop();
}
