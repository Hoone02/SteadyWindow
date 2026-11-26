using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace SteadyWindow;

public partial class App : Application
{
    private Mutex? _singleInstance;
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\SteadyWindow.SingleInstance", out bool created);
        if (!created)
        {
            MessageBox.Show("SteadyWindow가 이미 실행 중입니다. 작업 표시줄 오른쪽 트레이 아이콘을 확인하세요.", "SteadyWindow");
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnUnhandledException;
        _controller = new AppController();
        if (Array.IndexOf(e.Args, "--settings") >= 0) _controller.ShowSettings();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Settings.AppSettings.Directory);
            File.AppendAllText(Path.Combine(Settings.AppSettings.Directory, "error.log"),
                $"[{DateTime.Now:O}] {e.Exception}{Environment.NewLine}");
        }
        catch { /* 로그 실패는 무시 */ }
        MessageBox.Show($"오류가 발생했습니다: {e.Exception.Message}", "SteadyWindow", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
