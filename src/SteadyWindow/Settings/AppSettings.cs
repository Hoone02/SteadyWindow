using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteadyWindow.Settings;

public enum CrosshairShape { Dot, Cross, CrossDot, Circle, CircleDot }

public enum LineDirection { Both, Horizontal, Vertical }

public enum DotPattern { Grid, Staggered }

/// <summary>오버레이 모양 설정. 기본값과 게임별 프로필이 각각 하나씩 가진다.</summary>
public sealed class OverlaySettings : ObservableObject
{
    // 고정 기준점
    private bool _crosshairEnabled = true;
    private CrosshairShape _crosshairShape = CrosshairShape.Dot;
    private string _crosshairColor = "#FFFFFFFF";
    private double _crosshairSize = 8;
    private double _crosshairThickness = 2;
    private double _crosshairOpacity = 0.85;
    private bool _crosshairOutline = true;
    private double _crosshairOffsetX;
    private double _crosshairOffsetY;

    // 정적 비네트
    private bool _staticVignetteEnabled;
    private double _staticVignetteStrength = 0.25;

    // 동적 비네트
    private bool _dynamicVignetteEnabled = true;
    private double _dynamicVignetteMax = 0.7;
    private double _vignetteSize = 0.65;
    private double _motionSensitivity = 0.5;
    private double _attackSeconds = 0.15;
    private double _releaseSeconds = 0.6;

    // 고정 프레임
    // 십자 기준선 (화면을 가로지르는 고정된 가로·세로선)
    private bool _linesEnabled;
    private LineDirection _lineDirection = LineDirection.Both;
    private double _lineLength = 1.0;
    private double _lineGapRatio = 0.04;
    private double _lineThickness = 1.5;
    private double _lineOpacity = 0.35;
    private string _lineColor = "#FFFFFFFF";
    private bool _lineOutline = true;

    // 가장자리 표시 (화면 가장자리 가운데에만 굵게 그리는 십자 막대)
    private bool _edgeMarksEnabled;
    private LineDirection _edgeMarkDirection = LineDirection.Both;
    private double _edgeMarkLength = 60;
    private double _edgeMarkThickness = 8;
    private double _edgeMarkOpacity = 0.6;
    private string _edgeMarkColor = "#FFFFFFFF";
    private bool _edgeMarkOutline = true;

    // 점 타일 (화면 전체에 일정 간격으로 깔리는 고정된 점 무늬)
    private bool _dotGridEnabled;
    private DotPattern _dotGridPattern = DotPattern.Grid;
    private double _dotGridSpacing = 90;
    private double _dotGridSize = 4;
    private double _dotGridCenterGap = 0.3;
    private double _dotGridOpacity = 0.35;
    private string _dotGridColor = "#FFFFFFFF";
    private bool _dotGridOutline = true;

    private bool _frameEnabled;
    private double _frameThickness = 24;
    private string _frameColor = "#FF000000";
    private double _frameOpacity = 0.6;

    public bool CrosshairEnabled { get => _crosshairEnabled; set => Set(ref _crosshairEnabled, value); }
    public CrosshairShape CrosshairShape { get => _crosshairShape; set => Set(ref _crosshairShape, value); }
    public string CrosshairColor { get => _crosshairColor; set => Set(ref _crosshairColor, value); }
    public double CrosshairSize { get => _crosshairSize; set => Set(ref _crosshairSize, Math.Clamp(value, 2, 200)); }
    public double CrosshairThickness { get => _crosshairThickness; set => Set(ref _crosshairThickness, Math.Clamp(value, 1, 20)); }
    public double CrosshairOpacity { get => _crosshairOpacity; set => Set(ref _crosshairOpacity, Math.Clamp(value, 0.05, 1)); }
    public bool CrosshairOutline { get => _crosshairOutline; set => Set(ref _crosshairOutline, value); }
    public double CrosshairOffsetX { get => _crosshairOffsetX; set => Set(ref _crosshairOffsetX, value); }
    public double CrosshairOffsetY { get => _crosshairOffsetY; set => Set(ref _crosshairOffsetY, value); }

