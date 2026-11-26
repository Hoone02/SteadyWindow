using System;

namespace SteadyWindow.Wellness;

/// <summary>
/// 오버레이가 켜져 있는 동안의 플레이 시간을 세서 정해진 간격이 되면 휴식을 알린다.
/// 시간은 Tick(dt)으로 밖에서 넣어 준다(테스트하기 쉽게).
/// </summary>
public sealed class BreakTimer
{
    private TimeSpan _nextDue;

    public TimeSpan Interval { get; private set; }
    public TimeSpan Played { get; private set; }
    public bool Enabled { get; set; } = true;

    /// <summary>알림이 떴지만 아직 사용자가 답하지 않은 상태.</summary>
    public bool Pending { get; private set; }

    public event EventHandler? BreakDue;

    public BreakTimer(TimeSpan interval)
    {
        Interval = interval;
        _nextDue = interval;
    }

    public TimeSpan Remaining => Pending ? TimeSpan.Zero : (_nextDue - Played < TimeSpan.Zero ? TimeSpan.Zero : _nextDue - Played);

    /// <param name="elapsed">지난 시간</param>
    /// <param name="active">이 시간 동안 플레이 중이었는지(오버레이 켜짐)</param>
    public void Tick(TimeSpan elapsed, bool active)
    {
        if (!active || !Enabled || Pending) return;
        Played += elapsed;
        if (Played >= _nextDue)
        {
            Pending = true;
            BreakDue?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>휴식을 했다. 다음 알림까지 다시 한 간격을 센다.</summary>
    public void CompleteBreak()
    {
        Pending = false;
        Played = TimeSpan.Zero;
        _nextDue = Interval;
    }

    /// <summary>알림을 잠시 미룬다.</summary>
    public void Snooze(TimeSpan snooze)
    {
        Pending = false;
        _nextDue = Played + snooze;
    }

    /// <summary>간격을 바꾼다. 지금까지 플레이한 시간은 유지한다.</summary>
    public void SetInterval(TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(interval));
        Interval = interval;
        _nextDue = interval; // 이미 넘겼다면 다음 Tick에서 바로 알린다.
    }
}
