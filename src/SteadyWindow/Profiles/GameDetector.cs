using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using SteadyWindow.Native;

namespace SteadyWindow.Profiles;

/// <param name="Reason">왜 게임으로 판단했는지 (설정 창에 보여 준다)</param>
/// <param name="WindowTitle">창 제목 전체</param>
public sealed record GameDetection(string ProcessName, string? ExePath, string Reason, string WindowTitle = "", IntPtr Hwnd = default, uint Pid = 0)
{
    /// <summary>사람이 읽는 게임 이름: 창 제목에서 뽑은 이름, 없으면 프로세스 이름.</summary>
    public string DisplayName => GameTitle.Extract(WindowTitle) is { Length: > 0 } t ? t : ProcessName;
}

/// <summary>창 제목에서 게임 이름을 뽑고, 제목으로 게임을 찾는다.</summary>
public static class GameTitle
{
    private static readonly string[] Separators = { " - ", " – ", " — ", " | " };

    /// <summary>"Minecraft* Forge 1.20.1 - 멀티플레이" → "Minecraft Forge 1.20.1"</summary>
    public static string Extract(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";
        string t = title;
        foreach (var sep in Separators)
        {
            int i = t.IndexOf(sep, StringComparison.Ordinal);
            if (i > 0) t = t[..i];
        }
        return Clean(t);
    }