    public bool StaticVignetteEnabled { get => _staticVignetteEnabled; set => Set(ref _staticVignetteEnabled, value); }
    public double StaticVignetteStrength { get => _staticVignetteStrength; set => Set(ref _staticVignetteStrength, Math.Clamp(value, 0, 1)); }

    public bool DynamicVignetteEnabled { get => _dynamicVignetteEnabled; set => Set(ref _dynamicVignetteEnabled, value); }
    /// <summary>움직임이 최대일 때 비네트 강도(0~1).</summary>
    public double DynamicVignetteMax { get => _dynamicVignetteMax; set => Set(ref _dynamicVignetteMax, Math.Clamp(value, 0, 1)); }
    /// <summary>비네트가 가운데 쪽으로 들어오는 정도(0.2~1). 클수록 가운데 가까이까지 어두워진다.</summary>
    public double VignetteSize { get => _vignetteSize; set => Set(ref _vignetteSize, Math.Clamp(value, 0.2, 1)); }
    /// <summary>0이면 큰 움직임에만, 1이면 작은 움직임에도 반응한다.</summary>
    public double MotionSensitivity { get => _motionSensitivity; set => Set(ref _motionSensitivity, Math.Clamp(value, 0, 1)); }
    public double AttackSeconds { get => _attackSeconds; set => Set(ref _attackSeconds, Math.Clamp(value, 0.01, 2)); }
    public double ReleaseSeconds { get => _releaseSeconds; set => Set(ref _releaseSeconds, Math.Clamp(value, 0.05, 5)); }

    public bool FrameEnabled { get => _frameEnabled; set => Set(ref _frameEnabled, value); }

    public bool EdgeMarksEnabled { get => _edgeMarksEnabled; set => Set(ref _edgeMarksEnabled, value); }
    /// <summary>Both = 상하좌우, Horizontal = 좌우만, Vertical = 상하만</summary>
    public LineDirection EdgeMarkDirection { get => _edgeMarkDirection; set => Set(ref _edgeMarkDirection, value); }
    /// <summary>가장자리에서 안쪽으로 들어오는 길이(px)</summary>
    public double EdgeMarkLength { get => _edgeMarkLength; set => Set(ref _edgeMarkLength, Math.Clamp(value, 8, 600)); }
    public double EdgeMarkThickness { get => _edgeMarkThickness; set => Set(ref _edgeMarkThickness, Math.Clamp(value, 2, 60)); }
    public double EdgeMarkOpacity { get => _edgeMarkOpacity; set => Set(ref _edgeMarkOpacity, Math.Clamp(value, 0.05, 1)); }
    public string EdgeMarkColor { get => _edgeMarkColor; set => Set(ref _edgeMarkColor, value); }
    public bool EdgeMarkOutline { get => _edgeMarkOutline; set => Set(ref _edgeMarkOutline, value); }

    public bool DotGridEnabled { get => _dotGridEnabled; set => Set(ref _dotGridEnabled, value); }
    public DotPattern DotGridPattern { get => _dotGridPattern; set => Set(ref _dotGridPattern, value); }
    /// <summary>점 사이 간격(px)</summary>
    public double DotGridSpacing { get => _dotGridSpacing; set => Set(ref _dotGridSpacing, Math.Clamp(value, 20, 500)); }
    /// <summary>점 지름(px)</summary>
    public double DotGridSize { get => _dotGridSize; set => Set(ref _dotGridSize, Math.Clamp(value, 1, 30)); }
    /// <summary>가운데 타원 영역을 비우는 비율(0~0.95). 화면 절반 크기 대비.</summary>
    public double DotGridCenterGap { get => _dotGridCenterGap; set => Set(ref _dotGridCenterGap, Math.Clamp(value, 0, 0.95)); }
    public double DotGridOpacity { get => _dotGridOpacity; set => Set(ref _dotGridOpacity, Math.Clamp(value, 0.05, 1)); }
    public string DotGridColor { get => _dotGridColor; set => Set(ref _dotGridColor, value); }
    public bool DotGridOutline { get => _dotGridOutline; set => Set(ref _dotGridOutline, value); }

