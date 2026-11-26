using System;
using System.IO;

namespace SteadyWindow;

/// <summary>%APPDATA%\SteadyWindow\debug.log에 동작 기록을 남긴다. 1MB를 넘으면 새로 시작한다.</summary>
public static class Log
{
    private static readonly object Gate = new();

    public static string FilePath => Path.Combine(Settings.AppSettings.Directory, "debug.log");

    public static void Write(string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Settings.AppSettings.Directory);
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 1_000_000) fi.Delete();
                File.AppendAllText(FilePath, $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // 로그 실패로 앱이 멈추면 안 된다.
        }
    }
}
