using System;
using System.Windows;
using System.Windows.Interop;
using SteadyWindow.Native;

namespace SteadyWindow.UI;

public enum BreakPromptResult { None, Rest, Snooze }

public partial class BreakPromptWindow : Window
{
    private static readonly string[] Tips =
    {
        "화면에서 눈을 떼고 6m 이상 먼 곳을 20초 이상 바라보세요.",
        "창문을 열어 시원한 공기를 쐬고 물을 한 잔 마시세요.",
        "고개를 천천히 돌리고 어깨를 펴는 스트레칭을 해 보세요.",
        "눈을 감고 4초 들이쉬고, 4초 멈추고, 6초 내쉬는 호흡을 몇 번 해 보세요.",
        "게임 설정에서 시야각(FOV)을 넓히고 화면 흔들림과 모션 블러를 끄면 멀미가 줄어요.",
    };

    public BreakPromptResult Result { get; private set; }
    public int Score => (int)ScoreSlider.Value;

    /// <param name="scheduled">타이머로 뜬 알림이면 true, 사용자가 직접 연 기록 창이면 false</param>
    public BreakPromptWindow(double playedMinutes, double breakMinutes, double snoozeMinutes, bool scheduled)
    {
        InitializeComponent();

        if (scheduled)
        {
            TitleText.Text = "휴식할 시간이에요";
            BodyText.Text = $"{playedMinutes:0}분 동안 플레이했어요. {breakMinutes:0}분 정도 쉬면 멀미가 쌓이지 않아요.";
            SnoozeButton.Content = $"{snoozeMinutes:0}분 뒤에";
        }
        else
        {
            TitleText.Text = "멀미 기록";
            BodyText.Text = $"마지막 휴식 뒤 {playedMinutes:0}분 플레이했어요.";
            SnoozeButton.Content = "닫기";
            RestButton.Content = "기록하기";
        }
        TipText.Text = Tips[Random.Shared.Next(Tips.Length)];
        UpdateScoreText();

        SourceInitialized += (_, _) =>
        {
            // 방송 화면에 휴식 알림이 나오지 않게 한다.
            Win32.ExcludeFromCapture(new WindowInteropHelper(this).Handle);
        };
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 16;
            Top = area.Bottom - ActualHeight - 16;
        };
    }

    private void ScoreSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdateScoreText();

    private void UpdateScoreText()
    {
        if (ScoreText == null) return;
        int s = (int)ScoreSlider.Value;
        string label = s switch { 0 => "없음", <= 2 => "약간", <= 4 => "조금", <= 6 => "보통", <= 8 => "심함", _ => "매우 심함" };
        ScoreText.Text = $"{s} {label}";
    }

    private void Rest_Click(object sender, RoutedEventArgs e)
    {
        Result = BreakPromptResult.Rest;
        Close();
    }

    private void Snooze_Click(object sender, RoutedEventArgs e)
    {
        Result = BreakPromptResult.Snooze;
        Close();
    }
}
