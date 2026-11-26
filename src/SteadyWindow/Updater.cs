using System;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace SteadyWindow;

/// <summary>
/// GitHub 릴리즈에서 새 버전을 확인하고 설치한다 (Velopack).
/// 설치기로 설치한 경우에만 동작한다. 개발 중 직접 실행한 exe에서는 아무것도 하지 않는다.
/// </summary>
public sealed class Updater
{
    public const string RepoUrl = "https://github.com/Hoone02/SteadyWindow";

    private readonly UpdateManager _manager = new(new GithubSource(RepoUrl, null, false));
    private bool _busy;

    public bool IsInstalled => _manager.IsInstalled;
    public string? CurrentVersion => _manager.CurrentVersion?.ToString();
    public string Status { get; private set; } = "";
    public event EventHandler? StatusChanged;

    /// <summary>
    /// 새 버전이 있으면 받아서 설치하고 앱을 다시 켠다.
    /// beforeRestart는 종료 직전에 불린다(설정 저장 등). 업데이트가 없으면 false.
    /// </summary>
    public async Task<bool> CheckAndApplyAsync(Action<string>? notify, Action beforeRestart)
    {
        if (_busy) return false;
        if (!IsInstalled) { SetStatus("설치판에서만 자동 업데이트를 써요."); return false; }
        _busy = true;
        try
        {
            SetStatus("새 버전 확인 중…");
            var info = await _manager.CheckForUpdatesAsync().ConfigureAwait(true);
            if (info == null) { SetStatus($"최신 버전이에요 ({CurrentVersion})."); return false; }

            string version = info.TargetFullRelease.Version.ToString();
            SetStatus($"{version} 받는 중…");
            notify?.Invoke($"새 버전 {version}을 받는 중이에요. 끝나면 자동으로 다시 켜져요.");
            await _manager.DownloadUpdatesAsync(info).ConfigureAwait(true);

            SetStatus($"{version} 설치 중…");
            Log.Write($"update: applying {version}");
            beforeRestart();
            // 이 앱이 정상적으로 끝나길 기다렸다가 설치하고 다시 켠다.
            _manager.WaitExitThenApplyUpdates(info, silent: true, restart: true);
            System.Windows.Application.Current.Shutdown();
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"update failed: {ex.Message}");
            SetStatus("업데이트 확인 실패 (인터넷 연결을 확인하세요).");
            return false;
        }
        finally
        {
            _busy = false;
        }
    }

    private void SetStatus(string s)
    {
        Status = s;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
