using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using SteadyWindow.Motion;
using SteadyWindow.Native;
using ProcessInfo = SteadyWindow.Native.ProcessInfo;
using SteadyWindow.Overlay;
using SteadyWindow.Profiles;
using SteadyWindow.Settings;
using SteadyWindow.UI;
using SteadyWindow.Wellness;
using Forms = System.Windows.Forms;

namespace SteadyWindow;

/// <summary>앱 전체를 묶는다: 설정, 오버레이, 움직임 감지, 휴식 타이머, 프로필, 단축키, 트레이.</summary>
public sealed class AppController : IDisposable
{
    private readonly DispatcherTimer _motionTimer;
    private readonly DispatcherTimer _slowTimer;
    private readonly Stopwatch _motionClock = Stopwatch.StartNew();
    private readonly Stopwatch _slowClock = Stopwatch.StartNew();
    private readonly MotionSmoother _smoother = new();
    private readonly ForegroundWatcher _foreground;
    private readonly HotkeyManager _hotkeys;
    private readonly Forms.NotifyIcon _tray;
    private readonly Forms.ToolStripMenuItem _trayToggle;
    private readonly System.Drawing.Icon _trayIcon;

    private MotionDetector? _detector;
    private VignetteWindow? _vignette;
    private int _statsTick;
    private System.Drawing.Rectangle? _detectorBounds;
    private SettingsWindow? _settingsWindow;
    public Updater Updater { get; } = new();
    private BreakPromptWindow? _prompt;
    private OverlaySettings? _previewOverlay;
    private bool _fullscreenNotified;
    private readonly GameDetector _gameDetector = new();
    private readonly Dictionary<string, GameDetection> _knownGames = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _notifiedGames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stopwatch _recheckClock = Stopwatch.StartNew();
    private (bool st, bool dy)? _vignetteBeforeToggle;

    public AppSettings Settings { get; }
    public SymptomLog Symptoms { get; }
    public BreakTimer BreakTimer { get; }
    public OverlayWindow Overlay { get; }

    public GameProfile? ActiveProfile { get; private set; }
    public string? LastForegroundProcess { get; private set; }
    /// <summary>마지막으로 앞에 있던 창의 제목 (설정 창 제외).</summary>
    public string? LastForegroundTitle => _foreground.Current?.Title;
    /// <summary>자동 감지된 앞의 게임. 감지 꺼짐·게임 아님이면 null.</summary>
    public GameDetection? DetectedGame { get; private set; }
    /// <summary>지금 앞에 게임이 있는지(등록한 프로필 또는 자동 감지).</summary>
    public bool IsGameActive => ActiveProfile != null || DetectedGame != null;
    public GameDetector GameDetector => _gameDetector;
    public double SmoothedMotion => _smoother.Value;
    public bool ExclusiveFullscreenDetected { get; private set; }
    public IReadOnlyList<string> HotkeyFailures => _hotkeys.Failed;

    /// <summary>설정 창에서 편집 중인 설정을 미리 보여 준다. null이면 평소 상태로 돌아간다.</summary>
    public OverlaySettings? PreviewOverlay
    {
        get => _previewOverlay;
        set
        {
            _previewOverlay = value;
            Log.Write($"preview {(value != null ? "on" : "off")}");
            ApplyOverlayState();
        }
    }

    public OverlaySettings ActiveOverlay =>
        _previewOverlay ?? ActiveProfile?.Overlay ?? (AttachedGame != null ? _lastGameProfile?.Overlay : null) ?? Settings.DefaultOverlay;

    public bool OverlayVisible =>
        Settings.OverlayEnabled &&
        !(AttachedGameMinimized && _previewOverlay == null) &&   // 붙어 있던 게임을 최소화하면 같이 숨는다
        (!Settings.AutoProfileMode || IsGameActive || _previewOverlay != null);

    // ---- 마지막 게임 창에 붙어 있기 ----
    // 게임 창 밖(바탕화면·다른 창)을 눌러도 오버레이가 모니터 전체로 커지지 않고 마지막 게임 창에 남게 한다.
    private ForegroundInfo? _lastGameWindow;
    private GameProfile? _lastGameProfile;
    private readonly Stopwatch _attachScanClock = Stopwatch.StartNew();