    public bool LinesEnabled { get => _linesEnabled; set => Set(ref _linesEnabled, value); }
    public LineDirection LineDirection { get => _lineDirection; set => Set(ref _lineDirection, value); }
    /// <summary>선 길이: 화면 절반에 대한 비율. 1이면 화면 끝까지.</summary>
    public double LineLength { get => _lineLength; set => Set(ref _lineLength, Math.Clamp(value, 0.05, 1)); }
    /// <summary>
    /// 가운데에서 비워 둘 비율(선 길이의 절반 대비, 0~0.95). 0.95까지 올리면 가장자리 근처에만 선이 남는다.
    /// 픽셀이 아닌 비율이라 화면·게임 창 크기가 달라도 같은 모양이 된다.
    /// </summary>
    public double LineGapRatio { get => _lineGapRatio; set => Set(ref _lineGapRatio, Math.Clamp(value, 0, 0.95)); }
    public double LineThickness { get => _lineThickness; set => Set(ref _lineThickness, Math.Clamp(value, 1, 8)); }
    public double LineOpacity { get => _lineOpacity; set => Set(ref _lineOpacity, Math.Clamp(value, 0.05, 1)); }
    public string LineColor { get => _lineColor; set => Set(ref _lineColor, value); }
    public bool LineOutline { get => _lineOutline; set => Set(ref _lineOutline, value); }
    public double FrameThickness { get => _frameThickness; set => Set(ref _frameThickness, Math.Clamp(value, 2, 400)); }
    public string FrameColor { get => _frameColor; set => Set(ref _frameColor, value); }
    public double FrameOpacity { get => _frameOpacity; set => Set(ref _frameOpacity, Math.Clamp(value, 0.05, 1)); }

    public OverlaySettings Clone() => JsonSerializer.Deserialize<OverlaySettings>(JsonSerializer.Serialize(this))!;
}

public sealed class GameProfile : ObservableObject
{
    private string _processName = "";
    private string _title = "";

    /// <summary>프로세스 이름(.exe 제외). 비워 두면 게임 이름(창 제목)으로만 찾는다.</summary>
    public string ProcessName
    {
        get => _processName;
        set { if (Set(ref _processName, Normalize(value ?? ""))) Raise(nameof(DisplayName)); }
    }

    /// <summary>게임 이름. 창 제목에 이 글자가 들어 있으면 이 프로필을 쓴다 (예: "Minecraft").</summary>
    public string Title
    {
        get => _title;
        set { if (Set(ref _title, (value ?? "").Trim())) Raise(nameof(DisplayName)); }
    }

    public OverlaySettings Overlay { get; set; } = new();

    [JsonIgnore]
    public string DisplayName => Title.Length > 0 ? Title : ProcessName;