    /// <summary>비교용: '*' 같은 표시 문자를 빼고 공백을 하나로 줄인다.</summary>
    public static string Clean(string s) =>
        string.Join(' ', s.Replace('*', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>창 제목에 게임 이름이 들어 있는지 (대소문자·'*' 무시).</summary>
    public static bool Contains(string? windowTitle, string? gameName)
    {
        if (string.IsNullOrWhiteSpace(windowTitle) || string.IsNullOrWhiteSpace(gameName)) return false;
        return Clean(windowTitle).Contains(Clean(gameName), StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// 등록하지 않은 게임도 알아본다. 아래 신호를 비용이 적은 것부터 차례로 확인한다.
///  1. 게임 런처 설치 폴더 (Steam, Epic, Riot, GOG, Xbox ...)
///  2. Windows가 게임으로 인식한 목록 (Game Bar의 GameConfigStore)
///  3. 언리얼 엔진 실행 파일 이름 (*-Win64-Shipping.exe)
///  4. 게임 엔진·SDK DLL (UnityPlayer, steam_api, EOSSDK, lwjgl ...)
///  5. 전체화면/테두리 없는 창 + 3D 그래픽 DLL (d3d11, d3d12, vulkan ...)
/// 브라우저, 영상 플레이어, 방송 프로그램, 런처 등은 전체화면이어도 게임으로 보지 않는다.
/// </summary>
public sealed class GameDetector
{
    /// <summary>게임이 아닌 프로세스(소문자, .exe 제외). 전체화면 영상·발표·방송 프로그램 등.</summary>
    public static readonly HashSet<string> DefaultExcluded = new(StringComparer.OrdinalIgnoreCase)
    {
        // Windows 셸
        "explorer", "applicationframehost", "searchhost", "searchapp", "startmenuexperiencehost", "shellexperiencehost",
        "textinputhost", "lockapp", "systemsettings", "taskmgr", "dwm", "windowsterminal", "powershell", "pwsh", "cmd",
        "conhost", "notepad", "mspaint", "snippingtool", "screenclippinghost", "photos", "microsoft.photos",
        // 브라우저
        "chrome", "msedge", "firefox", "opera", "opera_gx", "brave", "whale", "vivaldi", "iexplore", "arc",
        // 방송·통화·메신저
        "obs64", "obs32", "obs", "streamlabs obs", "prismlivestudio", "xsplit.core", "discord", "kakaotalk", "slack",
        "teams", "ms-teams", "zoom", "telegram", "line",
        // 영상·음악
        "vlc", "potplayermini64", "potplayermini", "potplayer", "mpc-hc64", "mpc-hc", "mpc-be64", "mpv", "wmplayer",
        "kmplayer", "gomplayer", "spotify", "netflix", "video.ui", "microsoft.media.player",
        // 게임 런처 자체
        "steam", "steamwebhelper", "epicgameslauncher", "riotclientservices", "riotclientux", "battle.net", "agent",
        "galaxyclient", "eadesktop", "origin", "upc", "ubisoftconnect", "xboxpcapp", "gamebar", "nexonplug",
        "purpleplus", "stove", "gamelauncher",
        // 작업 도구
        "code", "devenv", "rider64", "idea64", "pycharm64", "studio64", "unity", "unity hub", "unrealeditor",
        "ue4editor", "godot", "blender", "photoshop", "aseprite", "clip studio paint", "clipstudiopaint", "krita",
        "powerpnt", "winword", "excel", "acrord32", "acrobat", "hwp", "figma", "notion", "obsidian",
        "steadywindow",
    };

    /// <summary>게임 런처가 게임을 설치하는 폴더 일부(소문자).</summary>
    private static readonly (string Fragment, string Label)[] LauncherPaths =
    {
        (@"\steamapps\common\", "Steam 게임 폴더"),
        (@"\epic games\", "Epic Games 폴더"),
        (@"\riot games\", "Riot Games 폴더"),
        (@"\gog galaxy\games\", "GOG 게임 폴더"),
        (@"\gog games\", "GOG 게임 폴더"),
        (@"\xboxgames\", "Xbox 게임 폴더"),
        (@"\ubisoft game launcher\games\", "Ubisoft 게임 폴더"),
        (@"\ea games\", "EA 게임 폴더"),
        (@"\origin games\", "EA 게임 폴더"),
        (@"\battle.net\", "Battle.net 폴더"),
        (@"\nexon\", "넥슨 게임 폴더"),
        (@"\ncsoft\", "엔씨소프트 게임 폴더"),
        (@"\smilegate\", "스마일게이트 게임 폴더"),
        (@"\kakaogames\", "카카오게임즈 폴더"),
        (@"\kakao games\", "카카오게임즈 폴더"),
        (@"\netmarble\", "넷마블 게임 폴더"),
        (@"\pearlabyss\", "펄어비스 게임 폴더"),
    };

    /// <summary>게임 엔진이나 게임 플랫폼 SDK DLL. 하나라도 있으면 게임으로 본다.</summary>
    private static readonly string[] EngineModules =
    {
        "unityplayer.dll", "gameassembly.dll", "mono-2.0-bdwgc.dll",
        "steam_api64.dll", "steam_api.dll", "eossdk-win64-shipping.dll", "eossdk-win32-shipping.dll", "galaxy64.dll",
        "lwjgl.dll", "lwjgl64.dll", "lwjgl_opengl.dll",
        "bink2w64.dll", "binkw64.dll", "fmod.dll", "fmodstudio.dll", "physx3_x64.dll", "physx_64.dll",
        "easyanticheat_x64.dll", "battleye.dll",
    };

    private static readonly string[] GraphicsModules =
    {
        "d3d9.dll", "d3d11.dll", "d3d12.dll", "vulkan-1.dll", "opengl32.dll",
    };

    private HashSet<string>? _windowsGameList;
    private DateTime _windowsGameListLoaded;

    // ---------- 순수 판정 함수 (테스트 대상) ----------

    public static bool IsExcluded(string processName, IEnumerable<string>? userExcluded = null)
    {
        if (DefaultExcluded.Contains(processName)) return true;
        return userExcluded?.Any(x => string.Equals(x, processName, StringComparison.OrdinalIgnoreCase)) == true;
    }

    public static string? MatchLauncherPath(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath)) return null;
        foreach (var (fragment, label) in LauncherPaths)
            if (exePath.Contains(fragment, StringComparison.OrdinalIgnoreCase)) return label;
        return null;
    }

    public static bool IsUnrealShippingName(string processName) =>
        processName.EndsWith("-Shipping", StringComparison.OrdinalIgnoreCase) ||
        processName.EndsWith("-Win64-Shipping", StringComparison.OrdinalIgnoreCase);

    public static string? MatchEngineModule(IEnumerable<string> modules)
    {
        foreach (var m in modules)
            if (EngineModules.Contains(m, StringComparer.OrdinalIgnoreCase)) return m;
        return null;
    }

    public static bool HasGraphicsModule(IEnumerable<string> modules) =>
        modules.Any(m => GraphicsModules.Contains(m, StringComparer.OrdinalIgnoreCase));

    // ---------- 실제 감지 ----------

    /// <summary>창과 프로세스를 보고 게임인지 판단한다. 게임이 아니면 null.</summary>
    public GameDetection? Detect(IntPtr hwnd, uint pid, string processName, IEnumerable<string>? userExcluded)
    {
        if (IsExcluded(processName, userExcluded)) return null;

        string? path = ProcessInfo.GetExePath(pid);
        string title = ProcessInfo.GetWindowTitle(hwnd);
        GameDetection Hit(string reason) => new(processName, path, reason, title, hwnd, pid);

        if (MatchLauncherPath(path) is { } launcher) return Hit(launcher);
        if (path != null && WindowsGameList().Contains(path)) return Hit("Windows 게임 목록");
        if (IsUnrealShippingName(processName)) return Hit("언리얼 엔진 게임");

        var modules = ProcessInfo.GetModuleNames(pid);
        if (MatchEngineModule(modules) is { } engine) return Hit($"게임 엔진/SDK ({engine})");

        if (!ProcessInfo.IsOverlayLikeWindow(hwnd) && ProcessInfo.CoversMonitor(hwnd))
        {
            if (HasGraphicsModule(modules)) return Hit("전체화면 3D 앱");
            if (modules.Count == 0) return Hit("전체화면 앱 (보호된 프로세스)"); // 안티치트가 DLL 조회를 막는 경우
        }
        return null;
    }

    /// <summary>Windows Game Bar가 게임으로 인식한 실행 파일 경로들. 10분마다 다시 읽는다.</summary>
    private HashSet<string> WindowsGameList()
    {
        if (_windowsGameList != null && DateTime.UtcNow - _windowsGameListLoaded < TimeSpan.FromMinutes(10))
            return _windowsGameList;

        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
            if (key != null)
            {
                foreach (var name in key.GetSubKeyNames())
                {
                    using var child = key.OpenSubKey(name);
                    if (child?.GetValue("MatchedExeFullPath") is string p && p.Length > 0)
                    {
                        // 제외 목록에 있는 앱(예: Aseprite)은 Windows가 게임으로 잘못 넣었어도 무시한다.
                        if (!DefaultExcluded.Contains(Path.GetFileNameWithoutExtension(p))) set.Add(p);
                    }
                }
            }
        }
        catch (Exception)
        {
            // 레지스트리를 못 읽으면 이 신호 없이 진행한다.
        }
        _windowsGameList = set;
        _windowsGameListLoaded = DateTime.UtcNow;
        return set;
    }

    /// <summary>지금 실행 중인(창이 있는) 게임들을 찾는다. 설정 창의 목록용.</summary>
    public List<GameDetection> ScanRunningGames(IEnumerable<string>? userExcluded)
    {
        var found = new Dictionary<string, GameDetection>(StringComparer.OrdinalIgnoreCase);
        int self = Environment.ProcessId;
        foreach (var (hwnd, pid) in ProcessInfo.GetTopLevelWindows())
        {
            if (pid == self) continue;
            string? name = null;
            try
            {
                using var p = System.Diagnostics.Process.GetProcessById((int)pid);
                name = p.ProcessName;
            }
            catch (Exception) { }
            if (name == null || found.ContainsKey(name)) continue;
            if (Detect(hwnd, pid, name, userExcluded) is { } d) found[name] = d;
        }
        return found.Values.OrderBy(d => d.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
