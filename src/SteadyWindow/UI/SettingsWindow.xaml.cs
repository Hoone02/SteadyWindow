using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SteadyWindow.Settings;

namespace SteadyWindow.UI;

public sealed class SettingsTarget
{
    public SettingsTarget(GameProfile? profile) { Profile = profile; }
    public string Name => Profile == null ? "기본 설정" : Profile.DisplayName;
    public GameProfile? Profile { get; }
}

public sealed class SettingsViewModel : ObservableObject
{
    private SettingsTarget _selected;

    public SettingsViewModel(AppSettings app)
    {
        App = app;
        _selected = new SettingsTarget(null);
        Targets.Add(_selected);
        foreach (var p in app.Profiles) Targets.Add(new SettingsTarget(p));
    }

    public AppSettings App { get; }
    public ObservableCollection<SettingsTarget> Targets { get; } = new();

    public SettingsTarget SelectedTarget
    {
        get => _selected;
        set
        {
            if (value == null || !Set(ref _selected, value)) return;
            Raise(nameof(Overlay));
        }
    }

    public OverlaySettings Overlay => _selected.Profile?.Overlay ?? App.DefaultOverlay;

    public void AddProfile(GameProfile p)
    {
        App.Profiles.Add(p);
        var t = new SettingsTarget(p);
        Targets.Add(t);
        SelectedTarget = t;
    }

    public void RemoveProfile(GameProfile p)
    {
        App.Profiles.Remove(p);
        var t = Targets.FirstOrDefault(x => x.Profile == p);
        if (t == null) return;
        if (SelectedTarget == t) SelectedTarget = Targets[0];
        Targets.Remove(t);
    }
}

public partial class SettingsWindow : Window
{
    private readonly AppController _controller;
    private readonly SettingsViewModel _vm;
    private readonly DispatcherTimer _statusTimer;
    private bool _updatingPreset;

    private void OnUpdateStatusChanged(object? sender, EventArgs e) =>
        Dispatcher.BeginInvoke(() => UpdateStatusText.Text = _controller.Updater.Status);

    private async void CheckUpdate_Click(object sender, RoutedEventArgs e) =>
        await _controller.CheckForUpdatesAsync(quiet: true);

