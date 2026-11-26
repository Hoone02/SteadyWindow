using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace SteadyWindow.Wellness;

/// <param name="Score">멀미 정도 0(괜찮음) ~ 10(매우 심함)</param>
/// <param name="PlayedMinutes">기록 직전까지 쉬지 않고 플레이한 시간</param>
public sealed record SymptomEntry(DateTime Timestamp, int Score, double PlayedMinutes, string? Game);

public sealed class SymptomLog
{
    private readonly string _path;
    public List<SymptomEntry> Entries { get; } = new();

    public SymptomLog(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path))
                Entries.AddRange(JsonSerializer.Deserialize<List<SymptomEntry>>(File.ReadAllText(path)) ?? new());
        }
        catch (Exception)
        {
            try { File.Copy(path, path + ".bak", overwrite: true); } catch { /* 무시 */ }
        }
    }

    public void Add(SymptomEntry entry)
    {
        Entries.Add(entry);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(Entries, new JsonSerializerOptions { WriteIndented = true }));
    }
}

/// <summary>
/// 최근 증상 기록으로 플레이 간격을 추천한다.
/// 멀미가 심하면 간격을 줄이고, 여러 번 괜찮았으면 조금씩 늘린다.
/// </summary>
public static class IntervalAdvisor
{
    public const double MinMinutes = 10;
    public const double MaxMinutes = 90;
    private const int Window = 5;

    public static double Recommend(IReadOnlyList<SymptomEntry> entries, double currentMinutes)
    {
        var recent = entries.OrderBy(e => e.Timestamp).TakeLast(Window).ToList();
        if (recent.Count == 0) return currentMinutes;

        // 최근 기록일수록 가중치를 크게 준다.
        double wsum = 0, sum = 0;
        for (int i = 0; i < recent.Count; i++)
        {
            double w = i + 1;
            sum += recent[i].Score * w;
            wsum += w;
        }
        double avg = sum / wsum;
        int last = recent[^1].Score;

        double factor;
        if (last >= 7 || avg >= 6) factor = 0.6;
        else if (avg >= 3) factor = 0.8;
        else if (avg <= 1 && recent.Count >= 3) factor = 1.15;
        else factor = 1.0;

        double next = currentMinutes * factor;
        next = Math.Round(next / 5) * 5;
        return Math.Clamp(next, MinMinutes, MaxMinutes);
    }
}
