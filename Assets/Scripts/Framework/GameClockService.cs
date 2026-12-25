using System;
using UnityEngine;

/// <summary>
/// 虚拟故事时钟服务（三处联动：聊天流时间戳 + 左侧列表时间 + 底部任务栏托盘时钟）：
/// - 支持按章节 stage.json 设定初始故事时刻（如序章 18:30、深夜章 23:18）；
/// - 随着实时游玩缓慢推进分钟数，营造真实桌面电脑聊天软件的时间流逝感。
/// </summary>
public static class GameClockService
{
    private const float RealSecondsPerStoryMinute = 35f;

    private static int currentTotalMinutes = 18 * 60 + 30; // 默认 18:30
    private static string currentDateText = "2026/12/26";
    private static float secondAccumulator;

    public static event Action ClockChanged;

    public static int TotalMinutes => currentTotalMinutes;
    public static string CurrentDateText => currentDateText;

    public static string CurrentTimeText
    {
        get
        {
            int wrapped = ((currentTotalMinutes % 1440) + 1440) % 1440;
            int h = wrapped / 60;
            int m = wrapped % 60;
            return $"{h:00}:{m:00}";
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Reset()
    {
        currentTotalMinutes = 18 * 60 + 30;
        currentDateText = "2026/12/26";
        secondAccumulator = 0f;
        ClockChanged = null;
    }

    /// <summary>按章节配置或阶段 ID 同步故事起始时刻（如 "23:18"）</summary>
    public static void SetStoryClock(string hhmm, string dateText = null)
    {
        if (!string.IsNullOrWhiteSpace(dateText))
            currentDateText = dateText.Trim();

        if (!string.IsNullOrWhiteSpace(hhmm))
        {
            string[] parts = hhmm.Trim().Split(':');
            if (parts.Length == 2
                && int.TryParse(parts[0], out int h)
                && int.TryParse(parts[1], out int m))
            {
                currentTotalMinutes = Mathf.Clamp(h, 0, 23) * 60 + Mathf.Clamp(m, 0, 59);
                secondAccumulator = 0f;
                ClockChanged?.Invoke();
            }
        }
    }

    public static void ApplyDefaultForStageId(string stageId)
    {
        if (string.IsNullOrWhiteSpace(stageId)) return;
        string lower = stageId.ToLowerInvariant();
        if (lower.Contains("latenight") || lower.Contains("night") || lower.Contains("stage_02"))
            SetStoryClock("23:18");
        else if (lower.Contains("prologue") || lower.Contains("stage_01"))
            SetStoryClock("18:30");
    }

    public static void Tick(float unscaledDeltaTime)
    {
        if (unscaledDeltaTime <= 0f) return;
        secondAccumulator += unscaledDeltaTime;
        if (secondAccumulator >= RealSecondsPerStoryMinute)
        {
            int mins = Mathf.FloorToInt(secondAccumulator / RealSecondsPerStoryMinute);
            secondAccumulator -= mins * RealSecondsPerStoryMinute;
            AdvanceMinutes(mins);
        }
    }

    public static void AdvanceMinutes(int minutes)
    {
        if (minutes <= 0) return;
        currentTotalMinutes += minutes;
        ClockChanged?.Invoke();
    }
}