    public SettingsWindow(AppController controller)
    {
        InitializeComponent();
        _controller = controller;
        _vm = new SettingsViewModel(controller.Settings);
        DataContext = _vm;
        VersionText.Text = $"버전 {typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3)}";
        controller.Updater.StatusChanged += OnUpdateStatusChanged;
        if (controller.Updater.Status.Length > 0) UpdateStatusText.Text = controller.Updater.Status;

        // 활성 게임 프로필이 있으면 그걸 먼저 보여 준다.
        var active = controller.ActiveProfile;
        if (active != null)
            _vm.SelectedTarget = _vm.Targets.FirstOrDefault(t => t.Profile == active) ?? _vm.Targets[0];

        // 첫 항목(장치 이름 없음)은 '항상 주 모니터'다.
        MonitorList.Items.Add(new MonitorChoice(null, "주 모니터 (자동)"));
        var screens = System.Windows.Forms.Screen.AllScreens;
        for (int i = 0; i < screens.Length; i++)
        {
            var sc = screens[i];
            var b = sc.Bounds;
            MonitorList.Items.Add(new MonitorChoice(sc.DeviceName,
                $"모니터 {i + 1}   ·   {b.Width}×{b.Height}{(sc.Primary ? "   ·   주 모니터" : "")}"));
        }
        MonitorList.SelectedItem = MonitorList.Items.Cast<MonitorChoice>()
            .FirstOrDefault(m => m.Device == _vm.App.MonitorDevice) ?? MonitorList.Items[0];

        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(SettingsViewModel.Overlay)) return;
            _controller.PreviewOverlay = _vm.Overlay;
            PreviewRenderer.Settings = _vm.Overlay;
        };
        _controller.PreviewOverlay = _vm.Overlay;
        PreviewRenderer.Settings = _vm.Overlay;
        PreviewBg_Checked(PreviewDark, new RoutedEventArgs());

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _statusTimer.Tick += (_, _) => UpdateStatus();
        _statusTimer.Start();
        UpdateStatus();
        RefreshRunningGames();

        Closed += (_, _) =>
        {
            _controller.Updater.StatusChanged -= OnUpdateStatusChanged;
            _statusTimer.Stop();
            _controller.PreviewOverlay = null;
            _controller.SaveSettings();
        };
    }

    // ---------------- 창 ----------------

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    // ---------------- 상태 표시 ----------------

    private void UpdateStatus()
    {
        var c = _controller;
        var s = c.Settings;
        MotionMeter.Value = c.SmoothedMotion;
        MotionMeterHome.Value = c.SmoothedMotion;

        // 홈: 큰 상태
        // 게임 이름은 창 제목에서 뽑은 이름을 먼저 쓴다 (javaw → Minecraft Forge 1.20.1).
        string fgTitle = Profiles.GameTitle.Extract(c.LastForegroundTitle);
        string? game = !c.IsGameActive ? null
            : fgTitle.Length > 0 ? fgTitle
            : c.ActiveProfile?.DisplayName ?? c.DetectedGame?.DisplayName;
        if (!s.OverlayEnabled)
        {
            StatusTitle.Text = "꺼져 있어요";
            StatusSub.Text = "스위치를 켜면 바로 동작해요";
        }
        else if (game != null)
        {
            StatusTitle.Text = $"{game}";
            StatusSub.Text = c.ActiveProfile != null ? "게임별 설정으로 보호 중" : "게임 감지됨 · 기본 설정으로 보호 중";
        }
        else if (s.AutoProfileMode)
        {
            StatusTitle.Text = "게임을 기다리는 중";
            StatusSub.Text = "게임을 켜면 자동으로 나타나요";
        }
        else
        {
            StatusTitle.Text = "켜져 있어요";
            StatusSub.Text = "모든 화면 위에 표시하고 있어요";
        }

        // 방송 노출
        bool supported = Native.Win32.SupportsExcludeFromCapture;
        if (!supported)
        {
            CaptureText.Text = "숨길 수 없음";
            CaptureStatusText.Text = "이 Windows 버전은 지원하지 않아요 (Windows 10 2004 이상 필요)";
        }
        else if (!s.ExcludeFromCapture)
        {
            CaptureText.Text = "보임";
            CaptureStatusText.Text = "지금은 OBS·화면 공유에 오버레이가 보여요";
        }
        else
        {
            CaptureText.Text = c.Overlay.CaptureExcluded ? "숨김" : "숨김 실패";
            CaptureStatusText.Text = "OBS, Discord 화면 공유, 캡처 도구에 찍히지 않아요";
        }

        NextBreakText.Text = s.Wellness.BreakReminderEnabled
            ? $"{Math.Ceiling(c.BreakTimer.Remaining.TotalMinutes):0}분 뒤"
            : "꺼짐";

        bool exclusive = c.ExclusiveFullscreenDetected;
        FullscreenStatusText.Visibility = exclusive ? Visibility.Visible : Visibility.Collapsed;
        FullscreenStatusText.Text = "전체화면 게임 위에는 오버레이가 보이지 않을 수 있어요. 게임을 '테두리 없는 창 모드'로 바꿔 주세요.";

        // 강도 단계
        int? level = ProtectionPresets.Detect(_vm.Overlay);
        _updatingPreset = true;
        PresetOff.IsChecked = level == ProtectionPresets.Off;
        PresetLow.IsChecked = level == ProtectionPresets.Low;
        PresetMid.IsChecked = level == ProtectionPresets.Medium;
        PresetHigh.IsChecked = level == ProtectionPresets.High;
        PresetMax.IsChecked = level == ProtectionPresets.Max;
        _updatingPreset = false;
        string target = _vm.SelectedTarget.Profile == null ? "" : $"  ({_vm.SelectedTarget.Profile.DisplayName} 설정)";
        PresetDesc.Text = ProtectionPresets.Describe(level) + target;

        MotionStatusText.Text = !_vm.Overlay.DynamicVignetteEnabled ? "꺼져 있어요"
            : !c.OverlayVisible ? "오버레이가 숨겨져 있어서 쉬는 중"
            : "화면을 움직여 보면 막대가 움직여요";

        // 게임
        string title = Profiles.GameTitle.Extract(c.LastForegroundTitle);
        ForegroundTitle.Text = c.LastForegroundProcess == null ? "없음" : title.Length > 0 ? title : c.LastForegroundProcess;
        if (c.ActiveProfile != null)
            ForegroundText.Text = $"{c.LastForegroundProcess}  ·  게임별 설정 '{c.ActiveProfile.DisplayName}' 적용 중";
        else if (c.DetectedGame != null)
            ForegroundText.Text = $"{c.LastForegroundProcess}  ·  게임으로 감지됨 ({c.DetectedGame.Reason})";
        else
            ForegroundText.Text = c.LastForegroundProcess == null ? "" : $"{c.LastForegroundProcess}  ·  게임이 아니에요";
        ExcludeCurrentButton.IsEnabled = c.DetectedGame != null;

        // 휴식
        BreakStatusText.Text = s.Wellness.BreakReminderEnabled
            ? $"{Math.Ceiling(c.BreakTimer.Remaining.TotalMinutes):0}분 뒤 휴식"
            : "휴식 알림이 꺼져 있어요";
        var entries = c.Symptoms.Entries;
        if (entries.Count == 0)
        {
            SymptomSummaryText.Text = $"이번에 {c.BreakTimer.Played.TotalMinutes:0}분 플레이 · 아직 멀미 기록이 없어요";
        }
        else
        {
            var recent = entries.TakeLast(5).ToList();
            SymptomSummaryText.Text =
                $"이번에 {c.BreakTimer.Played.TotalMinutes:0}분 플레이 · 최근 멀미 평균 {recent.Average(e => e.Score):0.0}/10 · 기록 {entries.Count}개";
        }

        HotkeyFailText.Text = c.HotkeyFailures.Count > 0
            ? "다른 프로그램이 이미 쓰고 있어 등록하지 못한 단축키: " + string.Join(", ", c.HotkeyFailures)
            : "";
    }

    /// <summary>미리보기 배경: 밝은 화면에서도 기준점이 잘 보이는지 확인할 수 있게 한다.</summary>
    private void PreviewBg_Checked(object sender, RoutedEventArgs e)
    {
        if (PreviewBox == null) return;
        System.Windows.Media.Brush bg;
        System.Windows.Media.Brush fg;
        if (sender == PreviewLight)
        {
            bg = new System.Windows.Media.LinearGradientBrush(
                System.Windows.Media.Color.FromRgb(0xF2, 0xF2, 0xF2), System.Windows.Media.Color.FromRgb(0xC9, 0xC9, 0xCC), 90);
            fg = System.Windows.Media.Brushes.Black;
        }
        else if (sender == PreviewScene)
        {
            // 하늘·지평선·땅을 흉내 낸 간단한 게임 화면
            var g = new System.Windows.Media.LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            g.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromRgb(0x7F, 0xB3, 0xE0), 0));
            g.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromRgb(0xC8, 0xDE, 0xF0), 0.52));
            g.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromRgb(0x6B, 0x8E, 0x4E), 0.53));
            g.GradientStops.Add(new System.Windows.Media.GradientStop(System.Windows.Media.Color.FromRgb(0x3E, 0x5A, 0x2E), 1));
            bg = g;
            fg = System.Windows.Media.Brushes.Black;
        }
        else
        {
            bg = new System.Windows.Media.LinearGradientBrush(
                System.Windows.Media.Color.FromRgb(0x2A, 0x2A, 0x2F), System.Windows.Media.Color.FromRgb(0x12, 0x12, 0x14), 90);
            fg = System.Windows.Media.Brushes.White;
        }
        PreviewBox.Background = bg;
        PreviewBox.Tag = fg;
    }

    private void Preset_Checked(object sender, RoutedEventArgs e)
    {
        if (_updatingPreset || sender is not RadioButton { Tag: string tag }) return;
        ProtectionPresets.Apply(_vm.Overlay, int.Parse(tag));
    }

    // ---------------- 기준점 ----------------

    private sealed record MonitorChoice(string? Device, string Label);

    private void MonitorList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MonitorList.SelectedItem is MonitorChoice m) _vm.App.MonitorDevice = m.Device;
    }

    private void CrosshairColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string color }) _vm.Overlay.CrosshairColor = color;
    }

    private void FrameColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string color }) _vm.Overlay.FrameColor = color;
    }

    private void DotColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string color }) _vm.Overlay.DotGridColor = color;
    }

    private void EdgeColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string color }) _vm.Overlay.EdgeMarkColor = color;
    }

    private void LineColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string color }) _vm.Overlay.LineColor = color;
    }

    private void RecordSymptom_Click(object sender, RoutedEventArgs e) => _controller.ShowSymptomPrompt(scheduled: false);

    // ---------------- 게임 ----------------

    private void AddProfile_Click(object sender, RoutedEventArgs e) => TryAddProfile(NewProfileBox.Text);

    private void AddForeground_Click(object sender, RoutedEventArgs e)
    {
        string title = Profiles.GameTitle.Extract(_controller.LastForegroundTitle);
        TryAddProfile(title.Length > 0 ? title : _controller.LastForegroundProcess);
    }

    /// <summary>게임 이름(창 제목에 들어 있는 글자)으로 게임별 설정을 만든다. 프로세스 이름을 넣어도 맞는다.</summary>
    private void TryAddProfile(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        name = name.Trim();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        if (_vm.App.Profiles.Any(p => string.Equals(p.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, $"'{name}'은(는) 이미 등록돼 있어요.", "SteadyWindow");
            return;
        }
        // 지금 편집 중인 설정을 복사해서 시작한다.
        var profile = new GameProfile { Title = name, Overlay = _vm.Overlay.Clone() };
        _vm.AddProfile(profile);
        ProfileList.SelectedItem = profile;
        NewProfileBox.Text = "";
        _controller.RefreshActiveProfile();
    }

    private void RefreshRunningGames()
    {
        var games = _controller.GameDetector.ScanRunningGames(_vm.App.ExcludedProcesses);
        RunningGamesList.ItemsSource = games;
        RunningGamesEmptyText.Text = games.Count == 0
            ? "감지된 게임이 없어요. 목록에 없는 게임은 아래 '게임별 설정'에 게임 이름을 직접 추가하세요."
            : "";
        RunningGamesEmptyText.Visibility = games.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshRunning_Click(object sender, RoutedEventArgs e) => RefreshRunningGames();

    private void ProfileFromRunning_Click(object sender, RoutedEventArgs e)
    {
        if (RunningGamesList.SelectedItem is Profiles.GameDetection d) TryAddProfile(d.DisplayName);
        else if (RunningGamesList.Items.Count == 1 && RunningGamesList.Items[0] is Profiles.GameDetection only) TryAddProfile(only.DisplayName);
    }

    private void ExcludeRunning_Click(object sender, RoutedEventArgs e)
    {
        if (RunningGamesList.SelectedItem is not Profiles.GameDetection d) return;
        _controller.ExcludeProcess(d.ProcessName);
        RefreshRunningGames();
    }

    private void ExcludeCurrent_Click(object sender, RoutedEventArgs e)
    {
        if (_controller.DetectedGame is { } d) _controller.ExcludeProcess(d.ProcessName);
        RefreshRunningGames();
    }

    private void RemoveExcluded_Click(object sender, RoutedEventArgs e)
    {
        if (ExcludedList.SelectedItem is not string name) return;
        _vm.App.ExcludedProcesses.Remove(name);
        _controller.RefreshGameDetection();
        RefreshRunningGames();
    }

    private void RemoveProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileList.SelectedItem is not GameProfile p) return;
        _vm.RemoveProfile(p);
        _controller.RefreshActiveProfile();
    }
}