    /// <summary>창 제목에 게임 이름이 들어 있거나, 프로세스 이름이 같으면 이 게임이다.</summary>
    public bool Matches(string? processName, string? windowTitle)
    {
        if (Title.Length > 0)
        {
            if (Profiles.GameTitle.Contains(windowTitle, Title)) return true;
            if (string.Equals(Title, processName, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return ProcessName.Length > 0 && string.Equals(ProcessName, processName, StringComparison.OrdinalIgnoreCase);
    }

    public static string Normalize(string name)
    {
        name = name.Trim();
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    public override string ToString() => DisplayName;
}

public sealed class WellnessSettings : ObservableObject
{
    private bool _breakReminderEnabled = true;
    private double _playMinutes = 30;
    private double _breakMinutes = 5;
    private double _snoozeMinutes = 10;
    private bool _autoAdjustInterval = true;

    public bool BreakReminderEnabled { get => _breakReminderEnabled; set => Set(ref _breakReminderEnabled, value); }
    public double PlayMinutes { get => _playMinutes; set => Set(ref _playMinutes, Math.Clamp(value, 1, 240)); }
    public double BreakMinutes { get => _breakMinutes; set => Set(ref _breakMinutes, Math.Clamp(value, 1, 60)); }
    public double SnoozeMinutes { get => _snoozeMinutes; set => Set(ref _snoozeMinutes, Math.Clamp(value, 1, 60)); }
    /// <summary>증상 기록을 바탕으로 플레이 간격을 자동으로 조정한다.</summary>
    public bool AutoAdjustInterval { get => _autoAdjustInterval; set => Set(ref _autoAdjustInterval, value); }
}

public sealed class AppSettings : ObservableObject
{
    private bool _overlayEnabled = true;
    private bool _autoProfileMode = true;
    private bool _autoDetectGames = true;
    private bool _followGameWindow = true;
    private string? _monitorDevice;
    private bool _excludeFromCapture = true;
    private bool _autoUpdate = true;

    public bool OverlayEnabled { get => _overlayEnabled; set => Set(ref _overlayEnabled, value); }
    /// <summary>켜면 게임(등록한 게임 또는 자동 감지된 게임)이 앞에 있을 때만 오버레이를 보여준다.</summary>
    public bool AutoProfileMode { get => _autoProfileMode; set => Set(ref _autoProfileMode, value); }
    /// <summary>등록하지 않은 게임도 자동으로 알아본다.</summary>
    public bool AutoDetectGames { get => _autoDetectGames; set => Set(ref _autoDetectGames, value); }
    /// <summary>게임이 앞에 있으면 오버레이를 모니터 전체 대신 게임 창 크기·위치에 맞춘다.</summary>
    public bool FollowGameWindow { get => _followGameWindow; set => Set(ref _followGameWindow, value); }
    /// <summary>사용자가 '게임 아님'으로 지정한 프로세스 이름.</summary>
    public ObservableCollection<string> ExcludedProcesses { get; set; } = new();
    /// <summary>오버레이를 띄울 모니터의 장치 이름(Screen.DeviceName, 예: DISPLAY1). 비어 있으면 주 모니터.</summary>
    public string? MonitorDevice { get => _monitorDevice; set => Set(ref _monitorDevice, string.IsNullOrEmpty(value) ? null : value); }
    /// <summary>OBS·화면 공유·캡처 도구에 오버레이가 찍히지 않게 한다.</summary>
    public bool ExcludeFromCapture { get => _excludeFromCapture; set => Set(ref _excludeFromCapture, value); }
    /// <summary>켤 때마다 GitHub 릴리즈에서 새 버전을 확인하고, 있으면 받아서 설치한 뒤 다시 켠다.</summary>
    public bool AutoUpdate { get => _autoUpdate; set => Set(ref _autoUpdate, value); }

    public OverlaySettings DefaultOverlay { get; set; } = new();
    public ObservableCollection<GameProfile> Profiles { get; set; } = new();
    public WellnessSettings Wellness { get; set; } = new();

    // ---- 저장/불러오기 ----

    [JsonIgnore]
    public static string Directory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SteadyWindow");

    [JsonIgnore]
    public static string FilePath => Path.Combine(Directory, "settings.json");

    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static AppSettings Load(string? path = null)
    {
        path ??= FilePath;
        try
        {
            if (File.Exists(path))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions) ?? new AppSettings();
                s.Migrate();
                return s;
            }
        }
        catch (Exception)
        {
            // 손상된 파일은 백업해 두고 기본값으로 시작한다.
            try { File.Copy(path, path + ".bak", overwrite: true); } catch { /* 무시 */ }
        }
        return new AppSettings();
    }

    /// <summary>예전 기본값(너무 빨라서 뚝뚝 끊겨 보이던 반응 속도)을 새 기본값으로 바꾼다. 직접 고친 값은 그대로 둔다.</summary>
    private void Migrate()
    {
        foreach (var o in Profiles.Select(p => p.Overlay).Prepend(DefaultOverlay))
        {
            if (Math.Abs(o.AttackSeconds - 0.08) < 1e-9 && Math.Abs(o.ReleaseSeconds - 0.35) < 1e-9)
            {
                o.AttackSeconds = 0.15;
                o.ReleaseSeconds = 0.6;
            }
        }
    }

    public void Save(string? path = null)
    {
        path ??= FilePath;
        System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }
}