    /// <summary>
    /// 아직 붙을 게임 창이 없으면(앱을 켰을 때 게임이 뒤에 있는 경우 등) 실행 중인 게임 창을 찾아 붙는다.
    /// 화면 전체 창 목록을 훑으므로 5초에 한 번만 한다.
    /// </summary>
    private void TryAttachToRunningGame()
    {
        if (!Settings.FollowGameWindow || IsGameActive || _lastGameWindow != null) return;
        if (_attachScanClock.Elapsed.TotalSeconds < 5) return;
        _attachScanClock.Restart();
        try
        {
            var game = _gameDetector.ScanRunningGames(Settings.ExcludedProcesses)
                .FirstOrDefault(g => ProcessInfo.GetClientScreenRect(g.Hwnd) != null);
            if (game == null)
            {
                // 감지기는 못 찾았어도 등록한 게임 프로필과 이름이 맞는 창이 있으면 그 창에 붙는다.
                foreach (var (hwnd, pid) in ProcessInfo.GetTopLevelWindows())
                {
                    string title = ProcessInfo.GetWindowTitle(hwnd);
                    string name;
                    try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; } catch { continue; }
                    if (Settings.Profiles.Any(pr => pr.Matches(name, title)) && ProcessInfo.GetClientScreenRect(hwnd) != null)
                    {
                        game = new GameDetection(name, null, "게임 프로필", title, hwnd, pid);
                        break;
                    }
                }
            }
            if (game == null) return;
            _lastGameWindow = new ForegroundInfo(game.Hwnd, game.Pid, game.ProcessName, game.WindowTitle);
            _lastGameProfile = Settings.Profiles.FirstOrDefault(p => p.Matches(game.ProcessName, game.WindowTitle));
            Log.Write($"attached to running game window: {game.ProcessName} \"{game.WindowTitle}\"");
            ApplyOverlayState();
        }
        catch (Exception ex)
        {
            Log.Write($"attach scan failed: {ex.Message}");
        }
    }

    /// <summary>게임이 지금 앞에 없지만 마지막 게임 창이 아직 열려 있으면 그 창. 게임 창 따라가기가 꺼져 있으면 null.</summary>
    private ForegroundInfo? AttachedGame =>
        !IsGameActive && Settings.FollowGameWindow && _lastGameWindow is { } g && ProcessInfo.WindowExists(g.Hwnd) ? g : null;

    /// <summary>붙어 있던 게임 창이 최소화(또는 숨김) 상태인지.</summary>
    private bool AttachedGameMinimized => AttachedGame is { } g && ProcessInfo.GetClientScreenRect(g.Hwnd) == null;

    public string MotionStatus
    {
        get
        {
            if (!ActiveOverlay.DynamicVignetteEnabled) return "● 움직임 감지 꺼짐";
            if (!OverlayVisible) return "● 움직임 감지 대기 중 (오버레이 숨김)";
            if (_detector?.LastError is { } err) return $"⚠ 움직임 감지 오류, 다시 연결하는 중: {err}";
            return $"✔ 움직임 감지 중 (현재 {SmoothedMotion:P0})";
        }
    }

    public AppController()
    {
        Settings = AppSettings.Load();
        Log.Write($"=== start (enabled={Settings.OverlayEnabled}, gameOnly={Settings.AutoProfileMode}, autoDetect={Settings.AutoDetectGames}) ===");
        Symptoms = new SymptomLog(Path.Combine(AppSettings.Directory, "symptoms.json"));
        BreakTimer = new BreakTimer(TimeSpan.FromMinutes(Settings.Wellness.PlayMinutes))
        {
            Enabled = Settings.Wellness.BreakReminderEnabled,
        };
        BreakTimer.BreakDue += (_, _) => ShowSymptomPrompt(scheduled: true);

        Overlay = new OverlayWindow(MonitorBounds(), Settings.ExcludeFromCapture);
        Overlay.SizeChanged += (_, _) => Overlay.Renderer.InvalidateVisual();
        Overlay.SetOverlaySettings(ActiveOverlay);

        Settings.PropertyChanged += OnSettingsChanged;
        Settings.Wellness.PropertyChanged += OnWellnessChanged;

        _foreground = new ForegroundWatcher();
        _foreground.Changed += (_, info) =>
        {
            if (info == null) return;
            Log.Write($"foreground: {info.ProcessName} pid={info.Pid} title=\"{info.Title}\"");
            LastForegroundProcess = info.ProcessName;
            EvaluateForegroundGame(useCache: true);
            RefreshActiveProfile();
        };

        _hotkeys = new HotkeyManager();
        RegisterHotkeys();

        _trayIcon = LoadAppIcon() ?? CreateTrayIcon();
        _trayToggle = new Forms.ToolStripMenuItem("오버레이 켜기", null, (_, _) => ToggleOverlay()) { Checked = Settings.OverlayEnabled };
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(_trayToggle);
        menu.Items.Add("설정...", null, (_, _) => ShowSettings());
        menu.Items.Add("멀미 기록...", null, (_, _) => ShowSymptomPrompt(scheduled: false));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("종료", null, (_, _) => System.Windows.Application.Current.Shutdown());
        _tray = new Forms.NotifyIcon { Icon = _trayIcon, Text = "SteadyWindow", ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => ShowSettings();

        // 약 60Hz: 게임 창 위치 추적 + 비네트 진하기 갱신. 비네트는 투명도 숫자만 바꾸므로 가볍다.
        _motionTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(16) };
        _motionTimer.Tick += (_, _) => FastTick();
        _motionTimer.Start();

        _slowTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _slowTimer.Tick += (_, _) => SlowTick();
        _slowTimer.Start();

        Overlay.Show();
        _vignette = new VignetteWindow(Settings.ExcludeFromCapture);
        _vignette.PlaceBelow(Overlay.Handle);
        ApplyOverlayState();

        if (Settings.ExcludeFromCapture && !Overlay.CaptureExcluded)
            Notify("캡처 제외를 적용하지 못했습니다. Windows 10 2004 이상이 필요합니다. 방송에 오버레이가 보일 수 있어요.", Forms.ToolTipIcon.Warning);
        else
            Notify("SteadyWindow가 실행 중입니다. 트레이 아이콘을 더블클릭하면 설정이 열립니다. (Ctrl+Alt+S: 켜기/끄기)");

        // 켤 때마다 새 버전 확인 (설치판에서만). 화면을 막지 않도록 뒤에서 돈다.
        if (Settings.AutoUpdate) _ = CheckForUpdatesAsync(quiet: true);
    }

    /// <summary>새 버전을 확인하고 있으면 설치 후 다시 켠다. quiet이면 '최신 버전' 같은 결과는 알리지 않는다.</summary>
    public async System.Threading.Tasks.Task CheckForUpdatesAsync(bool quiet)
    {
        bool updating = await Updater.CheckAndApplyAsync(msg => Notify(msg), SaveSettings);
        if (!updating && !quiet) Notify(Updater.Status);
    }

    // ---------------- 상태 반영 ----------------

    private System.Drawing.Rectangle MonitorBounds()
    {
        var screens = Forms.Screen.AllScreens;
        var screen = Array.Find(screens, s => s.DeviceName == Settings.MonitorDevice) ?? Forms.Screen.PrimaryScreen ?? screens[0];
        return screen.Bounds;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(AppSettings.MonitorDevice):
            case nameof(AppSettings.FollowGameWindow):
                UpdatePlacement();
                break;
            case nameof(AppSettings.ExcludeFromCapture):
                Overlay.ApplyCaptureExclusion(Settings.ExcludeFromCapture);
                _vignette?.ApplyCaptureExclusion(Settings.ExcludeFromCapture);
                break;
            case nameof(AppSettings.OverlayEnabled):
                _trayToggle.Checked = Settings.OverlayEnabled;
                break;
            case nameof(AppSettings.AutoDetectGames):
                RefreshGameDetection();
                return;
        }
        ApplyOverlayState();
    }

    private void OnWellnessChanged(object? sender, PropertyChangedEventArgs e)
    {
        var w = Settings.Wellness;
        switch (e.PropertyName)
        {
            case nameof(WellnessSettings.PlayMinutes):
                BreakTimer.SetInterval(TimeSpan.FromMinutes(w.PlayMinutes));
                break;
            case nameof(WellnessSettings.BreakReminderEnabled):
                BreakTimer.Enabled = w.BreakReminderEnabled;
                break;
        }
    }

    /// <summary>앞 창이 게임인지 판단한다. 한 번 게임으로 판단한 프로세스는 이번 실행 동안 기억한다.</summary>
    private void EvaluateForegroundGame(bool useCache)
    {
        _recheckClock.Restart();
        var fg = _foreground.Current;
        if (!Settings.AutoDetectGames || fg == null)
        {
            DetectedGame = null;
            return;
        }
        if (GameDetector.IsExcluded(fg.ProcessName, Settings.ExcludedProcesses))
        {
            DetectedGame = null;
            return;
        }
        if (useCache && _knownGames.TryGetValue(fg.ProcessName, out var known))
        {
            DetectedGame = known with { WindowTitle = fg.Title };
            return;
        }

        GameDetection? d = null;
        try { d = _gameDetector.Detect(fg.Hwnd, fg.Pid, fg.ProcessName, Settings.ExcludedProcesses); }
        catch (Exception ex) { Debug.WriteLine($"[GameDetector] {ex}"); }
        DetectedGame = d;
        Log.Write(d != null ? $"detect {fg.ProcessName}: GAME ({d.Reason})" : $"detect {fg.ProcessName}: not a game");
        if (d == null) return;

        _knownGames[d.ProcessName] = d;
        if (_notifiedGames.Add(d.ProcessName) && Settings.OverlayEnabled)
        {
            bool hasProfile = Settings.Profiles.Any(p => p.Matches(d.ProcessName, d.WindowTitle));
            Notify($"게임 감지: {d.DisplayName} ({d.Reason}) · {(hasProfile ? "게임 프로필" : "기본 설정")}으로 오버레이를 적용합니다.");
        }
    }

    /// <summary>제외 목록이나 감지 설정이 바뀌었을 때 기억한 결과를 버리고 다시 판단한다.</summary>
    public void RefreshGameDetection()
    {
        _knownGames.Clear();
        EvaluateForegroundGame(useCache: false);
        RefreshActiveProfile();
    }

    /// <summary>지금 앞의 감지된 게임을 '게임 아님'으로 지정한다.</summary>
    public void ExcludeProcess(string processName)
    {
        if (!Settings.ExcludedProcesses.Any(x => string.Equals(x, processName, StringComparison.OrdinalIgnoreCase)))
            Settings.ExcludedProcesses.Add(processName);
        RefreshGameDetection();
        SaveSettings();
    }

    public void RefreshActiveProfile()
    {
        var fg = _foreground.Current;
        ActiveProfile = fg == null ? null : Settings.Profiles.FirstOrDefault(p => p.Matches(fg.ProcessName, fg.Title));
        if (IsGameActive && fg != null)
        {
            if (_lastGameWindow?.Hwnd != fg.Hwnd) Log.Write($"attached to game window: {fg.ProcessName} \"{fg.Title}\"");
            _lastGameWindow = fg;
            _lastGameProfile = ActiveProfile;
        }
        else if (_lastGameWindow != null && !ProcessInfo.WindowExists(_lastGameWindow.Hwnd))
        {
            Log.Write("attached game window closed");
            _lastGameWindow = null;
            _lastGameProfile = null;
        }
        ApplyOverlayState();
    }

    private void ApplyOverlayState()
    {
        Overlay.SetOverlaySettings(ActiveOverlay);
        bool visible = OverlayVisible;
        if (visible != Overlay.IsVisible)
            Log.Write($"overlay {(visible ? "SHOW" : "HIDE")} (enabled={Settings.OverlayEnabled}, gameOnly={Settings.AutoProfileMode}, " +
                      $"profile={ActiveProfile?.DisplayName ?? "-"}, detected={DetectedGame?.DisplayName ?? "-"}, preview={_previewOverlay != null})");
        if (visible && !Overlay.IsVisible) Overlay.Show();
        else if (!visible && Overlay.IsVisible) Overlay.Hide();
        UpdatePlacement();
    }

    /// <summary>게임 창을 따라가는 중이면 그 창의 내용 영역, 아니면 선택한 모니터 전체.</summary>
    private System.Drawing.Rectangle TargetRect()
    {
        if (Settings.FollowGameWindow)
        {
            if (IsGameActive && _foreground.Current is { } fg && ProcessInfo.GetClientScreenRect(fg.Hwnd) is { } r)
                return r;
            // 게임 밖을 눌렀어도 게임 창이 열려 있으면 그 창에 그대로 붙어 있는다.
            if (AttachedGame is { } g && ProcessInfo.GetClientScreenRect(g.Hwnd) is { } r2)
                return r2;
        }
        return MonitorBounds();
    }

    /// <summary>오버레이 위치·크기와 움직임 감지 영역을 지금 상태에 맞춘다. 33ms마다 불린다.</summary>
    private void UpdatePlacement()
    {
        var target = TargetRect();
        if (target != Overlay.Bounds)
        {
            Log.Write($"overlay placement -> {target.X},{target.Y} {target.Width}x{target.Height}");
            Overlay.MoveTo(target);
        }
        UpdateDetector();
        if (_detector != null && _detectorBounds is { } mon)
        {
            // 감지 영역 = 게임 창이 모니터 안에서 차지하는 부분
            var region = System.Drawing.Rectangle.Intersect(target, mon);
            region.Offset(-mon.X, -mon.Y);
            _detector.Region = region == new System.Drawing.Rectangle(0, 0, mon.Width, mon.Height) ? null : region;
        }
    }

    private void UpdateDetector()
    {
        bool needed = OverlayVisible && ActiveOverlay.DynamicVignetteEnabled;
        // 게임 창이 있는 모니터를 캡처한다.
        var monitor = Forms.Screen.FromRectangle(Overlay.Bounds).Bounds;
        if (needed && (_detector == null || _detectorBounds != monitor))
        {
            StopDetector();
            _detectorBounds = monitor;
            _detector = new MotionDetector(monitor);
            _detector.Start();
            _motionClock.Restart();
        }
        else if (!needed && _detector != null)
        {
            StopDetector();
        }
    }

    private void StopDetector()
    {
        _detector?.Dispose();
        _detector = null;
        _detectorBounds = null;
        _smoother.Reset();
    }

    /// <summary>16ms마다: 게임 창 추적, 움직임 값 평활화, 비네트 진하기 반영.</summary>
    private void FastTick()
    {
        // 게임 창을 최소화·복원하면 바로 숨기거나 다시 보여 준다.
        if (OverlayVisible != Overlay.IsVisible) ApplyOverlayState();
        else if (OverlayVisible) UpdatePlacement();

        double dt = _motionClock.Elapsed.TotalSeconds;
        _motionClock.Restart();
        var ov = ActiveOverlay;
        double dynamic = 0;
        if (_detector != null)
        {
            _smoother.AttackSeconds = ov.AttackSeconds;
            _smoother.ReleaseSeconds = ov.ReleaseSeconds;
            dynamic = _smoother.Update(MotionAnalyzer.ToIntensity(_detector.LatestDifference, ov.MotionSensitivity), dt);
        }
        UpdateVignette(dynamic);
    }

    private void UpdateVignette(double dynamicIntensity)
    {
        if (_vignette == null) return;
        var ov = ActiveOverlay;
        double strength = OverlayVisible ? OverlayRenderer.CombinedVignette(ov, dynamicIntensity) : 0;
        // 예전과 같은 느낌이 나도록 가장자리 진하기는 강도의 1.3배까지 (최대 100%)
        _vignette.Update(Overlay.Bounds, ov.VignetteSize, Math.Min(1, strength * 1.3));
    }

    private void SlowTick()
    {
        var dt = _slowClock.Elapsed;
        _slowClock.Restart();

        // 게임은 처음엔 작은 창으로 떴다가 전체화면으로 바뀌는 경우가 많아서, 아직 게임이 아니면 3초마다 다시 본다.
        if (Settings.AutoDetectGames && !IsGameActive && _foreground.Current != null && _recheckClock.Elapsed.TotalSeconds >= 3)
        {
            EvaluateForegroundGame(useCache: true);
            if (DetectedGame != null) ApplyOverlayState();
        }
        BreakTimer.Tick(dt, active: OverlayVisible);
        RefreshActiveProfile();
        _vignette?.PlaceBelow(Overlay.Handle);
        if (_detector != null && ++_statsTick % 10 == 0)
        {
            var (ok, skip) = _detector.Stats;
            Log.Write($"motion detector: analyzed={ok} skipped={skip} smoothed={SmoothedMotion:0.00}");
        }
        TryAttachToRunningGame(); // 프로필 이름을 고치거나 창 제목이 바뀐 경우 반영

        // WPF는 보인다고 알고 있는데 실제 창이 숨겨진 경우(다른 프로그램이 숨김 등) 다시 띄운다.
        if (OverlayVisible && Overlay.Handle != IntPtr.Zero && !ProcessInfo.IsWindowShown(Overlay.Handle))
        {
            Log.Write("overlay was hidden by something else -> showing again");
            Overlay.Hide();
            Overlay.Show();
        }

        ExclusiveFullscreenDetected = Win32.IsExclusiveFullscreenRunning();
        if (ExclusiveFullscreenDetected && OverlayVisible && !_fullscreenNotified)
        {
            _fullscreenNotified = true;
            Notify("독점 전체화면 게임이 감지됐습니다. 오버레이가 보이지 않으면 게임을 '테두리 없는 창 모드'로 바꾸세요.", Forms.ToolTipIcon.Warning);
        }
        else if (!ExclusiveFullscreenDetected)
        {
            _fullscreenNotified = false;
        }

        string state = !Settings.OverlayEnabled ? "꺼짐" : OverlayVisible ? "켜짐" : "대기";
        string profile = ActiveProfile != null ? $" · {ActiveProfile.DisplayName}" : DetectedGame != null ? $" · {DetectedGame.DisplayName}" : "";
        string text = $"SteadyWindow ({state}{profile})";
        _tray.Text = text.Length > 63 ? text[..63] : text;
    }

    // ---------------- 동작 ----------------

    public void ToggleOverlay()
    {
        Settings.OverlayEnabled = !Settings.OverlayEnabled;
        Log.Write($"overlay toggled -> enabled={Settings.OverlayEnabled}");
    }

    private void RegisterHotkeys()
    {
        const uint mods = Win32.MOD_CONTROL | Win32.MOD_ALT;
        _hotkeys.Register(mods, 0x53, "Ctrl+Alt+S", () =>
        {
            ToggleOverlay();
            SaveSettings();
        });
        _hotkeys.Register(mods, 0x43, "Ctrl+Alt+C", () => ActiveOverlay.CrosshairEnabled = !ActiveOverlay.CrosshairEnabled);
        _hotkeys.Register(mods, 0x46, "Ctrl+Alt+F", () => ActiveOverlay.FrameEnabled = !ActiveOverlay.FrameEnabled);
        _hotkeys.Register(mods, 0x56, "Ctrl+Alt+V", ToggleVignette);
        _hotkeys.Register(mods, 0x26, "Ctrl+Alt+↑", () => AdjustDynamic(+0.1));
        _hotkeys.Register(mods, 0x28, "Ctrl+Alt+↓", () => AdjustDynamic(-0.1));
        _hotkeys.Register(mods, 0x42, "Ctrl+Alt+B", () => ShowSymptomPrompt(scheduled: false));
        _hotkeys.Register(mods, 0x4C, "Ctrl+Alt+L", () => ActiveOverlay.LinesEnabled = !ActiveOverlay.LinesEnabled);
        _hotkeys.Register(mods, 0x45, "Ctrl+Alt+E", () => ActiveOverlay.EdgeMarksEnabled = !ActiveOverlay.EdgeMarksEnabled);
        _hotkeys.Register(mods, 0x44, "Ctrl+Alt+D", () => ActiveOverlay.DotGridEnabled = !ActiveOverlay.DotGridEnabled);
    }

    private void ToggleVignette()
    {
        var ov = ActiveOverlay;
        if (ov.StaticVignetteEnabled || ov.DynamicVignetteEnabled)
        {
            _vignetteBeforeToggle = (ov.StaticVignetteEnabled, ov.DynamicVignetteEnabled);
            ov.StaticVignetteEnabled = false;
            ov.DynamicVignetteEnabled = false;
        }
        else
        {
            var (st, dy) = _vignetteBeforeToggle ?? (false, true);
            ov.StaticVignetteEnabled = st;
            ov.DynamicVignetteEnabled = dy;
        }
        ApplyOverlayState();
    }

    private void AdjustDynamic(double delta)
    {
        var ov = ActiveOverlay;
        ov.DynamicVignetteEnabled = true;
        ov.DynamicVignetteMax = Math.Round(ov.DynamicVignetteMax + delta, 2);
        ApplyOverlayState();
    }

    public void ShowSettings()
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(this);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    public void ShowSymptomPrompt(bool scheduled)
    {
        if (_prompt != null)
        {
            _prompt.Activate();
            return;
        }

        var w = Settings.Wellness;
        double played = BreakTimer.Played.TotalMinutes;
        _prompt = new BreakPromptWindow(played, w.BreakMinutes, w.SnoozeMinutes, scheduled);
        _prompt.Closed += (_, _) =>
        {
            var p = _prompt!;
            _prompt = null;
            HandlePromptResult(p, scheduled, played);
        };
        _prompt.Show();
        _prompt.Activate();
    }

    private void HandlePromptResult(BreakPromptWindow p, bool scheduled, double played)
    {
        var w = Settings.Wellness;
        if (p.Result == BreakPromptResult.Rest)
        {
            Symptoms.Add(new SymptomEntry(DateTime.Now, p.Score, Math.Round(played, 1),
                ActiveProfile?.DisplayName ?? DetectedGame?.DisplayName ?? LastForegroundProcess));
            if (scheduled) BreakTimer.CompleteBreak();

            var messages = new List<string>();
            if (scheduled) messages.Add($"{w.BreakMinutes:0}분 동안 화면에서 눈을 떼고 쉬어 주세요.");
            if (w.AutoAdjustInterval)
            {
                double next = IntervalAdvisor.Recommend(Symptoms.Entries, w.PlayMinutes);
                if (Math.Abs(next - w.PlayMinutes) >= 1)
                {
                    messages.Add($"멀미 기록을 반영해 플레이 간격을 {w.PlayMinutes:0}분에서 {next:0}분으로 바꿨어요.");
                    w.PlayMinutes = next;
                }
            }
            if (p.Score >= 7) messages.Add("멀미가 심하면 오늘은 그만하고 충분히 쉬는 것을 권해요.");
            if (messages.Count > 0) Notify(string.Join(" ", messages));
            SaveSettings();
        }
        else if (scheduled)
        {
            BreakTimer.Snooze(TimeSpan.FromMinutes(w.SnoozeMinutes));
        }
    }

    internal void Notify(string text, Forms.ToolTipIcon icon = Forms.ToolTipIcon.Info)
    {
        _tray.ShowBalloonTip(5000, "SteadyWindow", text, icon);
    }

    public void SaveSettings()
    {
        try { Settings.Save(); }
        catch (Exception ex) { Debug.WriteLine($"[Settings] save failed: {ex}"); }
    }

    private static System.Drawing.Icon? LoadAppIcon()
    {
        try
        {
            var path = Environment.ProcessPath;
            return path == null ? null : System.Drawing.Icon.ExtractAssociatedIcon(path);
        }
        catch (Exception) { return null; }
    }

    private static System.Drawing.Icon CreateTrayIcon()
    {
        using var bmp = new System.Drawing.Bitmap(32, 32);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.Clear(System.Drawing.Color.Transparent);
            using var ring = new System.Drawing.Pen(System.Drawing.Color.FromArgb(255, 90, 170, 255), 4);
            g.DrawEllipse(ring, 3, 3, 26, 26);
            using var dot = new System.Drawing.SolidBrush(System.Drawing.Color.White);
            g.FillEllipse(dot, 12, 12, 8, 8);
        }
        IntPtr h = bmp.GetHicon();
        var icon = (System.Drawing.Icon)System.Drawing.Icon.FromHandle(h).Clone();
        Win32.DestroyIcon(h);
        return icon;
    }

    public void Dispose()
    {
        SaveSettings();
        _motionTimer.Stop();
        _slowTimer.Stop();
        StopDetector();
        _vignette?.Dispose();
        _foreground.Dispose();
        _hotkeys.Dispose();
        _tray.Visible = false;
        _tray.Dispose();
        _trayIcon.Dispose();
        _prompt?.Close();
        _settingsWindow?.Close();
        Overlay.Close();
    }
}
