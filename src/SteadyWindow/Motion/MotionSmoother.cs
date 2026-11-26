using System;

namespace SteadyWindow.Motion;

/// <summary>
/// 움직임 값을 부드럽게 만든다. 움직임이 커질 때는 빨리(attack), 작아질 때는 천천히(release) 따라간다.
/// 1차 필터를 두 번 이어 붙여서(2단) 값이 꺾이지 않고 S자로 부드럽게 시작·멈추게 한다.
/// 비네트가 깜빡이거나 뚝뚝 끊기지 않고 자연스럽게 커졌다 사라지게 하기 위한 것이다.
/// </summary>
public sealed class MotionSmoother
{
    public double AttackSeconds { get; set; } = 0.08;
    public double ReleaseSeconds { get; set; } = 0.35;
    public double Value { get; private set; }

    private double _stage1;

    public double Update(double target, double dtSeconds)
    {
        target = Math.Clamp(target, 0, 1);
        if (dtSeconds <= 0) return Value;
        dtSeconds = Math.Min(dtSeconds, 0.25); // 창이 잠깐 멈췄다 돌아와도 튀지 않게

        // 각 단의 시간 상수를 절반으로 해서 전체 반응 속도는 설정값과 비슷하게 맞춘다.
        double tau1 = (target > _stage1 ? AttackSeconds : ReleaseSeconds) * 0.5;
        _stage1 += (target - _stage1) * (1 - Math.Exp(-dtSeconds / Math.Max(tau1, 1e-4)));

        double tau2 = (_stage1 > Value ? AttackSeconds : ReleaseSeconds) * 0.5;
        Value += (_stage1 - Value) * (1 - Math.Exp(-dtSeconds / Math.Max(tau2, 1e-4)));

        if (Value < 1e-4 && _stage1 < 1e-4) Value = _stage1 = 0;
        return Value;
    }

    public void Reset() => Value = _stage1 = 0;
}
